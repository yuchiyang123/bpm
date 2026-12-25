using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bpm.Api.Forms;

namespace Bpm.Api.Components;

/// <summary>各元件共用的讀值與檢查。</summary>
public static class Values
{
    public static string Text(JsonNode v)
    {
        if (v is not JsonValue) throw new FormatException(L.T("格式不對"));
        var s = v.ToString();
        return s.Length <= 20000 ? s : throw new FormatException(L.T("內容太長"));
    }

    public static JsonNode? Number(JsonNode v)
    {
        if (v is JsonValue s && s.GetValueKind() == JsonValueKind.String && string.IsNullOrWhiteSpace(s.ToString())) return null;
        return Decimal(v) is { } d ? JsonValue.Create(d) : throw new FormatException(L.T("請填數字"));
    }

    public static decimal? Decimal(JsonNode? v) => v is JsonValue x
        && x.GetValueKind() is JsonValueKind.Number or JsonValueKind.String
        && decimal.TryParse(x.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    public static string Show(decimal? d) => d?.ToString("0.############", CultureInfo.InvariantCulture) ?? "";

    public static string? Date(JsonNode? v)
    {
        if (v is null) return null;
        var s = Text(v);
        if (s.Length == 0) return null;
        return DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is >= 1900 and <= 2200 ? s : throw new FormatException(L.T("日期格式不對"));
    }

    public static string? Time(JsonNode? v)
    {
        if (v is null) return null;
        var s = Text(v);
        if (s.Length == 0) return null;
        return TimeOnly.TryParseExact(s, ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var t)
            ? t.ToString("HH:mm", CultureInfo.InvariantCulture) : throw new FormatException(L.T("時間格式不對"));
    }

    public static bool IsTrue(JsonNode? v) => v is JsonValue x && x.GetValueKind() == JsonValueKind.True;

    public static string? CheckCount(FormRules? r, int count, string unit) =>
        r?.MinItems is { } min && count < min ? L.T($"至少 {min} {unit}") : r?.MaxItems is { } max && count > max ? L.T($"最多 {max} {unit}") : null;

    public static string? CheckDate(FormRules? r, string s) =>
        r?.MinDate is { Length: > 0 } min && string.CompareOrdinal(s, min) < 0 ? L.T($"不能早於 {min}")
        : r?.MaxDate is { Length: > 0 } max && string.CompareOrdinal(s, max) > 0 ? L.T($"不能晚於 {max}") : null;

    public static IEnumerable<(string, string)> CheckOptions(List<FormOption>? options, string name)
    {
        if (options is not { Count: > 0 }) yield return ("bad-options", L.T($"「{name}」沒有選項。"));
        else if (options.Any(o => o.Value.Length == 0)) yield return ("bad-options", L.T($"「{name}」有空白的選項。"));
        else if (options.GroupBy(o => o.Value).Any(g => g.Count() > 1)) yield return ("bad-options", L.T($"「{name}」有重複的選項。"));
    }
}
