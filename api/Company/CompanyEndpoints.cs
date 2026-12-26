using System.Text.Json.Nodes;
using Bpm.Api.Cases;
using Bpm.Api.Data;
using Bpm.Api.Files;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Company;

public sealed record PersonItem(string Id, string Name, string Department, string Title);
public sealed record MyLeaveType(string Id, string Name, LeaveUnit Unit, bool NeedsProof, string Note, int? LeftMinutes, decimal? LeftDays);
public sealed record MyLeaveRecord(string Id, string Name);
public sealed record EmployeeBody(string Id, string UserId, string Name, string? Department, string? Title, string? Email, string? ManagerId, string? DelegateId,
    DateOnly? DelegateFrom, DateOnly? DelegateTo, DateOnly? HireDate, string? ShiftId, bool Active, JsonObject? Custom, DateOnly? SeniorityDate = null, DateOnly? EndDate = null, decimal? WeeklyHours = null, string? Extension = null, Guid? PhotoId = null);
/// <param name="Online">現在有沒有開著系統。</param>
public sealed record PersonCard(string Id, string Name, string Department, string Title, string Email, string Extension, Guid? PhotoId, bool Active, bool Online, DateTime? LoginAt);
public sealed record SettingBody(string WeeklyOff, string DefaultShiftId, int UtcOffsetMinutes);
public sealed record GrantBody(string EmployeeId, string LeaveTypeId, decimal Days, DateOnly ValidFrom, DateOnly ValidTo, string? Note);
public sealed record RosterBody(string EmployeeId, DateOnly Date, string? ShiftId, bool Clear);
public sealed record BalanceRow(string EmployeeId, string Name, string Department, string LeaveTypeId, string TypeName, decimal LeftDays, decimal UsedDays, decimal HeldDays, string? Basis, string? Expiring);

public static class CompanyEndpoints
{
    public static void MapCompany(this IEndpointRouteBuilder app)
    {
        // ── 填表的人要用的：只給名字和部門 ──
        app.MapGet("/api/org", async (BpmDb db, ICurrentUser me, CancellationToken ct) => me.IsDesigner()
            ? Org.Build(await db.Employees.AsNoTracking().Select(e => new Employee { Id = e.Id, Name = e.Name, Title = e.Title, Department = e.Department, ManagerId = e.ManagerId, Active = e.Active }).ToListAsync(ct))
            : throw AppException.Forbidden(L.T("只有流程管理員可以設定表單權限。")));
        app.MapGet("/api/people", async (string? q, BpmDb db, CancellationToken ct) =>
        {
            var list = db.Employees.AsNoTracking().Where(e => e.Active);
            if (q?.Trim() is { Length: > 0 } text) list = list.Where(e => e.Name.Contains(text) || e.Id.Contains(text) || e.Department.Contains(text));
            return await list.OrderBy(e => e.Department).ThenBy(e => e.Id).Take(50).Select(e => new PersonItem(e.Id, e.Name, e.Department, e.Title)).ToListAsync(ct);
        });

        // 滑到名字上看到的資料。帳號放在查詢字串，因為裡面可能有斜線
        app.MapGet("/api/people/card", async (string user, BpmDb db, PresenceBoard board, CancellationToken ct) =>
        {
            var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user, ct) ?? throw AppException.NotFound(L.T("這位員工"));
            var (online, login) = board.Of(user);
            return new PersonCard(e.Id, e.Name, e.Department, e.Title, e.Email, e.Extension, e.PhotoId, e.Active, online, login);
        });
        app.MapGet("/api/people/photo", async (string user, BpmDb db, StorageOptions o, CancellationToken ct) =>
        {
            var id = await db.Employees.Where(e => e.UserId == user).Select(e => e.PhotoId).FirstOrDefaultAsync(ct);
            var path = Path.Combine(Path.GetFullPath(o.FilesPath), id?.ToString("N") ?? "-");
            return File.Exists(path) ? Results.File(path, "application/octet-stream", "photo") : throw AppException.NotFound(L.T("這個檔案"));
        });

        app.MapGet("/api/leave/mine", async (BpmDb db, ICurrentUser me, Features features, TimeProvider clock, CancellationToken ct) =>
        {
            features.Require(Features.Leave);
            var company = await CompanyData.LoadAsync(db, me.Id, null, clock, ct);
            return new
            {
                HasEmployee = company.Applicant is not null,
                Types = company.LeaveTypes.Where(t => t.Enabled).Select(t =>
                {
                    var left = company.Balance(t, company.Today);
                    return new MyLeaveType(t.Id, L.T(t.Name), t.Unit, t.NeedsProof, L.T(t.Note), left, left is { } m ? Days(m, company.Schedule.StandardMinutes) : null);
                }),
                Records = company.Cancellable.OrderByDescending(r => r.From).Select(r => new MyLeaveRecord(r.Id.ToString(), CompanyData.Describe(r))),
            };
        });

        // ── 以下只有人資和流程管理員 ──
        var g = app.MapGroup("/api/company").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetRequiredService<ICurrentUser>().IsHr() ? await next(ctx) : throw AppException.Forbidden(L.T("只有人資可以維護公司資料。")));

        g.MapGet("/", async (BpmDb db, CancellationToken ct) => new
        {
            Setting = await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new(),
            Shifts = (await db.Shifts.AsNoTracking().OrderBy(s => s.Id).ToListAsync(ct)).Select(s => new { s.Id, s.Name, s.Start, s.End, s.BreakStart, s.BreakEnd, Minutes = WorkSchedule.Minutes(s) }),
            LeaveTypes = await db.LeaveTypes.AsNoTracking().OrderBy(t => t.Sort).ToListAsync(ct),
            Employees = await db.Employees.CountAsync(e => e.Active, ct),
        });

        g.MapPut("/setting", async (SettingBody body, BpmDb db, CancellationToken ct) =>
        {
            var off = (body.WeeklyOff ?? throw AppException.Invalid(L.T("要設定每週固定休假。"))).Split(',', StringSplitOptions.RemoveEmptyEntries).Distinct().ToList();
            if (off.Any(x => x is not ("0" or "1" or "2" or "3" or "4" or "5" or "6")) || off.Count > 6) throw AppException.Invalid(L.T("每週至少要有一天上班。"));
            if (!await db.Shifts.AnyAsync(s => s.Id == body.DefaultShiftId, ct)) throw AppException.Invalid(L.T("找不到這個班別。"));
            if (body.UtcOffsetMinutes is < -720 or > 840) throw AppException.Invalid(L.T("時區不對。"));
            var s = await db.CompanySettings.FirstOrDefaultAsync(ct);
            if (s is null) db.Add(s = new());
            (s.WeeklyOff, s.DefaultShiftId, s.UtcOffsetMinutes) = (string.Join(',', off.Order()), body.DefaultShiftId, body.UtcOffsetMinutes);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        MapEmployees(g);
        MapCalendar(g);
        MapLeave(g);
    }

    private static void MapEmployees(RouteGroupBuilder g)
    {
        g.MapGet("/employees", async (string? q, BpmDb db, CancellationToken ct) =>
        {
            var list = db.Employees.AsNoTracking();
            if (q?.Trim() is { Length: > 0 } text) list = list.Where(e => e.Name.Contains(text) || e.Id.Contains(text) || e.Department.Contains(text) || e.Title.Contains(text));
            var total = await list.CountAsync(ct);
            var rows = await list.OrderByDescending(e => e.Active).ThenBy(e => e.Id).Take(200).ToListAsync(ct);
            var refs = rows.SelectMany(e => new[] { e.ManagerId, e.DelegateId }).OfType<string>().Distinct().ToList();
            var names = await db.Employees.Where(e => refs.Contains(e.Id)).ToDictionaryAsync(e => e.Id, e => e.Name, ct);
            return new
            {
                Total = total,
                Items = rows.Select(e => new
                {
                    e.Id, e.UserId, e.Name, e.Department, e.Title, e.Email, e.Extension, e.PhotoId, e.ManagerId, ManagerName = names.GetValueOrDefault(e.ManagerId ?? ""),
                    e.DelegateId, DelegateName = names.GetValueOrDefault(e.DelegateId ?? ""), e.DelegateFrom, e.DelegateTo, e.HireDate, e.SeniorityDate, e.EndDate, e.WeeklyHours, e.ShiftId, e.Active, Custom = Json.Read<JsonObject>(e.CustomJson),
                }),
            };
        });

        g.MapPut("/employees/{id}", async (string id, EmployeeBody body, BpmDb db, ICurrentUser me, RoleBook book, StorageOptions storage, CaseService cases, TimeProvider clock, CancellationToken ct) =>
        {
            if (id != body.Id || string.IsNullOrWhiteSpace(id) || id.Length > 50) throw AppException.Invalid(L.T("員工編號不對。"));
            if (string.IsNullOrWhiteSpace(body.Name)) throw AppException.Invalid(L.T("姓名必填。"), new Dictionary<string, string> { ["name"] = L.T("必填") });
            var userId = string.IsNullOrWhiteSpace(body.UserId) ? id : body.UserId.Trim();
            if (await db.Employees.AnyAsync(e => e.UserId == userId && e.Id != id, ct)) throw AppException.Invalid(L.T("這個登入帳號已經給別人用了。"), new Dictionary<string, string> { ["userId"] = L.T("已經有人使用") });
            foreach (var (other, what) in new[] { (body.ManagerId, L.T("主管")), (body.DelegateId, L.T("代理人")) })
                if (other is not null && (other == id || !await db.Employees.AnyAsync(e => e.Id == other, ct))) throw AppException.Invalid(L.T($"{what}要是另一位員工。"));
            if (body.ShiftId is not null && !await db.Shifts.AnyAsync(s => s.Id == body.ShiftId, ct)) throw AppException.Invalid(L.T("找不到這個班別。"));
            if (body.DelegateFrom > body.DelegateTo) throw AppException.Invalid(L.T("代理的結束日期不能早於開始日期。"));
            var today = DateOnly.FromDateTime(CompanyData.LocalNow(clock, await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new()));
            void Bad(string key, string message) => throw AppException.Invalid(message, new Dictionary<string, string> { [key] = message });
            foreach (var (key, date, name) in new[] { ("hireDate", body.HireDate, L.T("到職日")), ("seniorityDate", body.SeniorityDate, L.T("年資起算日")) })
                if (date is { } d && !Plausible(d, today)) Bad(key, L.T($"{name}不合理，請檢查年份。"));
            if (body.EndDate < body.HireDate) Bad("endDate", L.T("最後工作日不能早於到職日。"));
            if (body.WeeklyHours is <= 0 or > 60) Bad("weeklyHours", L.T("每週工時要在 0 到 60 小時之間。"));
            if (!string.IsNullOrWhiteSpace(body.Email) && !IsEmail(body.Email)) Bad("email", L.T("Email 格式不對。"));
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var e = await db.Employees.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (e is null) db.Add(e = new() { Id = id });
            if (e.UserId.Length > 0 && e.UserId != userId) await book.MoveAsync(e.UserId, userId, Clip(body.Name, 100), me, clock.GetUtcNow().UtcDateTime, ct);
            (e.UserId, e.Name, e.Department, e.Title, e.Email) = (userId, Clip(body.Name, 100), Clip(body.Department, 100), Clip(body.Title, 100), Clip(body.Email, 200));
            (e.ManagerId, e.DelegateId, e.DelegateFrom, e.DelegateTo, e.HireDate, e.ShiftId, e.Active) = (body.ManagerId, body.DelegateId, body.DelegateFrom, body.DelegateTo, body.HireDate, body.ShiftId, body.Active);
            (e.SeniorityDate, e.EndDate, e.WeeklyHours, e.Active) = (body.SeniorityDate, body.EndDate, body.WeeklyHours, body.Active && !(body.EndDate < today));
            e.Extension = Clip(body.Extension, 20);
            var old = e.PhotoId;
            // 只能換成自己剛上傳的圖片，不然會把別人的附件變成大家都看得到
            if (body.PhotoId is { } photo && photo != old && !await db.Files.AnyAsync(f => f.Id == photo && f.UploaderId == me.Id && f.CaseId == null && f.Size <= MaxPhoto && (f.Name.EndsWith(".jpg") || f.Name.EndsWith(".png")), ct))
                throw AppException.Invalid(L.T("頭像要是 1 MB 以內的 JPG 或 PNG。"));
            e.PhotoId = body.PhotoId;
            if (old is not null && old != e.PhotoId) await db.Files.Where(f => f.Id == old).ExecuteDeleteAsync(ct);
            if (body.Custom is not null) e.CustomJson = Json.Write(body.Custom);
            await db.SaveChangesAsync(ct);
            CheckLoops(await db.Employees.Where(x => x.ManagerId != null).ToDictionaryAsync(x => x.Id, x => x.ManagerId!, ct));
            await cases.ReassignAsync(ct);
            await tx.CommitAsync(ct);
            if (old is { } gone && old != e.PhotoId) File.Delete(Path.Combine(storage.FilesPath, gone.ToString("N")));
            return Results.NoContent();
        });
    }

    private const long MaxPhoto = 1024 * 1024;

    /// <summary>1920 年以前或超過一年以後的到職日，多半是民國、西元弄錯。</summary>
    public static bool Plausible(DateOnly d, DateOnly today) => d.Year >= 1920 && d <= today.AddYears(1);
    public static bool IsEmail(string s) => System.Text.RegularExpressions.Regex.IsMatch(s.Trim(), @"^[^\s@]+@[^\s@]+\.[^\s@.]+$");

    /// <summary>主管關係不能繞成一圈。</summary>
    public static void CheckLoops(Dictionary<string, string> boss)
    {
        var done = new HashSet<string>();
        foreach (var id in boss.Keys)
        {
            var path = new HashSet<string>();
            for (var x = id; boss.TryGetValue(x, out var next) && !done.Contains(x); x = next)
                if (!path.Add(x)) throw AppException.Invalid(L.T($"主管關係繞成一圈了：{string.Join(" → ", path.SkipWhile(p => p != x).Append(x))}"));
            done.UnionWith(path);
        }
    }

    private static void MapCalendar(RouteGroupBuilder root)
    {
        var g = root.MapGroup("").AddEndpointFilter(Need(Features.Calendar));
        g.MapGet("/calendar", async (int year, BpmDb db, CancellationToken ct) =>
        {
            if (year is < 1900 or > 2200) throw AppException.Invalid(L.T("年份不對。"));
            var (from, to) = (new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));
            return await db.Calendar.AsNoTracking().Where(c => c.Date >= from && c.Date <= to).OrderBy(c => c.Date).ToListAsync(ct);
        });
        g.MapPut("/calendar", async (CalendarDay body, BpmDb db, CancellationToken ct) =>
        {
            var d = await db.Calendar.FindAsync([body.Date], ct);
            if (d is null) db.Add(d = new() { Date = body.Date });
            (d.IsWorkday, d.Name) = (body.IsWorkday, Clip(body.Name, 100));
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        g.MapDelete("/calendar/{date}", async (DateOnly date, BpmDb db, CancellationToken ct) => { await db.Calendar.Where(c => c.Date == date).ExecuteDeleteAsync(ct); return Results.NoContent(); });

        g.MapPut("/shifts/{id}", async (string id, Shift body, BpmDb db, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > 20 || body.Id != id || string.IsNullOrWhiteSpace(body.Name)) throw AppException.Invalid(L.T("班別要有代號和名稱。"));
            if (new[] { body.Start, body.End, body.BreakStart ?? 0, body.BreakEnd ?? 0 }.Any(m => m is < 0 or >= 1440)) throw AppException.Invalid(L.T("時間不對。"));
            if (body.BreakStart is null != body.BreakEnd is null) throw AppException.Invalid(L.T("休息的開始和結束都要填。"));
            if (WorkSchedule.Minutes(body) <= 0) throw AppException.Invalid(L.T("扣掉休息後沒有工作時間。"));
            var s = await db.Shifts.FindAsync([id], ct);
            if (s is null) db.Add(s = new() { Id = id });
            (s.Name, s.Start, s.End, s.BreakStart, s.BreakEnd) = (Clip(body.Name, 50), body.Start, body.End, body.BreakStart, body.BreakEnd);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
        g.MapDelete("/shifts/{id}", async (string id, BpmDb db, CancellationToken ct) =>
        {
            if (await db.Employees.AnyAsync(e => e.ShiftId == id, ct) || await db.Roster.AnyAsync(r => r.ShiftId == id, ct) || await db.CompanySettings.AnyAsync(s => s.DefaultShiftId == id, ct))
                throw AppException.Conflict(L.T("還有人在用這個班別，不能刪除。"));
            await db.Shifts.Where(s => s.Id == id).ExecuteDeleteAsync(ct);
            return Results.NoContent();
        });

        g.MapGet("/roster", async (string employeeId, int year, int month, BpmDb db, TimeProvider clock, CancellationToken ct) =>
        {
            if (year is < 1900 or > 2200 || month is < 1 or > 12) throw AppException.Invalid(L.T("月份不對。"));
            var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == employeeId, ct) ?? throw AppException.NotFound(L.T("這位員工"));
            var from = new DateOnly(year, month, 1);
            var last = from.AddMonths(1).AddDays(-1);
            var range = new JsonObject { ["start"] = from.ToString("yyyy-MM-dd"), ["end"] = last.ToString("yyyy-MM-dd") };
            var company = await CompanyData.LoadAsync(db, e.UserId, new() { ["range"] = range }, clock, ct);
            var set = await db.Roster.Where(r => r.EmployeeId == e.Id && r.Date >= from && r.Date <= last).Select(r => r.Date).ToListAsync(ct);
            return Enumerable.Range(0, last.Day).Select(i => from.AddDays(i)).Select(d =>
            {
                var plan = company.Schedule.PlanOf(d);
                return new { Date = d, plan.Kind, Name = L.T(plan.Name), ShiftId = plan.Shift?.Id, Scheduled = set.Contains(d) };
            });
        });
        g.MapPut("/roster", async (RosterBody body, BpmDb db, CancellationToken ct) =>
        {
            if (!await db.Employees.AnyAsync(e => e.Id == body.EmployeeId, ct)) throw AppException.NotFound(L.T("這位員工"));
            if (body.ShiftId is not null && !await db.Shifts.AnyAsync(s => s.Id == body.ShiftId, ct)) throw AppException.NotFound(L.T("這個班別"));
            var r = await db.Roster.FindAsync([body.EmployeeId, body.Date], ct);
            if (body.Clear) { if (r is not null) db.Remove(r); }
            else if (r is null) db.Add(new RosterDay { EmployeeId = body.EmployeeId, Date = body.Date, ShiftId = body.ShiftId });
            else r.ShiftId = body.ShiftId;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    private static void MapLeave(RouteGroupBuilder root)
    {
        var g = root.MapGroup("").AddEndpointFilter(Need(Features.Leave));
        g.MapPut("/leave-types/{id}", async (string id, LeaveType body, BpmDb db, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > 20 || string.IsNullOrWhiteSpace(body.Name)) throw AppException.Invalid(L.T("假別要有代號和名稱。"));
            if (body.ExtraDays is < 0 or > 60) throw AppException.Invalid(L.T("多給的天數要在 0 到 60 之間。"));
            var t = await db.LeaveTypes.FindAsync([id], ct);
            if (t is null) db.Add(t = new() { Id = id });
            (t.Name, t.Unit, t.UsesQuota, t.NeedsProof, t.CountHolidays, t.Enabled, t.Sort, t.Note) =
                (Clip(body.Name, 50), body.Unit, body.UsesQuota || body.Grant != GrantRule.Manual, body.NeedsProof, body.CountHolidays, body.Enabled, body.Sort, Clip(body.Note, 300));
            (t.Grant, t.ExtraDays) = (body.Grant, body.Grant == GrantRule.Manual ? 0 : body.ExtraDays);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        g.MapGet("/balances", async (string? q, BpmDb db, TimeProvider clock, CancellationToken ct) =>
        {
            var people = db.Employees.AsNoTracking().Where(e => e.Active);
            if (q?.Trim() is { Length: > 0 } text) people = people.Where(e => e.Name.Contains(text) || e.Id.Contains(text) || e.Department.Contains(text));
            var rows = new List<BalanceRow>();
            foreach (var e in await people.OrderBy(e => e.Id).Take(50).ToListAsync(ct))
            {
                var c = await CompanyData.LoadAsync(db, e.UserId, null, clock, ct);
                foreach (var t in c.LeaveTypes.Where(t => t is { UsesQuota: true } && (t.Enabled || c.GrantsOf(t.Id).Count > 0)))
                {
                    decimal Sum(LeaveState s) => Days(c.Records.Where(r => r.LeaveTypeId == t.Id && r.State == s && r.From.StartsWith($"{c.Today.Year}-")).Sum(r => r.Minutes), c.Schedule.StandardMinutes);
                    rows.Add(new(e.Id, e.Name, e.Department, t.Id, L.T(t.Name), Days(c.Balance(t, c.Today) ?? 0, c.Schedule.StandardMinutes), Sum(LeaveState.Approved), Sum(LeaveState.Held), c.Basis(t), c.Expiring(t)));
                }
            }
            return rows;
        });
        g.MapGet("/grants", async (string employeeId, BpmDb db, TimeProvider clock, CancellationToken ct) =>
        {
            var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == employeeId, ct) ?? throw AppException.NotFound(L.T("這位員工"));
            var c = await CompanyData.LoadAsync(db, e.UserId, null, clock, ct);
            return new
            {
                // 自動算的從到職就有，太久以前的不用列
                Grants = c.Grants.Where(x => x.Id != 0 || x.ValidTo.Year >= c.Today.Year - 1).OrderByDescending(x => x.ValidFrom).ThenByDescending(x => x.Id).Select(x => new { x.Id, x.LeaveTypeId, Days = Days(x.Minutes, c.Schedule.StandardMinutes), x.ValidFrom, x.ValidTo, x.Note, x.CreatedAt, x.CreatedBy }),
                Records = c.Records.OrderByDescending(r => r.From).Select(r => new { r.CaseId, Text = CompanyData.Describe(r), r.State }),
            };
        });
        // 薪資只拿來算這一次，不存也不寫進紀錄，所以用 POST 不放在網址上
        g.MapPost("/settlement", async (SettlementBody body, BpmDb db, TimeProvider clock, CancellationToken ct) =>
        {
            var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == body.EmployeeId, ct) ?? throw AppException.NotFound(L.T("這位員工"));
            if (body.Amount is < 0 or > 100_000_000) throw AppException.Invalid(L.T("薪資不對。"));
            if (body.LastDay.Year is < 1920 or > 2200) throw AppException.Invalid(L.T("最後工作日不對。"));
            var c = await CompanyData.LoadAsync(db, e.UserId, new() { ["last"] = body.LastDay.ToString("yyyy-MM-dd") }, clock, ct, left: true);
            return Settlement.Compute(c, body.LastDay, body.Hourly, body.Amount);
        });
        g.MapPost("/grants", async (GrantBody body, BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == body.EmployeeId, ct) ?? throw AppException.NotFound(L.T("這位員工"));
            if (!await db.LeaveTypes.AnyAsync(t => t.Id == body.LeaveTypeId && t.UsesQuota, ct)) throw AppException.Invalid(L.T("這個假別不限額度，不用發。"));
            if (body.Days is 0 or < -366 or > 366) throw AppException.Invalid(L.T("天數不對。"));
            if (body.ValidTo < body.ValidFrom) throw AppException.Invalid(L.T("到期日不能早於生效日。"));
            var c = await CompanyData.LoadAsync(db, e.UserId, null, clock, ct);
            db.Add(new LeaveGrant
            {
                EmployeeId = e.Id, LeaveTypeId = body.LeaveTypeId, Minutes = (int)Math.Round(body.Days * c.Schedule.StandardMinutes), ValidFrom = body.ValidFrom, ValidTo = body.ValidTo,
                Note = Clip(body.Note, 200), CreatedAt = clock.GetUtcNow().UtcDateTime, CreatedBy = me.Name,
            });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });
    }

    private static Func<EndpointFilterInvocationContext, EndpointFilterDelegate, ValueTask<object?>> Need(string feature) => async (ctx, next) =>
    {
        ctx.HttpContext.RequestServices.GetRequiredService<Features>().Require(feature);
        return await next(ctx);
    };

    private static decimal Days(int minutes, int standard) => Math.Round((decimal)minutes / standard, 2);
    private static string Clip(string? s, int max) => s?.Trim() is { } x ? x[..Math.Min(x.Length, max)] : "";
}
