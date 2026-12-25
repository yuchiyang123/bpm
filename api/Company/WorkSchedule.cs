using System.Globalization;

namespace Bpm.Api.Company;

public enum DayKind { Work, Makeup, Off, Holiday }

/// <summary>某一天要不要上班、上什麼班。</summary>
public sealed record DayPlan(DayKind Kind, string Name, Shift? Shift);

/// <param name="Minutes">這天算進去的分鐘數；0 代表扣掉不算。</param>
/// <param name="Full">這天整天的分鐘數。</param>
public sealed record DayPart(DateOnly Date, int Minutes, int Full, DayKind Kind, string Name);

public sealed record Duration(int Minutes, decimal Days, string From, string To, List<DayPart> Parts);

public sealed record Period(DateOnly Start, TimeOnly? StartTime, DateOnly End, TimeOnly? EndTime);

/// <summary>一個人的工作時間：當天有排班看排班，沒有就看公司日曆。純計算。</summary>
public sealed class WorkSchedule(
    Shift standard, IReadOnlySet<DayOfWeek> weeklyOff,
    IReadOnlyDictionary<DateOnly, CalendarDay> calendar, IReadOnlyDictionary<DateOnly, Shift?> roster)
{
    public const int MaxDays = 366;
    private const int DayMinutes = 1440;

    /// <summary>標準的一天有幾分鐘，額度的天數用它換算。</summary>
    public int StandardMinutes { get; } = Minutes(standard);

    public DayPlan PlanOf(DateOnly d)
    {
        if (roster.TryGetValue(d, out var shift)) return shift is null ? new(DayKind.Off, "排休", null) : new(DayKind.Work, shift.Name, shift);
        if (calendar.TryGetValue(d, out var day))
            return day.IsWorkday ? new(DayKind.Makeup, day.Name, standard) : new(DayKind.Holiday, day.Name.Length > 0 ? day.Name : "假日", null);
        return weeklyOff.Contains(d.DayOfWeek) ? new(DayKind.Off, "例假日", null) : new(DayKind.Work, standard.Name, standard);
    }

    /// <summary>
    /// 一段期間佔了多少工作時間。沒有指定幾點就是整個班；大夜班跨日的部分算在上班那一天。
    /// </summary>
    /// <param name="unit">每天未滿一個單位的部分進位。</param>
    /// <param name="countHolidays">休假日也算一整天。</param>
    public Duration? Measure(Period p, LeaveUnit? unit = null, bool countHolidays = false)
    {
        if (p.End < p.Start || p.End.DayNumber - p.Start.DayNumber >= MaxDays) return null;
        var parts = new List<DayPart>();
        long? first = null, last = null;
        // 有指定開始時間時，前一天的大夜班可能還沒下班
        for (var d = p.StartTime is null ? p.Start : p.Start.AddDays(-1); d <= p.End; d = d.AddDays(1))
        {
            var plan = PlanOf(d);
            var origin = (long)d.DayNumber * DayMinutes;
            if (plan.Shift is null)
            {
                if (d < p.Start) continue;
                parts.Add(new(d, countHolidays ? StandardMinutes : 0, StandardMinutes, plan.Kind, plan.Name));
                if (countHolidays) (first, last) = (first ?? origin, origin + DayMinutes);
                continue;
            }

            var (start, end, rests, resume) = Hours(plan.Shift);
            var from = p.StartTime is { } st ? At(p.Start, st) - origin : long.MinValue / 4;
            var to = p.EndTime is { } et ? At(p.End, et) - origin : long.MaxValue / 4;
            var (a, b) = (Math.Max(start, from), Math.Min(end, to));
            var minutes = a < b ? (int)(b - a - Math.Max(0, Math.Min(b, resume) - Math.Max(a, rests))) : 0;
            if (minutes <= 0)
            {
                if (d >= p.Start) parts.Add(new(d, 0, Minutes(plan.Shift), plan.Kind, plan.Name));
                continue;
            }
            var full = Minutes(plan.Shift);
            parts.Add(new(d, RoundUp(minutes, full, unit), full, plan.Kind, plan.Name));
            (first, last) = (first ?? origin + a, origin + b);
        }
        return new(parts.Sum(x => x.Minutes), parts.Sum(x => (decimal)x.Minutes / x.Full), Stamp(first), Stamp(last), parts);
    }

    private static int RoundUp(int minutes, int full, LeaveUnit? unit)
    {
        var step = unit switch { LeaveUnit.Day => full, LeaveUnit.HalfDay => (full + 1) / 2, LeaveUnit.Hour => 60, LeaveUnit.HalfHour => 30, _ => 1 };
        return Math.Min(full, (minutes + step - 1) / step * step);
    }

    private static long At(DateOnly d, TimeOnly t) => (long)d.DayNumber * DayMinutes + t.Hour * 60 + t.Minute;

    private static string Stamp(long? m) => m is { } x
        ? DateOnly.FromDayNumber((int)(x / DayMinutes)).ToDateTime(new TimeOnly((int)(x % DayMinutes) / 60, (int)(x % 60))).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture) : "";

    private static (int Start, int End, int BreakStart, int BreakEnd) Hours(Shift s)
    {
        var end = s.End <= s.Start ? s.End + DayMinutes : s.End;
        if (s is not { BreakStart: { } b, BreakEnd: { } e }) return (s.Start, end, end, end);
        if (b < s.Start) b += DayMinutes;
        if (e <= b) e += DayMinutes;
        return (s.Start, end, b, Math.Min(e, end));
    }

    public static int Minutes(Shift s)
    {
        var (start, end, b, e) = Hours(s);
        return end - start - Math.Max(0, e - b);
    }
}
