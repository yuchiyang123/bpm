using Bpm.Api.Company;
using Bpm.Api.Data;
using Bpm.Api.Import;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Seed;

/// <summary>新公司一開始就有的資料：班別、辦公日曆、假別範本。示範模式另外放一個小公司。</summary>
public static class CompanySeed
{
    private const string Template = "範本，天數與規則請人資確認後再啟用。";

    public static async Task EnsureAsync(BpmDb db, bool demo, TimeProvider clock)
    {
        if (!await db.Shifts.AnyAsync())
            db.AddRange(
                new Shift { Id = "D", Name = "日班", Start = 9 * 60, End = 18 * 60, BreakStart = 12 * 60, BreakEnd = 13 * 60 },
                new Shift { Id = "N", Name = "大夜班", Start = 22 * 60, End = 7 * 60, BreakStart = 2 * 60, BreakEnd = 3 * 60 });
        if (!await db.CompanySettings.AnyAsync()) db.Add(new CompanySetting { DefaultShiftId = "D" });
        // 行政院人事行政總處公布的辦公日曆，只留和一般週休二日不一樣或有名稱的日子
        if (!await db.Calendar.AnyAsync())
            foreach (var year in new[] { 2026, 2027 }) db.AddRange(Official(year));
        if (!await db.LeaveTypes.AnyAsync()) db.AddRange(Types(demo));
        await db.SaveChangesAsync();
        if (!demo) return;
        if (!await db.Employees.AnyAsync()) { await DemoAsync(db, clock); return; }
        // 舊版的示範員工沒有分機和 Email
        foreach (var e in (await db.Employees.Where(e => e.Extension == "" && e.Email == "").ToListAsync()).Where(e => People.Any(p => (p.Id, p.User, p.Name) == (e.Id, e.UserId, e.Name))))
            (e.Extension, e.Email) = Contact(e.Id, e.UserId);
        await db.SaveChangesAsync();
        // 舊版示範資料每人固定 7 天特休；換成依年資算。只動系統自己放的示範額度
        var fixedDays = db.LeaveGrants.Where(g => g.LeaveTypeId == "annual" && g.CreatedBy == "系統" && g.Note == "示範額度");
        if (await db.LeaveTypes.FirstOrDefaultAsync(t => t.Id == "annual" && t.Grant == GrantRule.Manual) is { } annual && await fixedDays.AnyAsync())
        {
            db.RemoveRange(await fixedDays.ToListAsync());
            annual.Grant = GrantRule.Anniversary;
            await db.SaveChangesAsync();
        }
    }

    private static IEnumerable<CalendarDay> Official(int year)
    {
        using var s = typeof(CompanySeed).Assembly.GetManifestResourceStream($"Bpm.Api.Seed.calendar-{year}.csv")!;
        using var m = new MemoryStream();
        s.CopyTo(m);
        foreach (var r in SheetReader.Read("x.csv", m.ToArray()).Skip(1))
            if (Cleaner.Date(r[0]) is { } date && (r[2] == "2" != date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || r[3].Length > 0))
                yield return new() { Date = date, IsWorkday = r[2] != "2", Name = r[3] };
    }

    private static IEnumerable<LeaveType> Types(bool demo)
    {
        var sort = 0;
        LeaveType T(string id, string name, LeaveUnit unit, bool quota = false, bool proof = false, bool holidays = false, bool on = false, GrantRule grant = GrantRule.Manual) => new()
        {
            Id = id, Name = name, Unit = unit, UsesQuota = quota, Grant = grant, NeedsProof = proof, CountHolidays = holidays, Enabled = demo && on, Sort = ++sort, Note = demo && on ? "" : Template,
        };
        return
        [
            T("annual", "特休", LeaveUnit.Hour, quota: true, on: true, grant: GrantRule.Anniversary), T("comp", "補休", LeaveUnit.Hour, quota: true, on: true),
            T("personal", "事假", LeaveUnit.Hour, on: true), T("sick", "病假", LeaveUnit.Hour, proof: true, on: true),
            T("official", "公假", LeaveUnit.Hour, proof: true), T("family", "家庭照顧假", LeaveUnit.Hour, quota: true), T("menstrual", "生理假", LeaveUnit.Day),
            T("marriage", "婚假", LeaveUnit.Day, quota: true, proof: true), T("funeral", "喪假", LeaveUnit.HalfDay, quota: true, proof: true),
            T("maternity", "產假", LeaveUnit.Day, proof: true, holidays: true), T("paternity", "陪產檢及陪產假", LeaveUnit.HalfDay, quota: true, proof: true), T("injury", "公傷病假", LeaveUnit.Day, proof: true),
        ];
    }

    private static readonly (string Id, string User, string Name, string Dept, string Title, string? Boss)[] People =
    [
        ("A001", "ceo", "陸承恩", "總經理室", "總經理", null), ("A002", "director", "邱振宇", "營運處", "處長", "A001"), ("A003", "cfo", "高雅琪", "財務處", "財務長", "A001"),
        ("A010", "manager", "許文柏", "業務部", "經理", "A002"), ("A011", "manager2", "葉佳穎", "採購部", "經理", "A002"), ("A012", "legal", "沈柏勳", "法務部", "法務", "A002"),
        ("A013", "compliance", "方詠晴", "法務部", "法遵", "A002"), ("A014", "hr", "林書妤", "人資部", "人資", "A002"), ("A015", "designer", "戴明哲", "資訊部", "流程管理員", "A002"),
        ("A020", "applicant", "周以安", "業務部", "專員", "A010"), ("A021", "intake", "江宜庭", "業務部", "助理", "A010"), ("A022", "procurement", "簡立群", "採購部", "採購", "A011"),
        ("A023", "security", "魏子軒", "資訊部", "資安值班", "A015"), ("A024", "finance", "蘇曼如", "財務處", "會計", "A003"), ("A025", "board", "范書瑋", "總經理室", "董事會秘書", "A001"), ("A026", "audit", "梁庭瑜", "稽核室", "稽核", "A001"),
    ];

    private static (string Extension, string Email) Contact(string id, string user) => ($"2{id[1..]}", $"{user}@example.com");

    /// <summary>登入帳號對應角色切換裡的人。特休依年資算，補休是示範數字。</summary>
    private static async Task DemoAsync(BpmDb db, TimeProvider clock)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now.AddHours(8));
        // 年資有長有短，特休天數才看得出差別
        var hired = People.Select((p, i) => (p.Id, Date: new DateOnly(2003 + i * 5 % 22, 1 + i * 7 % 12, 1 + i * 11 % 28))).ToDictionary(x => x.Id, x => x.Date);
        (hired["A020"], hired["A021"]) = (new(2024, 6, 3), today.AddMonths(-4));
        foreach (var p in People)
        {
            var (extension, email) = Contact(p.Id, p.User);
            db.Add(new Employee
            {
                Id = p.Id, UserId = p.User, Name = p.Name, Department = p.Dept, Title = p.Title, Extension = extension, Email = email, ManagerId = p.Boss, HireDate = hired[p.Id],
                DelegateId = p.Id switch { "A010" => "A011", "A011" => "A010", "A002" => "A003", _ => null }, ShiftId = p.Id == "A023" ? "N" : null,
            });
        }
        db.Add(new LeaveGrant { EmployeeId = "A020", LeaveTypeId = "comp", Minutes = 8 * 60, ValidFrom = new(today.Year, 1, 1), ValidTo = new(today.Year + 1, 6, 30), Note = "示範額度", CreatedAt = now, CreatedBy = "系統" });
        // 值班的人做四休二，和週末、國定假日無關
        for (var i = 0; i < 90; i++) db.Add(new RosterDay { EmployeeId = "A023", Date = today.AddDays(i), ShiftId = i % 6 < 4 ? "N" : null });
        await db.SaveChangesAsync();
    }
}
