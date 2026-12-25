using Bpm.Api.Company;
using Bpm.Api.Forms;
using Bpm.Api.Import;

namespace Bpm.Api.Tests;

/// <summary>不碰資料庫的計算：工作日、額度、算式、資料清洗。</summary>
public class ScheduleTests
{
    private static readonly Shift Day = new() { Id = "D", Name = "日班", Start = 540, End = 1080, BreakStart = 720, BreakEnd = 780 };
    private static readonly Shift Night = new() { Id = "N", Name = "大夜班", Start = 1320, End = 420, BreakStart = 120, BreakEnd = 180 };
    private static readonly HashSet<DayOfWeek> Weekend = [DayOfWeek.Saturday, DayOfWeek.Sunday];

    private static CalendarDay Special(string d, bool work, string name) => new() { Date = DateOnly.Parse(d), IsWorkday = work, Name = name };
    private static WorkSchedule Office(params CalendarDay[] days) => new(Day, Weekend, days.ToDictionary(d => d.Date), new Dictionary<DateOnly, Shift?>());
    private static Period P(string s, string e, string? st = null, string? et = null) =>
        new(DateOnly.Parse(s), st is null ? null : TimeOnly.Parse(st), DateOnly.Parse(e), et is null ? null : TimeOnly.Parse(et));

    [Theory]
    [InlineData("2027-01-04", null, "2027-01-04", null, 480)]
    [InlineData("2027-01-04", null, "2027-01-08", null, 2400)]
    [InlineData("2027-01-04", null, "2027-01-12", null, 3360)] // 中間有週末
    [InlineData("2027-01-09", null, "2027-01-10", null, 0)]    // 整個週末
    [InlineData("2027-01-04", "09:00", "2027-01-04", "12:00", 180)]
    [InlineData("2027-01-04", "11:00", "2027-01-04", "14:00", 120)] // 扣午休
    [InlineData("2027-01-04", "12:00", "2027-01-04", "13:00", 0)]   // 整段都是午休
    [InlineData("2027-01-04", "13:00", "2027-01-05", null, 780)]
    [InlineData("2027-01-04", "18:00", "2027-01-05", "09:00", 0)]   // 下班到隔天上班
    public void Working_minutes(string s, string? st, string e, string? et, int minutes) => Assert.Equal(minutes, Office().Measure(P(s, e, st, et))!.Minutes);

    [Fact]
    public void Holidays_and_makeup_days_follow_the_company_calendar()
    {
        var office = Office(Special("2027-01-01", false, "開國紀念日"), Special("2027-01-09", true, "補班日"));
        var d = office.Measure(P("2026-12-31", "2027-01-10"))!;
        Assert.Equal(7, d.Days); // 12/31、1/4～1/8、1/9 補班
        Assert.Equal((DayKind.Holiday, "開國紀念日", 0), d.Parts.Where(p => p.Date == new DateOnly(2027, 1, 1)).Select(p => (p.Kind, p.Name, p.Minutes)).Single());
        Assert.Equal(DayKind.Makeup, d.Parts.Single(p => p.Date == new DateOnly(2027, 1, 9)).Kind);
        Assert.Equal(11, office.Measure(P("2026-12-31", "2027-01-10"), LeaveUnit.Day, countHolidays: true)!.Days);
    }

    [Theory]
    [InlineData(LeaveUnit.Day, 480)]
    [InlineData(LeaveUnit.HalfDay, 240)]
    [InlineData(LeaveUnit.Hour, 120)]
    [InlineData(LeaveUnit.HalfHour, 90)]
    public void Rounds_up_to_the_smallest_unit(LeaveUnit unit, int minutes) => Assert.Equal(minutes, Office().Measure(P("2027-01-04", "2027-01-04", "09:00", "10:10"), unit)!.Minutes);

    [Fact]
    public void Night_shift_counts_on_the_day_it_starts()
    {
        var roster = new Dictionary<DateOnly, Shift?> { [new(2027, 1, 9)] = Night, [new(2027, 1, 10)] = Night, [new(2027, 1, 11)] = null };
        var s = new WorkSchedule(Day, Weekend, new Dictionary<DateOnly, CalendarDay> { [new(2027, 1, 9)] = Special("2027-01-09", false, "假日") }, roster);
        var d = s.Measure(P("2027-01-09", "2027-01-11"))!; // 週末有排班、週一排休：看班表不看日曆
        Assert.Equal((960, "2027-01-09T22:00", "2027-01-11T07:00"), (d.Minutes, d.From, d.To));
        var early = s.Measure(P("2027-01-10", "2027-01-10", "01:00", "05:00"))!; // 凌晨屬於 1/9 的班，扣掉 2～3 點休息
        Assert.Equal(new DateOnly(2027, 1, 9), early.Parts.First(p => p.Minutes > 0).Date);
        Assert.Equal(180, early.Minutes);
    }

    [Fact]
    public void Refuses_backwards_or_endless_periods()
    {
        Assert.Null(Office().Measure(P("2027-01-05", "2027-01-04")));
        Assert.Null(Office().Measure(P("2027-01-01", "2030-01-01")));
    }

    private static LeaveGrant G(int id, int minutes, string from, string to) => new() { Id = id, Minutes = minutes, ValidFrom = DateOnly.Parse(from), ValidTo = DateOnly.Parse(to) };
    private static LeaveUse U(string d, int m) => new(DateOnly.Parse(d), m);

    [Fact]
    public void Quota_uses_the_earliest_expiring_grant_first()
    {
        LeaveGrant[] grants = [G(1, 480, "2027-01-01", "2027-12-31"), G(2, 480, "2027-01-01", "2027-03-31")];
        LeaveUse[] used = [U("2027-02-01", 480)];
        Assert.Equal(480, LeaveBalance.On(grants, used, new(2027, 2, 2)));
        Assert.Equal(480, LeaveBalance.On(grants, used, new(2027, 6, 1))); // 先用掉三月到期的，年底的還在
        Assert.Equal(0, LeaveBalance.Shortage(grants, used, [U("2027-06-01", 480)]));
        Assert.Equal(480, LeaveBalance.Shortage(grants, used, [U("2027-06-01", 480), U("2027-06-02", 480)]));
        Assert.Equal(480, LeaveBalance.Shortage(grants, [], [U("2028-01-03", 480)])); // 過期了
        Assert.Equal(240, LeaveBalance.On([.. grants[..1], G(3, -240, "2027-01-01", "2027-12-31")], [], new(2027, 5, 1)));
    }

    [Theory]
    [InlineData("單價 * 數量", 300d)]
    [InlineData("(單價 + 50) * 數量 - 10 / 4", 447.5)]
    [InlineData("-單價 + 數量", -97d)]
    [InlineData("SUM(明細.金額) × 1.05", 105d)]
    [InlineData("ROUND(單價 / 數量, 2)", 33.33)]
    [InlineData("max(單價, 數量, 200)", 200d)]
    [InlineData("單價 / (數量 - 3)", null)]
    [InlineData("單價 * 沒填", null)]
    public void Formulas(string expr, double? expected)
    {
        decimal? Get(string k) => k switch { "單價" => 100, "數量" => 3, "明細.金額" => 100, _ => null };
        Assert.Equal((decimal?)expected, Formula.Parse(expr).Evaluate(Get));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1 +")]
    [InlineData("(1 + 2")]
    [InlineData("1 2")]
    [InlineData("明細.金額")]
    [InlineData("ROUND(1,2,3)")]
    [InlineData("a; b")]
    public void Bad_formulas_are_explained(string expr) => Assert.NotEmpty(Assert.Throws<FormatException>(() => Formula.Parse(expr)).Message);

    [Fact]
    public void Deep_nesting_is_refused() => Assert.Throws<FormatException>(() => Formula.Parse(new string('(', 200) + "1" + new string(')', 200)));

    [Theory]
    [InlineData("2024/1/5", "2024-01-05")]
    [InlineData("113/1/5", "2024-01-05")]
    [InlineData("民國113年1月5日", "2024-01-05")]
    [InlineData("1130105", "2024-01-05")]
    [InlineData("20240105", "2024-01-05")]
    [InlineData("45296", "2024-01-05")]
    [InlineData("２０２４－０１－０５", "2024-01-05")]
    [InlineData("2024-01-05 00:00:00", "2024-01-05")]
    [InlineData("2024/2/30", null)]
    [InlineData("上週五", null)]
    [InlineData("5-Jan-2024", "2024-01-05")]
    [InlineData("24/1/5", null)] // 民國或西元分不出來
    [InlineData("03/04/2024", null)]
    public void Reads_dates_however_they_are_written(string text, string? expected) => Assert.Equal(expected, Cleaner.Date(text)?.ToString("yyyy-MM-dd"));
}
