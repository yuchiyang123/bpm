using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Bpm.Api.Components;
using Bpm.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Company;

/// <summary>關卡可以指定給申請人的主管、申請人本人、固定的某個人或表單裡選的人，寫在 StageSetting.RoleId 裡，和一般角色代號並列。</summary>
public static class Approvers
{
    public const string Manager = "@manager", Upper = "@manager2", Applicant = "@applicant", Person = "@person", Field = "@field";
    public static readonly (string Id, string Name)[] All = [(Manager, "申請人的直屬主管"), (Upper, "申請人的上兩層主管"), (Applicant, "申請人本人"), (Person, "指定的人"), (Field, "表單裡選的人")];
    public static bool IsManager(string? id) => id is Manager or Upper;
    /// <summary>指名給某個人的：固定的人、表單裡選的人，或轉給別人之後。</summary>
    public static bool IsNamed(string? id) => id is Person or Field;

    /// <summary>主管不夠兩層時，由最上面那一位處理。</summary>
    public static Employee? Pick(string? id, IReadOnlyList<Employee> managers) =>
        managers.Count == 0 ? null : id == Upper ? managers[Math.Min(1, managers.Count - 1)] : managers[0];
}

/// <summary>以某位申請人的角度，把填表和計算要用的公司資料一次讀好。之後的計算都不再碰資料庫。</summary>
public sealed partial class CompanyData
{
    public Employee? Applicant { get; private init; }
    /// <summary>由下往上的主管，不含申請人自己和離職的人。</summary>
    public List<Employee> Managers { get; private init; } = [];
    public DateOnly Today { get; private init; }
    public WorkSchedule Schedule { get; private init; } = null!;
    /// <summary>依年資給假時，一天算幾分鐘。部分工時已經乘上比例。</summary>
    public decimal LeaveDayMinutes { get; private init; }
    private decimal? PartTime { get; init; }
    public List<LeaveType> LeaveTypes { get; private init; } = [];
    public List<LeaveGrant> Grants { get; private init; } = [];
    /// <summary>申請人還有效的假（簽核中與已核准）。</summary>
    public List<LeaveRecord> Records { get; private init; } = [];
    private Dictionary<string, Employee> People { get; init; } = [];
    private List<LeaveRecord> OthersAway { get; init; } = [];

    public Employee? Person(string? id) => id is null ? null : People.GetValueOrDefault(id);
    public LeaveType? TypeOf(string? id) => id is null ? null : LeaveTypes.FirstOrDefault(t => t.Id == id);
    public IEnumerable<LeaveRecord> AwayOf(string employeeId) => OthersAway.Where(r => r.EmployeeId == employeeId);

    public RefItem? Ref(string kind, string id) => kind switch
    {
        "employee" when Person(id) is { Active: true } e => new(e.Id, e.Name),
        "leaveType" when TypeOf(id) is { Enabled: true } t => new(t.Id, t.Name),
        "leaveRecord" when Cancellable.FirstOrDefault(r => r.Id.ToString(CultureInfo.InvariantCulture) == id) is { } r => new(id, Describe(r)),
        _ => null,
    };

    public IEnumerable<LeaveRecord> Cancellable => Records.Where(r => r is { State: LeaveState.Approved, CancelCaseId: null });

    public static string Describe(LeaveRecord r) => L.T($"{r.TypeName} {Span(r.From, r.To)}（{r.Days:0.##} 天）");
    public static string Span(string from, string to) => from[..10] == to[..10] ? $"{Short(from)}～{to[11..]}" : $"{Short(from)}～{Short(to)}";
    private static string Short(string s) => $"{int.Parse(s[..4])}/{int.Parse(s[5..7])}/{int.Parse(s[8..10])} {s[11..]}";

    public IReadOnlyCollection<LeaveUse> Uses(string typeId) =>
        [.. Records.Where(r => r.LeaveTypeId == typeId && r.UsesQuota).SelectMany(r => Json.Read<List<DayPart>>(r.PartsJson)).Where(p => p.Minutes > 0).Select(p => new LeaveUse(p.Date, p.Minutes))];

    public IReadOnlyCollection<LeaveGrant> GrantsOf(string typeId) => [.. Grants.Where(g => g.LeaveTypeId == typeId)];

    /// <summary>某一天可用的額度（分鐘）；不扣額度的假別是 null。</summary>
    public int? Balance(LeaveType type, DateOnly on) => type.UsesQuota ? LeaveBalance.On(GrantsOf(type.Id), Uses(type.Id), on) : null;

    /// <summary>依年資給的假別：現在幾年、給幾天、下一次什麼時候給。</summary>
    public string? Basis(LeaveType type)
    {
        if (type.Grant == GrantRule.Manual || Applicant is null) return null;
        if (Applicant.SeniorityStart is not { } start) return L.T("沒有到職日，算不出天數");
        if (start > Today) return L.T($"{start:yyyy/M/d} 到職");
        var months = AnnualLeave.Months(start, Today);
        var next = GrantsOf(type.Id).Where(g => g.Id == 0 && g.ValidFrom > Today).OrderBy(g => g.ValidFrom).FirstOrDefault();
        return L.T($"年資{AnnualLeave.Length(months)}{(next is null ? "" : L.T($"，下次 {next.ValidFrom:yyyy/M/d} 給 {ShowDays(next.Minutes)}"))}{(PartTime is { } p ? L.T($"。每週 {Applicant.WeeklyHours:0.##} 小時，按比例給 {p * 100:0.#}%") : "")}");
    }

    /// <summary>還沒用完、最快到期的那一筆。</summary>
    public string? Expiring(LeaveType type) => LeaveBalance.Settle(GrantsOf(type.Id), Uses(type.Id)).Grants
        .Where(g => g.Left > 0 && g.Grant.ValidFrom <= Today && Today <= g.Grant.ValidTo).Select(g => L.T($"{ShowDays(g.Left)}到 {g.Grant.ValidTo:yyyy/M/d}")).FirstOrDefault();

    public string ShowDays(int minutes) => L.T($"{Math.Round((decimal)minutes / Schedule.StandardMinutes, 2):0.##} 天");

    /// <param name="values">送來的值：裡面提到的員工和日期決定要讀哪些資料。</param>
    /// <param name="left">離職的人也要讀，離職結算才用。</param>
    /// <param name="people">另外還要讀的員工編號。</param>
    /// <param name="exceptCase">不把這個案件自己保留的假算進去。</param>
    public static async Task<CompanyData> LoadAsync(BpmDb db, string userId, JsonObject? values, TimeProvider clock, CancellationToken ct, int? exceptCase = null, bool left = false, IEnumerable<string>? people = null)
    {
        var setting = await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new();
        var today = Today_(clock, setting);
        var me = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.UserId == userId && (e.Active || left), ct);

        var managers = await ManagersAsync(db, me, ct);

        var ids = Refs(values).Concat(people ?? []).ToHashSet();
        if (me?.DelegateId is { } d) ids.Add(d);
        var found = await db.Employees.AsNoTracking().Where(e => ids.Contains(e.Id)).ToDictionaryAsync(e => e.Id, ct);
        if (me is not null) found[me.Id] = me;
        foreach (var m in managers) found[m.Id] = m;

        var shifts = await db.Shifts.AsNoTracking().ToDictionaryAsync(s => s.Id, ct);
        var standard = shifts.GetValueOrDefault(me?.ShiftId ?? "") ?? shifts.GetValueOrDefault(setting.DefaultShiftId)
            ?? shifts.Values.OrderBy(s => s.Id).FirstOrDefault() ?? new Shift { Name = "一般班", Start = 540, End = 1080, BreakStart = 720, BreakEnd = 780 };
        var dates = Dates(values).ToList();
        var (from, to) = dates.Count == 0 ? (today, today) : (dates.Min().AddDays(-1), dates.Max());
        if (to.DayNumber - from.DayNumber > 3 * WorkSchedule.MaxDays) to = from.AddDays(3 * WorkSchedule.MaxDays);
        var roster = me is null ? [] : await db.Roster.AsNoTracking().Where(r => r.EmployeeId == me.Id && r.Date >= from && r.Date <= to).ToListAsync(ct);
        var calendar = await db.Calendar.AsNoTracking().Where(c => c.Date >= from && c.Date <= to).ToDictionaryAsync(c => c.Date, ct);

        var records = await db.LeaveRecords.AsNoTracking().Where(r => ids.Contains(r.EmployeeId) || r.EmployeeId == (me == null ? "" : me.Id))
            .Where(r => r.State != LeaveState.Cancelled && r.CaseId != (exceptCase ?? 0)).ToListAsync(ct);
        var schedule = new WorkSchedule(standard, OffDays(setting), calendar,
            roster.ToDictionary(r => r.Date, r => r.ShiftId is null ? null : shifts.GetValueOrDefault(r.ShiftId) ?? standard));
        var types = await db.LeaveTypes.AsNoTracking().OrderBy(t => t.Sort).ToListAsync(ct);
        List<LeaveGrant> stored = me is null ? [] : await db.LeaveGrants.AsNoTracking().Where(g => g.EmployeeId == me.Id).ToListAsync(ct);
        var until = (to > today ? to : today).AddYears(1);
        var whole = shifts.GetValueOrDefault(setting.DefaultShiftId) is { } common ? WorkSchedule.Minutes(common) : 480;
        var share = me is null ? null : AnnualLeave.PartTimeShare(me, whole * (7 - OffDays(setting).Count));
        var dayMinutes = share is { } part ? whole * part : schedule.StandardMinutes;
        return new()
        {
            Applicant = me, Managers = managers, Today = today, People = found,
            Schedule = schedule, LeaveDayMinutes = dayMinutes, PartTime = share, LeaveTypes = types,
            Grants = me is null ? [] : [.. AnnualLeave.Merge(stored, types.SelectMany(t => AnnualLeave.Grants(t, me, dayMinutes, until)))],
            Records = [.. records.Where(r => r.EmployeeId == me?.Id)],
            OthersAway = [.. records.Where(r => r.EmployeeId != me?.Id)],
        };
    }

    /// <summary>由下往上的主管，不含自己和離職的人。</summary>
    public static async Task<List<Employee>> ManagersAsync(BpmDb db, Employee? me, CancellationToken ct)
    {
        var managers = new List<Employee>();
        var seen = new HashSet<string> { me?.Id ?? "" };
        for (var next = me?.ManagerId; next is not null && managers.Count < 5 && seen.Add(next);)
        {
            var boss = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == next, ct);
            if (boss is { Active: true }) managers.Add(boss);
            next = boss?.ManagerId;
        }
        return managers;
    }

    public static HashSet<DayOfWeek> OffDays(CompanySetting s) =>
        [.. s.WeeklyOff.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => (DayOfWeek)int.Parse(x, CultureInfo.InvariantCulture))];

    public static DateTime LocalNow(TimeProvider clock, CompanySetting s) => clock.GetUtcNow().UtcDateTime.AddMinutes(s.UtcOffsetMinutes);
    private static DateOnly Today_(TimeProvider clock, CompanySetting s) => DateOnly.FromDateTime(LocalNow(clock, s));

    private static IEnumerable<string> Refs(JsonObject? values) => (values ?? []).Select(v => v.Value).OfType<JsonObject>().Select(o => o["id"]?.ToString()).OfType<string>().Take(50);

    private static IEnumerable<DateOnly> Dates(JsonNode? n) => n switch
    {
        JsonObject o => o.SelectMany(x => Dates(x.Value)),
        JsonValue v when DatePattern().IsMatch(v.ToString()) && DateOnly.TryParseExact(v.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is >= 1900 and <= 2200 => [d],
        _ => [],
    };

    [GeneratedRegex(@"^\d{4}-\d\d-\d\d$")] private static partial Regex DatePattern();
}
