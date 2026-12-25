using System.Text.Json.Nodes;
using Bpm.Api.Company;
using Bpm.Api.Components;
using Bpm.Api.Flow;

namespace Bpm.Api.Forms;

/// <param name="Notes">計算欄位的說明，欄位代號 → 文字。</param>
/// <param name="Parts">期間計算的每日明細。</param>
public sealed record FormResult(JsonObject Data, JsonObject Submitted, Dictionary<string, string> Errors, Dictionary<string, string> Notes, Dictionary<string, List<DayPart>> Parts);

/// <summary>整理、計算、驗證填表的值。每種元件的規則在 Components/，這裡只管整張表單。</summary>
public static class FormValues
{
    /// <summary>
    /// 把某個角色送來的值併進案件資料。只收「這一關（或申請人）負責的欄位」，其他欄位和計算欄位送來也不理。
    /// </summary>
    /// <param name="nodeId">關卡 id；null 代表申請人。</param>
    /// <param name="validate">存草稿時為 false：只整理格式，不檢查必填與範圍。</param>
    /// <param name="company">申請人的公司資料；沒有的話，要查公司資料的計算會是空白。</param>
    public static FormResult Apply(FormSchema schema, JsonObject current, JsonObject? submitted, string? nodeId,
        Func<Guid, FileRef?> findFile, bool validate = true, CompanyData? company = null)
    {
        var data = (JsonObject)current.DeepClone();
        var errors = new Dictionary<string, string>();
        var source = new ValueSource(findFile, (kind, id) => company?.Ref(kind, id));
        var mine = schema.All().Where(c => ComponentTypes.IsInput(c.Type) && c.FilledByStage(nodeId)).ToList();

        foreach (var c in mine)
        {
            if (Calculator.IsCalculated(c)) { data[c.Key] = null; continue; }
            try { data[c.Key] = ComponentTypes.Of(c).Normalize(c, submitted?[c.Key], source); }
            catch (FormatException e) { data[c.Key] = null; errors[c.Key] = e.Message; }
        }

        var results = new Dictionary<string, CalcResult>();
        var hidden = Settle(schema, data, mine, company, results);
        foreach (var k in hidden) errors.Remove(k);
        if (validate)
            foreach (var c in mine.Where(c => !hidden.Contains(c.Key) && !errors.ContainsKey(c.Key)))
                if (Check(c, data[c.Key]) is { } message) errors[c.Key] = results.GetValueOrDefault(c.Key)?.Note ?? message;

        var part = new JsonObject();
        foreach (var c in mine.Where(c => !hidden.Contains(c.Key))) part[c.Key] = data[c.Key]?.DeepClone();
        var shown = results.Where(r => !hidden.Contains(r.Key)).ToList();
        return new(data, part, errors, shown.Where(r => r.Value.Note is not null).ToDictionary(r => r.Key, r => r.Value.Note!),
            shown.Where(r => r.Value.Parts is not null).ToDictionary(r => r.Key, r => r.Value.Parts!));
    }

    /// <summary>算計算欄位、清掉被隱藏的欄位。兩者會互相影響，所以重複到穩定為止。</summary>
    private static HashSet<string> Settle(FormSchema schema, JsonObject data, List<FormComponent> mine, CompanyData? company, Dictionary<string, CalcResult> results)
    {
        var editable = mine.Select(c => c.Key).ToHashSet();
        var fields = Fields(schema);
        var calculated = mine.Where(Calculator.IsCalculated).ToList();
        var hidden = new HashSet<string>();
        for (var round = 0; round < 8 + calculated.Count; round++)
        {
            var changed = false;
            foreach (var c in calculated)
            {
                var r = hidden.Contains(c.Key) ? new(null) : Calculator.Evaluate(c, fields, data, company);
                changed |= !JsonNode.DeepEquals(data[c.Key], r.Value);
                data[c.Key] = r.Value;
                results[c.Key] = r;
            }
            var next = HiddenKeys(schema, data);
            foreach (var k in next.Where(editable.Contains)) data[k] = null;
            if (!changed && next.SetEquals(hidden)) break;
            hidden = next;
        }
        return hidden;
    }

    public static Dictionary<string, FormComponent> Fields(FormSchema schema) =>
        schema.All().Where(c => ComponentTypes.IsInput(c.Type)).GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.First());

    public static HashSet<string> HiddenKeys(FormSchema schema, JsonObject data)
    {
        var fields = Fields(schema);
        string Get(string key) => fields.TryGetValue(key, out var c) ? ToFlowText(c, data[key]) : "";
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

    /// <summary>元件的值 → 流程條件比對用的文字。</summary>
    public static string ToFlowText(FormComponent c, JsonNode? value) => ComponentTypes.Of(c).FlowText(c, value);

    public static Dictionary<string, string> ToFlowData(FormSchema schema, FlowBinding binding, JsonObject data)
    {
        var fields = Fields(schema);
        // 隱藏而沒有填的開關不該被當成「否」
        return binding.FieldMap.Where(m => fields.ContainsKey(m.Value)).ToDictionary(m => m.Key, m => data[m.Value] is { } v ? ToFlowText(fields[m.Value], v) : "");
    }

    private static string? Check(FormComponent c, JsonNode? v)
    {
        var module = ComponentTypes.Of(c);
        return module.IsEmpty(v) ? c.Required ? module.EmptyMessage : null : module.Check(c, v!);
    }
}
