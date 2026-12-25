using System.Globalization;
using System.Text.RegularExpressions;

namespace Bpm.Api.Import;

public enum DateOrder { MonthFirst, DayFirst }

/// <summary>把各公司不同寫法的值整理成同一種。</summary>
public static partial class Cleaner
{
    /// <summary>全形英數轉半形、連續空白縮成一個、去頭去尾。</summary>
    public static string Text(string? s) => s is null ? "" : Spaces().Replace(string.Concat(s.Select(c => c switch
    {
        '\u3000' or '\u00A0' => ' ', '\u200B' or '\uFEFF' => ' ', >= '\uFF01' and <= '\uFF5E' => (char)(c - 0xFEE0), _ => c,
    })), " ").Trim();

    /// <summary>比對欄位名稱用：不管空白、大小寫和括號裡的補充說明。</summary>
    public static string Header(string s) => Ignored().Replace(Brackets().Replace(Text(s), ""), "").ToLowerInvariant();

    /// <summary>西元、民國、20240105、1130105、5-Jan-2024、Excel 日期序號都看得懂。</summary>
    /// <param name="order">年在最後面的寫法（03/04/2024）哪個在前；沒指定就不猜。</param>
    public static DateOnly? Date(string s, DateOrder? order = null)
    {
        s = Text(s);
        if (YearLast(s) is { } p) return order switch { DateOrder.MonthFirst => Make(p.Year, p.First, p.Second), DateOrder.DayFirst => Make(p.Year, p.Second, p.First), _ => null };
        if (DateOnly.TryParseExact(s, ["d-MMM-yyyy", "d MMM yyyy", "d MMMM yyyy", "MMM d, yyyy", "MMMM d, yyyy", "d/MMM/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var named)) return named;
        var m = Parts().Match(s);
        if (m.Success) return Make(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value));
        if (s.All(char.IsAsciiDigit))
        {
            if (s.Length == 8) return Make(int.Parse(s[..4]), int.Parse(s[4..6]), int.Parse(s[6..]));
            if (s.Length == 7) return Make(int.Parse(s[..3]), int.Parse(s[3..5]), int.Parse(s[5..]));
            if (s.Length == 6 && int.Parse(s[..2]) >= 40) return Make(int.Parse(s[..2]), int.Parse(s[2..4]), int.Parse(s[4..]));
            if (s.Length == 5 && int.Parse(s) is > 10_000 and < 80_000 and var serial) return new DateOnly(1899, 12, 30).AddDays(serial);
        }
        return null;
    }

    private static DateOnly? Make(int y, int m, int d)
    {
        if (y < 40) return null; // 24/1/5 可能是民國也可能是西元，不猜
        if (y < 200) y += 1911;
        return y is >= 1900 and <= 2200 && m is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, m) ? new(y, m, d) : null;
    }

    /// <summary>03/04/2024 這種年在最後的日期。</summary>
    public static (int First, int Second, int Year)? YearLast(string s) =>
        YearLastPattern().Match(Text(s)) is { Success: true } m ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)) : null;

    /// <summary>「7」「7天」「24小時」「3天4小時」。沒寫單位時照 plainIsHours。</summary>
    public static (decimal Days, decimal Hours)? Amount(string s, bool plainIsHours)
    {
        s = Text(s).Replace(",", "");
        if (decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n)) return plainIsHours ? (0, n) : (n, 0);
        var m = AmountPattern().Match(s);
        decimal Part(int i) => m.Groups[i].Success ? decimal.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture) : 0;
        return m.Success && s.Length > 0 ? (Part(1), Part(2)) : null;
    }

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"[\s_\-:：*＊./]+")] private static partial Regex Ignored();
    [GeneratedRegex(@"\(.*?\)|（.*?）|\[.*?\]")] private static partial Regex Brackets();
    [GeneratedRegex(@"^(?:民國|西元)?\s*(\d{2,4})\s*[-/.年]\s*(\d{1,2})\s*[-/.月]\s*(\d{1,2})\s*日?(?:[ T]\d{1,2}:\d{2}.*)?$")] private static partial Regex Parts();
    [GeneratedRegex(@"^(\d{1,2})[-/.](\d{1,2})[-/.](\d{4})(?: \d{1,2}:\d{2}.*)?$")] private static partial Regex YearLastPattern();
    [GeneratedRegex(@"^(?:(\d+(?:\.\d+)?)\s*(?:天|日|days?|d))?\s*(?:(\d+(?:\.\d+)?)\s*(?:小時|時|hours?|hrs?|h))?$", RegexOptions.IgnoreCase)] private static partial Regex AmountPattern();
}
