using System.Text.Json;
using System.Text.Json.Nodes;
using Bpm.Api.Forms;

namespace Bpm.Api.Components;

public class RadioModule : ComponentModule
{
    public override string Type => "radio";
    public override bool Mappable => true;
    public override bool IsChoice => true;
    public override string EmptyMessage => L.T("請選擇");
    public override string? Check(FormComponent c, JsonNode v) => (c.Options ?? []).Any(o => o.Value == v.ToString()) ? null : L.T("選項不存在");
    public override List<string> Possible(FormComponent c) => [.. (c.Options ?? []).Select(o => o.Value)];
    public override IEnumerable<(string, string)> CheckSetup(FormComponent c, string name) => Values.CheckOptions(c.Options, name);
}

public sealed class SelectModule : RadioModule
{
    public override string Type => "select";
}

public class CheckboxGroupModule : ComponentModule
{
    public override string Type => "checkboxgroup";
    public override bool IsChoice => true;
    public override string EmptyMessage => L.T("請選擇");

    public override JsonNode? Normalize(FormComponent c, JsonNode? v, ValueSource source)
    {
        if (v is null) return null;
        if (v is not JsonArray list) throw new FormatException(L.T("格式不對"));
        return new JsonArray([.. list.OfType<JsonValue>().Select(x => x.ToString()).Distinct().Select(x => (JsonNode)JsonValue.Create(x)!)]);
    }

    public override string? Check(FormComponent c, JsonNode v)
    {
        var picked = v.AsArray();
        return picked.Any(p => (c.Options ?? []).All(o => o.Value != p!.ToString())) ? L.T("選項不存在") : Values.CheckCount(c.Rules, picked.Count, L.T("項"));
    }

    public override IEnumerable<(string, string)> CheckSetup(FormComponent c, string name) => Values.CheckOptions(c.Options, name);
}

public sealed class MultiselectModule : CheckboxGroupModule
{
    public override string Type => "multiselect";
}

public class SwitchModule : ComponentModule
{
    public override string Type => "switch";
    public override bool Mappable => true;
    public override JsonNode? Normalize(FormComponent c, JsonNode? v, ValueSource source) => JsonValue.Create(Values.IsTrue(v));
    public override List<string> Possible(FormComponent c) => [c.Props?.TrueValue ?? "是", c.Props?.FalseValue ?? "否"];
    public override string FlowText(FormComponent c, JsonNode? v) => Values.IsTrue(v) ? c.Props?.TrueValue ?? "是" : c.Props?.FalseValue ?? "否";
}

public sealed class CheckboxModule : SwitchModule
{
    public override string Type => "checkbox";
    public override string EmptyMessage => L.T("請勾選");
    public override bool IsEmpty(JsonNode? v) => !Values.IsTrue(v);
}
