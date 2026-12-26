using Bpm.Api.Data;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Mail;

public sealed record LetterView(int Id, int? CaseId, string ToName, string Address, string Subject, string? Body, LetterState State, string? Error, DateTime CreatedAt, DateTime? SentAt, DateTime? NextTry);
public sealed record LetterPage(bool Simulated, string RedirectTo, int Problems, int Total, int PageSize, List<LetterView> Items);

/// <summary>通知信的紀錄，只有流程管理員看得到。</summary>
public static class MailEndpoints
{
    private const int PageSize = 30;

    public static void MapMail(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/mails").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetRequiredService<ICurrentUser>().IsDesigner()
                ? await next(ctx) : throw AppException.Forbidden(L.T("只有流程管理員可以看通知信。")));

        g.MapGet("/", async (string? q, bool? problems, int? page, BpmDb db, IMailSender sender, MailOptions options, CancellationToken ct) =>
        {
            var all = db.Letters.AsNoTracking();
            if (q?.Trim() is { Length: > 0 } text) all = all.Where(m => m.ToName.Contains(text) || m.Subject.Contains(text) || m.Address.Contains(text));
            var bad = all.Where(m => m.State == LetterState.Failed || m.State == LetterState.NoAddress);
            var list = problems == true ? bad : all;
            var items = await list.OrderByDescending(m => m.Id).Skip((Math.Max(page ?? 1, 1) - 1) * PageSize).Take(PageSize).ToListAsync(ct);
            return new LetterPage(sender.Simulated, options.RedirectTo, await bad.CountAsync(ct), await list.CountAsync(ct), PageSize,
                [.. items.Select(m => new LetterView(m.Id, m.CaseId, m.ToName, m.Address, m.Subject, m.Secret ? null : m.Body, m.State, L.Show(m.Error), m.CreatedAt, m.SentAt, m.State == LetterState.Waiting && m.Tries > 0 ? m.NextTry : null))]);
        });

        // 補了 Email 或修好寄信設定之後再寄一次
        g.MapPost("/{id:int}/retry", async (int id, BpmDb db, TimeProvider clock, CancellationToken ct) =>
        {
            var m = await db.Letters.FindAsync([id], ct) ?? throw AppException.NotFound(L.T("這封信"));
            if (m.State is not (LetterState.Failed or LetterState.NoAddress)) throw AppException.Conflict(L.T("這封信不用重寄。"));
            var email = m.ToId.Length == 0 ? null : (await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.UserId == m.ToId && e.Active, ct))?.Email.Trim();
            if (string.IsNullOrEmpty(email)) throw AppException.Invalid(L.T($"還是不知道{m.ToName}的 Email，請先在員工資料補上。"));
            var now = clock.GetUtcNow().UtcDateTime;
            (m.Address, m.State, m.Tries, m.Error, m.CreatedAt, m.NextTry) = (email, LetterState.Waiting, 0, null, now, now);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapPost("/test", async (BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            var email = (await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.UserId == me.Id && e.Active, ct))?.Email.Trim();
            if (string.IsNullOrEmpty(email)) throw AppException.Invalid(L.T("你的員工資料沒有 Email，請先補上。"));
            db.Letters.Add(Postman.Make(clock, me.Id, me.Name, email, L.T("測試信"), L.T("收到這封信，代表寄信設定是對的。")));
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }
}
