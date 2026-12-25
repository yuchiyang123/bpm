using System.Text.RegularExpressions;

namespace Bpm.Api.Import;

/// <summary>最常見的班表長相：一人一列、日期橫排。轉成「一列是一個人的一天」。</summary>
public static partial class RosterGrid
{
    public const string Date = "日期", Shift = "班別";
    private const int MinDays = 7;

    /// <param name="Title">欄位名稱那一列（從 0 起算）。</param>
    /// <param name="NeedMonth">標題只有幾號，又找不到是哪個月。</param>
    public sealed record Grid(int Title, List<SheetRow> Rows, DateOnly? Month, bool NeedMonth);

    public static Grid? Read(List<SheetRow> sheet, string fileName, string sheetName, DateOnly? month, Func<string, bool> known)
    {
        for (var at = 0; at < Math.Min(10, sheet.Count); at++)
        {
            var cells = sheet[at].Cells.Select(Cleaner.Text).ToArray();
            // 橫排的日期要連續，才不會把一般的數字欄當成日期
            var days = new List<(int Column, DateOnly? Full, int Month, int Day)>();
            for (var c = 0; c < cells.Length; c++)
            {
                if (cells[c].Length == 0 || Parse(cells[c]) is not { } d) { if (days.Count >= MinDays) break; if (cells[c].Length > 0) days.Clear(); continue; }
                if (days.Count > 0 && !Follows(days[^1], d)) { if (days.Count >= MinDays) break; days.Clear(); }
                days.Add((c, d.Full, d.Month, d.Day));
            }
            if (days.Count < MinDays) continue;

            var first = days[0];
            var titles = sheet.Take(at + 1).SelectMany(r => r.Cells).Append(sheetName).Append(fileName).Select(Cleaner.Text);
            var start = first.Full ?? month ?? titles.Select(MonthOf).FirstOrDefault(m => m is not null);
            if (start is { } s && first.Full is null) start = new(s.Year, first.Month > 0 ? first.Month : s.Month, 1);

            var left = Enumerable.Range(0, first.Column).ToList();
            var used = new HashSet<string>();
            var headers = left.Select(c =>
            {
                var above = sheet.Take(at + 1).Select(r => c < r.Cells.Length ? Cleaner.Text(r.Cells[c]) : "").Where(t => t.Length > 0).Reverse().ToList();
                var name = above.FirstOrDefault(known) ?? above.FirstOrDefault(t => MonthOf(t) is null) ?? L.T($"第 {c + 1} 欄");
                return used.Add(name) ? name : $"{name} ({c + 1})";
            }).ToList();
            var rows = new List<SheetRow> { new(sheet[at].Number, [.. headers, Date, Shift]) };
            foreach (var r in sheet.Skip(at + 1))
            {
                string At(int c) => c < r.Cells.Length ? Cleaner.Text(r.Cells[c]) : "";
                var plan = days.Select(d => At(d.Column)).ToList();
                // 日期下面常多一列星期
                if (plan.All(p => p.Length == 0) || plan.Where(p => p.Length > 0).All(p => Weekday().IsMatch(p))) continue;
                var who = left.Select(At).ToArray();
                for (var i = 0; i < days.Count; i++)
                    if (plan[i].Length > 0) rows.Add(new(r.Number, [.. who, start is null ? "?" : On(start.Value, days, i).ToString("yyyy-MM-dd"), plan[i]]));
                if (rows.Count > SheetReader.MaxRows * 2) throw AppException.Invalid(L.T("這份班表太大，請拆成幾個檔案。"));
            }
            return new(at, rows, start, start is null);
        }
        return null;
    }

    /// <summary>每一欄都是前一欄的隔天，所以從第一天往後數就好，跨月的班表也對。</summary>
    private static DateOnly On(DateOnly start, List<(int Column, DateOnly? Full, int Month, int Day)> days, int i)
    {
        if (days[i].Full is { } full) return full;
        var from = new DateOnly(start.Year, start.Month, 1);
        var turned = days.Take(i + 1).Zip(days.Skip(1).Take(i)).Count(p => p.Second.Day < p.First.Day);
        var month = from.AddMonths(turned);
        return new(month.Year, month.Month, Math.Min(days[i].Day, DateTime.DaysInMonth(month.Year, month.Month)));
    }

    private static bool Follows((int Column, DateOnly? Full, int Month, int Day) a, (DateOnly? Full, int Month, int Day) b) =>
        a.Full is { } x && b.Full is { } y ? y == x.AddDays(1) : a.Full is null && b.Full is null && (b.Day == a.Day + 1 || (b.Day == 1 && a.Day >= 28));

    private static (DateOnly? Full, int Month, int Day)? Parse(string s)
    {
        var m = Day().Match(s);
        if (m.Success && int.Parse(m.Groups[2].Value) is >= 1 and <= 31 and var d)
        {
            var month = m.Groups[1].Success ? int.Parse(m.Groups[1].Value) : 0;
            return month <= 12 ? (null, month, d) : null;
        }
        return Cleaner.Date(Bracket().Replace(s, "")) is { } full ? (full, full.Month, full.Day) : null;
    }

    /// <summary>「2019.9月班表」「115年9月」「11509班表」「2027-01」。</summary>
    public static DateOnly? MonthOf(string s)
    {
        foreach (var m in Months().Matches(s).Concat(Packed().Matches(s)))
        {
            var (y, n) = (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
            if (y < 1911) y += 1911;
            if (y is >= 2000 and <= 2100 && n is >= 1 and <= 12) return new(y, n, 1);
        }
        return null;
    }

    [GeneratedRegex(@"^(?:(\d{1,2})\s*[/月.-]\s*)?(\d{1,2})\s*[日號]?\s*(?:\(?\s*(?:週|星期)?[一二三四五六日]\s*\)?)?$")] private static partial Regex Day();
    [GeneratedRegex(@"\(.*?\)")] private static partial Regex Bracket();
    [GeneratedRegex(@"^(?:週|星期|\()?[一二三四五六日]\)?$|^(?:mon|tue|wed|thu|fri|sat|sun)", RegexOptions.IgnoreCase)] private static partial Regex Weekday();
    [GeneratedRegex(@"(?<!\d)(\d{3,4})\s*(?:年|[./-])\s*(\d{1,2})(?!\d)")] private static partial Regex Months();
    [GeneratedRegex(@"(?<!\d)(20\d\d|1\d\d)(0[1-9]|1[0-2])(?!\d)")] private static partial Regex Packed();
}
