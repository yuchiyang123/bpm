using System.Globalization;
using System.Text.RegularExpressions;

namespace Bpm.Api.Import;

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

    /// <summary>西元、民國、20240105、1130105、Excel 日期序號都看得懂。</summary>
    public static DateOnly? Date(string s)
    {
        s = Text(s);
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
        if (y < 200) y += 1911;
        return y is >= 1900 and <= 2200 && m is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(y, m) ? new(y, m, d) : null;
    }

    public static decimal? Number(string s) =>
        decimal.TryParse(Unit().Replace(Text(s), "").Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : null;

    [GeneratedRegex(@"\s+")] private static partial Regex Spaces();
    [GeneratedRegex(@"[\s_\-:：*＊./]+")] private static partial Regex Ignored();
    [GeneratedRegex(@"\(.*?\)|（.*?）|\[.*?\]")] private static partial Regex Brackets();
    [GeneratedRegex(@"^(?:民國|西元)?\s*(\d{2,4})\s*[-/.年]\s*(\d{1,2})\s*[-/.月]\s*(\d{1,2})\s*日?(?:[ T]\d{1,2}:\d{2}.*)?$")] private static partial Regex Parts();
    [GeneratedRegex(@"\s*(天|日|小時)$")] private static partial Regex Unit();
}
