using Bpm.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Mail;

/// <summary>把等著寄的信寄出去。寄信伺服器壞掉只會晚一點收到，不會擋住簽核。</summary>
public sealed class MailRoom(IServiceScopeFactory scopes, IMailSender sender, MailOptions options, TimeProvider clock, ILogger<MailRoom> log) : BackgroundService
{
    /// <summary>寄失敗後隔多久再試；都試完就算失敗，要人來按「重寄」。</summary>
    private static readonly TimeSpan[] Waits = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(3)];
    /// <summary>放太久的通知已經沒意義。寄信停了一週再打開，才不會一次寄出一大堆舊信。</summary>
    public static readonly TimeSpan TooOld = TimeSpan.FromDays(3);
    private const int KeepDays = 90;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(3), clock);
        var cleaned = DateTimeOffset.MinValue;
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<BpmDb>();
                while (await DeliverAsync(db, sender, options, clock, stop) > 0) { }
                if (clock.GetUtcNow() - cleaned < TimeSpan.FromDays(1)) continue;
                var before = clock.GetUtcNow().UtcDateTime.AddDays(-KeepDays);
                await db.Letters.Where(m => m.CreatedAt < before).ExecuteDeleteAsync(stop);
                cleaned = clock.GetUtcNow();
            }
            catch (Exception e) when (e is not OperationCanceledException) { log.LogError(e, "寄信時出錯，等一下再試"); }
        } while (await timer.WaitForNextTickAsync(stop));
    }

    /// <returns>這一輪處理了幾封。</returns>
    public static async Task<int> DeliverAsync(BpmDb db, IMailSender sender, MailOptions options, TimeProvider clock, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var batch = await db.Letters.Where(m => m.State == LetterState.Waiting && m.NextTry <= now).OrderBy(m => m.NextTry).Take(50).ToListAsync(ct);
        foreach (var m in batch)
        {
            if (m.CreatedAt < now - TooOld) (m.State, m.Error) = (LetterState.Failed, L.Keep(() => L.T("放太久了，沒有寄出")));
            else
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(30));
                try
                {
                    await sender.SendAsync(options.RedirectTo.Length > 0 ? options.RedirectTo : m.Address, m.ToName, m.Subject, m.Body, limit.Token);
                    (m.State, m.SentAt, m.Error) = (sender.Simulated ? LetterState.Simulated : LetterState.Sent, clock.GetUtcNow().UtcDateTime, null);
                }
                catch (Exception e) when (!ct.IsCancellationRequested)
                {
                    var why = e.InnerException is { } inner ? $"{e.Message} {inner.Message}" : e.Message;
                    m.Error = why.Length > 500 ? why[..500] : why;
                    // 信箱格式不對，再試也沒用
                    if (e is FormatException || m.Tries >= Waits.Length) m.State = LetterState.Failed;
                    else m.NextTry = clock.GetUtcNow().UtcDateTime + Waits[m.Tries];
                    m.Tries++;
                }
            }
            // 一封一封存：中途停掉時，寄過的不會再寄一次。模擬的沒差，整批一起存比較快
            if (!sender.Simulated) await db.SaveChangesAsync(ct);
        }
        await db.SaveChangesAsync(ct);
        return batch.Count;
    }
}
