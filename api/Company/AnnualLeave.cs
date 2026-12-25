namespace Bpm.Api.Company;

/// <summary>依年資給特休。天數照勞動基準法第 38 條，行使期間照施行細則第 24 條。純計算，不寫資料庫。</summary>
public static class AnnualLeave
{
    /// <summary>滿這麼多個月的人，這一段期間有幾天。</summary>
    public static int StatutoryDays(int months) => months switch
    {
        < 6 => 0, < 12 => 3, < 24 => 7, < 36 => 10, < 60 => 14, < 120 => 15,
        _ => Math.Min(30, 15 + months / 12 - 9), // 滿十年 16 天，每多一年加一天，最多 30 天
    };

    private sealed record Span(DateOnly From, DateOnly To, decimal Days, int Months);

    private static IEnumerable<Span> Spans(DateOnly start, decimal extra, DateOnly until)
    {
        yield return new(start.AddMonths(6), start.AddYears(1).AddDays(-1), StatutoryDays(6), 6);
        for (var n = 1; start.AddYears(n) <= until; n++)
            yield return new(start.AddYears(n), start.AddYears(n + 1).AddDays(-1), StatutoryDays(n * 12) + extra, n * 12);
    }

    /// <summary>從到職到 until 為止，每一段期間給的額度。</summary>
    public static List<LeaveGrant> Grants(LeaveType type, Employee who, decimal dayMinutes, DateOnly until)
    {
        if (who.EndDate < until) until = who.EndDate.Value;
        if (type.Grant == GrantRule.Manual || who.SeniorityStart is not { } start || start > until) return [];
        if (type.Grant == GrantRule.Anniversary)
            return [.. Spans(start, type.ExtraDays, until).Where(s => s.From <= until).Select(s => Make(s.From, s.To, who.WeeklyHours is null ? s.Days * dayMinutes : Up(s.Days * dayMinutes), L.T($"年資滿{Length(s.Months)}")))];

        var list = new List<LeaveGrant>();
        for (var year = start.AddMonths(6).Year; year <= until.Year; year++)
        {
            var (jan, dec) = (new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));
            var first = start.AddMonths(6);
            // 除不盡的往上進到半小時，不會比法定少
            list.Add(Make(first > jan ? first : jan, dec, Up(YearDays(start, type.ExtraDays, year) * dayMinutes), L.T($"{year} 年，按年資比例")));
        }
        return list;

        static decimal Up(decimal minutes) => Math.Ceiling(Math.Round(minutes, 4) / 30) * 30;
        LeaveGrant Make(DateOnly from, DateOnly to, decimal minutes, string note) =>
            new() { EmployeeId = who.Id, LeaveTypeId = type.Id, Minutes = (int)Math.Round(minutes), ValidFrom = from, ValidTo = to, Note = note, CreatedBy = L.T("系統") };
    }

    /// <summary>曆年制：每一段週年的天數，按落在這一年裡的比例分。半年的那 3 天只跨半年，另外按那半年的比例。</summary>
    private static decimal YearDays(DateOnly start, decimal extra, int year)
    {
        var (jan, dec) = (new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));
        return Spans(start, extra, dec).Sum(s =>
        {
            var overlap = Math.Min(s.To.DayNumber, dec.DayNumber) - Math.Max(s.From.DayNumber, jan.DayNumber) + 1;
            return overlap <= 0 ? 0 : s.Days * overlap / (s.Months == 6 ? s.To.DayNumber - s.From.DayNumber + 1 : dec.DayNumber - jan.DayNumber + 1);
        });
    }

    /// <summary>照到職日算，到這一天為止總共該給幾天。</summary>
    public static decimal Accrued(Employee who, decimal extra, DateOnly on) => who.SeniorityStart is { } start ? Spans(start, extra, on).Where(s => s.From <= on).Sum(s => s.Days) : 0;

    /// <summary>曆年制到這一年為止總共給了幾天（不算進位多給的）。</summary>
    public static decimal GivenByYear(Employee who, decimal extra, int year) =>
        who.SeniorityStart is { } start ? Enumerable.Range(start.Year, Math.Max(0, year - start.Year + 1)).Sum(y => YearDays(start, extra, y)) : 0;

    /// <summary>
    /// 部分工時：照「每週工時 ÷ 全時每週工時」給時數（僱用部分時間工作勞工應行注意事項）。
    /// 每週上班天數和全時一樣、只是每天比較短的人，算出來剛好等於照原天數、用他自己的每日工時休，和規定一致。
    /// </summary>
    public static decimal? PartTimeShare(Employee who, int fullWeekMinutes) =>
        who.WeeklyHours is { } h && h * 60 < fullWeekMinutes ? h * 60 / fullWeekMinutes : null;

    /// <summary>剛上線時會匯入「目前剩幾天」：那一期就以匯入的為準，下一期起自動給。</summary>
    public static IEnumerable<LeaveGrant> Merge(IReadOnlyCollection<LeaveGrant> stored, IEnumerable<LeaveGrant> computed) =>
        stored.Concat(computed.Where(c => !stored.Any(s => s.LeaveTypeId == c.LeaveTypeId && s.IsImported && c.ValidFrom <= s.ValidFrom && s.ValidFrom <= c.ValidTo)));

    public static int Months(DateOnly start, DateOnly on)
    {
        var n = (on.Year - start.Year) * 12 + on.Month - start.Month;
        return start.AddMonths(n) > on ? n - 1 : n;
    }

    public static string Length(int months) => months < 12 ? L.T($" {months} 個月") : months % 12 == 0 ? L.T($" {months / 12} 年") : L.T($" {months / 12} 年 {months % 12} 個月");
}
