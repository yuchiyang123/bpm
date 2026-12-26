using System.Collections.Concurrent;
using Bpm.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Company;

/// <summary>
/// 誰在線上、最近什麼時候登入。網頁開著就會定時來問待辦，所以最近幾分鐘有來過就算在線。
/// 停超過 30 分鐘再回來，算一次新的登入。平常只記在記憶體，每分鐘存一次，不拖慢每個請求。
/// </summary>
public sealed class PresenceBoard(IServiceScopeFactory scopes, TimeProvider clock, ILogger<PresenceBoard> log) : BackgroundService
{
    public static readonly TimeSpan OnlineFor = TimeSpan.FromMinutes(3);
    public static readonly TimeSpan AwayAfter = TimeSpan.FromMinutes(30);
    private readonly record struct Seen(DateTime Login, DateTime Last, bool Saved);
    private readonly ConcurrentDictionary<string, Seen> _all = new();

    public void Touch(string user)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        _all.AddOrUpdate(user, new Seen(now, now, false), (_, s) => new(now - s.Last > AwayAfter ? now : s.Login, now, false));
    }

    public (bool Online, DateTime? Login) Of(string user) => _all.TryGetValue(user, out var s) ? (clock.GetUtcNow().UtcDateTime - s.Last <= OnlineFor, s.Login) : (false, null);

    /// <summary>開始接請求之前先讀回來，重新啟動不會變成每個人都剛登入。</summary>
    public override async Task StartAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        foreach (var p in await scope.ServiceProvider.GetRequiredService<BpmDb>().Presences.AsNoTracking().ToListAsync(ct)) _all.TryAdd(p.UserId, new(p.LoginAt, p.SeenAt, true));
        await base.StartAsync(ct);
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1), clock);
        while (await timer.WaitForNextTickAsync(stop)) await TrySaveAsync(stop);
    }

    public override async Task StopAsync(CancellationToken ct)
    {
        await base.StopAsync(ct);
        await TrySaveAsync(ct);
    }

    private async Task TrySaveAsync(CancellationToken ct)
    {
        try { await SaveAsync(ct); }
        catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "登入時間沒存到，下一分鐘再試"); }
    }

    public async Task SaveAsync(CancellationToken ct)
    {
        var dirty = _all.Where(x => !x.Value.Saved).ToList();
        if (dirty.Count == 0) return;
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BpmDb>();
        var rows = await db.Presences.ToDictionaryAsync(p => p.UserId, ct);
        foreach (var (user, s) in dirty)
        {
            if (!rows.TryGetValue(user, out var row)) db.Add(row = new() { UserId = user });
            (row.LoginAt, row.SeenAt) = (s.Login, s.Last);
        }
        await db.SaveChangesAsync(ct);
        // 存的時候又有動作的，留到下一次
        foreach (var (user, s) in dirty) _all.TryUpdate(user, s with { Saved = true }, s);
    }
}
