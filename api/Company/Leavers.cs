using Bpm.Api.Cases;
using Bpm.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Company;

/// <summary>離職日過了就自動改成離職，並把等他簽的案件改派給再上一層主管。</summary>
public sealed class Leavers(IServiceScopeFactory scopes, TimeProvider clock, ILogger<Leavers> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1), clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await RunAsync(scope.ServiceProvider.GetRequiredService<BpmDb>(), scope.ServiceProvider.GetRequiredService<CaseService>(), clock, stop);
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogError(e, "離職處理失敗，下個小時再試"); }
        } while (await timer.WaitForNextTickAsync(stop));
    }

    public static async Task RunAsync(BpmDb db, CaseService cases, TimeProvider clock, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(CompanyData.LocalNow(clock, await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new()));
        if (await db.Employees.Where(e => e.Active && e.EndDate < today).ExecuteUpdateAsync(s => s.SetProperty(e => e.Active, false), ct) > 0) await cases.ReassignAsync(ct);
    }
}
