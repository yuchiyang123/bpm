using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Bpm.Api.Flow;

namespace Bpm.Api.Forms;

public sealed record FileRef(Guid Id, string Name, long Size);

public sealed record FormResult(JsonObject Data, JsonObject Submitted, Dictionary<string, string> Errors);

/// <summary>整理、計算、驗證填表的值。前端也有一份即時檢查，這裡才是準的。</summary>
public static partial class FormValues
{
    /// <summary>
    /// 把某個角色送來的值併進案件資料。只收「這一關（或申請人）負責的欄位」，其他欄位送來也不理。
    /// </summary>
    /// <param name="nodeId">關卡 id；null 代表申請人。</param>
    /// <param name="validate">存草稿時為 false：只整理格式，不檢查必填與範圍。</param>
    public static FormResult Apply(FormSchema schema, JsonObject current, JsonObject? submitted, string? nodeId,
        Func<Guid, FileRef?> findFile, bool validate = true)
    {
        var data = (JsonObject)current.DeepClone();
        var errors = new Dictionary<string, string>();
        var inputs = schema.All().Where(c => ComponentTypes.IsInput(c.Type)).ToList();
        var mine = inputs.Where(c => c.FilledByStage(nodeId)).ToList();

        foreach (var c in mine)
        {
            try { data[c.Key] = Normalize(c, submitted?[c.Key], findFile); }
            catch (FormatException e) { data[c.Key] = null; errors[c.Key] = e.Message; }
        }

        var hidden = Settle(schema, data, mine);
        foreach (var k in hidden) errors.Remove(k);
        if (validate)
            foreach (var c in mine.Where(c => !hidden.Contains(c.Key) && !errors.ContainsKey(c.Key)))
                if (Check(c, data[c.Key]) is { } message) errors[c.Key] = message;

        var part = new JsonObject();
        foreach (var c in mine.Where(c => !hidden.Contains(c.Key))) part[c.Key] = data[c.Key]?.DeepClone();
        return new(data, part, errors);
    }

    /// <summary>算合計、清掉被隱藏的欄位。隱藏會影響其他欄位的條件，所以重複到穩定為止。</summary>
    private static HashSet<string> Settle(FormSchema schema, JsonObject data, List<FormComponent> mine)
    {
        var editable = mine.Select(c => c.Key).ToHashSet();
        var hidden = new HashSet<string>();
        for (var round = 0; round < 8; round++)
        {
            foreach (var c in mine)
                if (c.Props?.SumFrom is { Length: > 0 } from) data[c.Key] = hidden.Contains(c.Key) ? null : JsonValue.Create(Sum(data, from));

            var next = HiddenKeys(schema, data);
            foreach (var k in next.Where(editable.Contains)) data[k] = null;
            if (next.SetEquals(hidden)) break;
            hidden = next;
        }
        return hidden;
    }

    public static HashSet<string> HiddenKeys(FormSchema schema, JsonObject data)
    {
        var byKey = schema.All().Where(c => ComponentTypes.IsInput(c.Type)).GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.First());
        string Get(string key) => byKey.TryGetValue(key, out var c) ? ToFlowText(c, data[key]) : "";
        var hidden = new HashSet<string>();
        void Visit(IEnumerable<FormComponent> list, bool parentHidden)
        {
            foreach (var c in list)
            {
                var h = parentHidden || !Conditions.Evaluate(c.VisibleWhen, Get);
                if (h && ComponentTypes.IsInput(c.Type)) hidden.Add(c.Key);
                foreach (var slot in c.Slots ?? []) Visit(slot, h);
            }
        }
        Visit(schema.Components, false);
        return hidden;
    }

    private static decimal Sum(JsonObject data, string from)
    {
        var dot = from.IndexOf('.');
        if (dot < 1 || data[from[..dot]] is not JsonArray rows) return 0;
        return rows.OfType<JsonObject>().Sum(r => AsDecimal(r[from[(dot + 1)..]]) ?? 0);
    }

    /// <summary>元件的值 → 流程條件比對用的文字。</summary>
    public static string ToFlowText(FormComponent c, JsonNode? value) => value switch
    {
        null => c.Type is "checkbox" or "switch" ? c.Props?.FalseValue ?? "否" : "",
        JsonValue v when v.GetValueKind() is JsonValueKind.True or JsonValueKind.False =>
            v.GetValueKind() == JsonValueKind.True ? c.Props?.TrueValue ?? "是" : c.Props?.FalseValue ?? "否",
        JsonValue v when v.GetValueKind() == JsonValueKind.Number => AsDecimal(v)?.ToString("0.############", CultureInfo.InvariantCulture) ?? "",
        JsonValue v => v.ToString(),
        JsonArray a => string.Join(",", a.OfType<JsonValue>()),
        _ => "",
    };

    public static Dictionary<string, string> ToFlowData(FormSchema schema, FlowBinding binding, JsonObject data)
    {
        var byKey = schema.All().Where(c => ComponentTypes.IsInput(c.Type)).GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.First());
        return binding.FieldMap.Where(m => byKey.ContainsKey(m.Value)).ToDictionary(m => m.Key, m =>
        {
            var c = byKey[m.Value];
            // 隱藏而沒有填的開關不該被當成「否」
            return data.ContainsKey(m.Value) && data[m.Value] is { } v ? ToFlowText(c, v) : "";
        });
    }

    private static JsonNode? Normalize(FormComponent c, JsonNode? v, Func<Guid, FileRef?> findFile)
    {
        if (c.Type is "checkbox" or "switch") return JsonValue.Create(v is JsonValue b && b.GetValueKind() == JsonValueKind.True);
        if (v is null) return null;
        switch (c.Type)
        {
            case "number" or "currency":
                return Number(v);
            case "multiselect" or "checkboxgroup":
                if (v is not JsonArray list) throw new FormatException("格式不對");
                return new JsonArray([.. list.OfType<JsonValue>().Select(x => x.ToString()).Distinct().Select(x => (JsonNode)JsonValue.Create(x)!)]);
            case "daterange":
                if (v is not JsonObject range) throw new FormatException("格式不對");
                var (start, end) = (Date(range["start"]), Date(range["end"]));
                return start is null && end is null ? null : new JsonObject { ["start"] = start, ["end"] = end };
            case "date":
                return Date(v) is { } d ? JsonValue.Create(d) : null;
            case "time":
                var t = Text(v);
                if (t.Length == 0) return null;
                return TimeOnly.TryParseExact(t, ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
                    ? JsonValue.Create(time.ToString("HH:mm", CultureInfo.InvariantCulture)) : throw new FormatException("時間格式不對");
            case "file":
                if (v is not JsonArray files) throw new FormatException("格式不對");
                var refs = new JsonArray();
                foreach (var f in files.OfType<JsonObject>())
                {
                    // 檔名和大小以伺服器的紀錄為準
                    var found = Guid.TryParse(f["id"]?.ToString(), out var id) ? findFile(id) : null;
                    if (found is null) throw new FormatException("找不到上傳的檔案，請重新上傳");
                    refs.Add(new JsonObject { ["id"] = found.Id.ToString(), ["name"] = found.Name, ["size"] = found.Size });
                }
                return refs.Count == 0 ? null : refs;
            case "table":
                if (v is not JsonArray rows) throw new FormatException("格式不對");
                if (rows.Count > 500) throw new FormatException("表格最多 500 列");
                var result = new JsonArray();
                foreach (var row in rows.OfType<JsonObject>())
                {
                    var clean = new JsonObject();
                    foreach (var col in c.Columns ?? [])
                        clean[col.Key] = col.Type switch
                        {
                            "checkbox" => JsonValue.Create(row[col.Key] is JsonValue x && x.GetValueKind() == JsonValueKind.True),
                            "number" or "currency" => row[col.Key] is { } n ? Number(n) : null,
                            "date" => Date(row[col.Key]) is { } cd ? JsonValue.Create(cd) : null,
                            _ => row[col.Key] is { } s ? JsonValue.Create(Text(s)) : null,
                        };
                    result.Add(clean);
                }
                return result;
            default:
                var text = Text(v);
                return text.Length == 0 ? null : JsonValue.Create(text);
        }
    }

    private static string Text(JsonNode v)
    {
        if (v is not JsonValue) throw new FormatException("格式不對");
        var s = v.ToString();
        return s.Length <= 20000 ? s : throw new FormatException("內容太長");
    }

    private static JsonNode? Number(JsonNode v)
    {
        if (v is JsonValue s && s.GetValueKind() == JsonValueKind.String && string.IsNullOrWhiteSpace(s.ToString())) return null;
        return AsDecimal(v) is { } d ? JsonValue.Create(d) : throw new FormatException("請填數字");
    }

    private static decimal? AsDecimal(JsonNode? v) => v is JsonValue x
        && x.GetValueKind() is JsonValueKind.Number or JsonValueKind.String
        && decimal.TryParse(x.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;

    private static string? Date(JsonNode? v)
    {
        if (v is null) return null;
        var s = Text(v);
        if (s.Length == 0) return null;
        return DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? s : throw new FormatException("日期格式不對");
    }

    private static string? Check(FormComponent c, JsonNode? v)
    {
        var r = c.Rules ?? new();
        var empty = v is null || (v is JsonArray a0 && a0.Count == 0) || (c.Type == "checkbox" && v.GetValueKind() == JsonValueKind.False);
        if (empty) return !c.Required ? null : c.Type switch
        {
            "checkbox" => "請勾選",
            "select" or "radio" or "multiselect" or "checkboxgroup" => "請選擇",
            "file" => "請上傳檔案",
            "table" => "請至少填一列",
            _ => "必填",
        };

        switch (c.Type)
        {
            case "text" or "textarea":
                var s = v!.ToString();
                if (r.MinLength is { } min && s.Length < min) return $"至少 {min} 個字";
                if (r.MaxLength is { } max && s.Length > max) return $"最多 {max} 個字";
                return CheckFormat(r, s);
            case "number" or "currency":
                var n = AsDecimal(v)!.Value;
                if (r.Min is { } lo && n < lo) return $"不能小於 {lo:0.####}";
                if (r.Max is { } hi && n > hi) return $"不能大於 {hi:0.####}";
                var decimals = c.Props?.Decimals ?? (c.Type == "currency" ? 2 : 6);
                return decimal.Round(n, Math.Clamp(decimals, 0, 12)) != n ? (decimals == 0 ? "請填整數" : $"最多 {decimals} 位小數") : null;
            case "date":
                return CheckDate(r, v!.ToString());
            case "daterange":
                var (start, end) = (v!["start"]?.ToString(), v["end"]?.ToString());
                if (start is null || end is null) return "起訖日期都要填";
                return string.CompareOrdinal(start, end) > 0 ? "結束日期不能早於開始日期" : CheckDate(r, start) ?? CheckDate(r, end);
            case "select" or "radio":
                return (c.Options ?? []).Any(o => o.Value == v!.ToString()) ? null : "選項不存在";
            case "multiselect" or "checkboxgroup":
                var picked = v!.AsArray();
                if (picked.Any(p => (c.Options ?? []).All(o => o.Value != p!.ToString()))) return "選項不存在";
                return CheckCount(r, picked.Count, "項");
            case "file":
                var files = v!.AsArray();
                if (files.Count > (c.Props?.MaxFiles ?? 5)) return $"最多 {c.Props?.MaxFiles ?? 5} 個檔案";
                foreach (var f in files)
                {
                    var name = f!["name"]!.ToString();
                    if (c.Props?.Accept is { Count: > 0 } accept && !accept.Contains(Path.GetExtension(name).TrimStart('.').ToLowerInvariant())) return $"「{name}」的檔案類型不接受";
                    if (c.Props?.MaxSizeMb is { } mb && f["size"]!.GetValue<long>() > mb * 1024L * 1024) return $"「{name}」超過 {mb} MB";
                }
                return null;
            case "table":
                var rows = v!.AsArray();
                for (var i = 0; i < rows.Count; i++)
                    foreach (var col in c.Columns ?? [])
                    {
                        var cell = rows[i]![col.Key];
                        if (col.Required && (cell is null || (col.Type == "checkbox" && cell.GetValueKind() == JsonValueKind.False))) return $"第 {i + 1} 列「{col.Label}」必填";
                        if (col.Type == "select" && cell is not null && (col.Options ?? []).All(o => o.Value != cell.ToString())) return $"第 {i + 1} 列「{col.Label}」的選項不存在";
                    }
                return CheckCount(r, rows.Count, "列");
            default:
                return null;
        }
    }

    private static string? CheckCount(FormRules r, int count, string unit) =>
        r.MinItems is { } min && count < min ? $"至少 {min} {unit}" : r.MaxItems is { } max && count > max ? $"最多 {max} {unit}" : null;

    private static string? CheckDate(FormRules r, string s) =>
        r.MinDate is { Length: > 0 } min && string.CompareOrdinal(s, min) < 0 ? $"不能早於 {min}"
        : r.MaxDate is { Length: > 0 } max && string.CompareOrdinal(s, max) > 0 ? $"不能晚於 {max}" : null;

    private static string? CheckFormat(FormRules r, string s) => r.Format switch
    {
        "email" => EmailRegex().IsMatch(s) ? null : "Email 格式不對",
        "phone" => PhoneRegex().IsMatch(s) ? null : "電話格式不對",
        "url" => Uri.TryCreate(s, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" ? null : "網址格式不對",
        "taxId" => TaxIdRegex().IsMatch(s) ? null : "統一編號是 8 位數字",
        "custom" when r.Pattern is { Length: > 0 } p => MatchesPattern(p, s) ? null : r.PatternMessage is { Length: > 0 } m ? m : "格式不對",
        _ => null,
    };

    private static bool MatchesPattern(string pattern, string s)
    {
        try { return Regex.IsMatch(s, $"^(?:{pattern})$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)); }
        catch (Exception e) when (e is RegexMatchTimeoutException or ArgumentException) { return false; }
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")] private static partial Regex EmailRegex();
    [GeneratedRegex(@"^[+0-9][0-9\-() #]{5,19}$")] private static partial Regex PhoneRegex();
    [GeneratedRegex(@"^[0-9]{8}$")] private static partial Regex TaxIdRegex();
}
