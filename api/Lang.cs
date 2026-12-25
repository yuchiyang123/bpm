using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace Bpm.Api;

/// <summary>
/// 語系。原文（繁體中文）就是索引，沒翻到的就顯示原文。
/// 順序：公司自己填的翻譯 → lang/{語系}.json → 原文。
/// </summary>
public static class L
{
    public const string Source = "zh-TW";
    private const char Open = '\u0002', Split = '\u001F', Close = '\u0003';

    private static readonly Dictionary<string, Dictionary<string, string>> Catalogs = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "lang"), "*.json")
        .ToDictionary(f => Path.GetFileNameWithoutExtension(f), f => Json.Read<Dictionary<string, string>>(File.ReadAllText(f)));
    private static readonly AsyncLocal<string?> Current = new();
    private static readonly AsyncLocal<bool> Keeping = new();

    /// <summary>公司自己填的翻譯：語系 → 原文 → 譯文。整份換掉，不在原地改。</summary>
    public static IReadOnlyDictionary<string, Dictionary<string, string>> Words { get; set; } = new Dictionary<string, Dictionary<string, string>>();
    public static IEnumerable<string> All => Catalogs.Keys.Order(StringComparer.Ordinal);
    /// <summary>這個請求的語系。沒有的語系一律當成原文。</summary>
    public static string Lang { get => Current.Value ?? Source; set => Current.Value = Catalogs.ContainsKey(value) ? value : null; }

    [return: NotNullIfNotNull(nameof(text))]
    public static string? T(string? text) => string.IsNullOrEmpty(text) ? text : Keeping.Value ? $"{Open}{text}{Close}" : Find(Lang, text) ?? text;
    public static string T(Message m) => m.ToString();
    public static string Join(IEnumerable<string?> list) => string.Join(T("、"), list);

    /// <summary>內建的翻譯，不含公司自己填的。</summary>
    public static string? BuiltIn(string lang, string text) => Catalogs.GetValueOrDefault(lang)?.GetValueOrDefault(text);
    private static string? Find(string lang, string text) => lang == Source ? null : Words.GetValueOrDefault(lang)?.GetValueOrDefault(text) ?? BuiltIn(lang, text);

    /// <summary>要存進資料庫的訊息：留下句型和內容，讀的人用自己的語系看。用 <see cref="Show"/> 讀回來。</summary>
    public static string Keep(Func<string> make)
    {
        var before = Keeping.Value;
        Keeping.Value = true;
        try { return make(); } finally { Keeping.Value = before; }
    }

    /// <summary>把存起來的訊息轉成現在的語系。沒有記號的文字（舊資料、使用者填的）整句查翻譯。</summary>
    [return: NotNullIfNotNull(nameof(text))]
    public static string? Show(string? text)
    {
        if (text is null || !text.Contains(Open)) return T(text);
        var at = 0;
        return Plain(text, ref at);
    }

    private static string Plain(string s, ref int at)
    {
        var sb = new StringBuilder();
        while (at < s.Length && s[at] is not (Split or Close))
        {
            if (s[at] != Open) { sb.Append(s[at++]); continue; }
            var from = ++at;
            while (at < s.Length && s[at] is not (Split or Close)) at++;
            var key = s[from..at];
            var args = new List<string>();
            while (at < s.Length && s[at] == Split) { at++; args.Add(Plain(s, ref at)); }
            at++;
            sb.Append(Fill(T(key), args));
        }
        return sb.ToString();
    }

    private static string Fill(string format, List<string> args)
    {
        if (args.Count == 0) return format;
        var sb = new StringBuilder();
        for (var i = 0; i < format.Length; i++)
        {
            if (format[i] == '{' && format.IndexOf('}', i) is > 0 and var end && int.TryParse(format.AsSpan(i + 1, end - i - 1), out var n) && n < args.Count) { sb.Append(T(args[n])); i = end; }
            else sb.Append(format[i]);
        }
        return sb.ToString();
    }

    /// <summary>L.T($"最多 {n} 個字") 會用「最多 {0} 個字」去查翻譯。填進去的名稱（關卡、欄位、假別）也會查。</summary>
    [InterpolatedStringHandler]
    public readonly struct Message(int literal, int holes)
    {
        private readonly StringBuilder _format = new(literal + holes * 3);
        private readonly List<string> _args = new(holes);
        public void AppendLiteral(string s) => _format.Append(s);
        public void AppendFormatted<V>(V value, string? format = null)
        {
            _format.Append('{').Append(_args.Count).Append('}');
            _args.Add((value is IFormattable f ? f.ToString(format, CultureInfo.InvariantCulture) : value?.ToString()) ?? "");
        }
        public override string ToString() => Keeping.Value ? $"{Open}{_format}{string.Concat(_args.Select(a => Split + a))}{Close}" : Fill(T(_format.ToString()), _args);
    }
}
