using System.Text.Json.Nodes;
using Bpm.Api.Flow;

namespace Bpm.Api.Forms;

public sealed class FormSchema
{
    /// <summary>拿哪個欄位的值當案件標題；沒設就用表單名稱。</summary>
    public string? TitleKey { get; set; }
    public List<FormComponent> Components { get; set; } = [];

    public IEnumerable<FormComponent> All() => Walk(Components);

    private static IEnumerable<FormComponent> Walk(IEnumerable<FormComponent> list) =>
        list.SelectMany(c => (c.Slots ?? []).SelectMany(Walk).Prepend(c));
}

public sealed class FormComponent
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "";
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string? Help { get; set; }
    public string? Placeholder { get; set; }
    public JsonNode? Default { get; set; }
    public bool Required { get; set; }
    /// <summary>12 欄格線裡佔幾欄。</summary>
    public int Width { get; set; } = 12;
    public FormRules? Rules { get; set; }
    public List<FormOption>? Options { get; set; }
    public ConditionGroup? VisibleWhen { get; set; }
    /// <summary>由哪幾關填；空的代表申請人填。</summary>
    public List<string>? Stages { get; set; }
    public FormProps? Props { get; set; }
    /// <summary>容器的內容。區塊有一格，分欄有 2–4 格。</summary>
    public List<List<FormComponent>>? Slots { get; set; }
    public List<TableColumn>? Columns { get; set; }

    public bool FilledByStage(string? nodeId) => nodeId is null ? Stages is not { Count: > 0 } : Stages?.Contains(nodeId) == true;
}

public sealed record FormOption(string Value, string Label);

public sealed class FormRules
{
    public int? MinLength { get; set; }
    public int? MaxLength { get; set; }
    public decimal? Min { get; set; }
    public decimal? Max { get; set; }
    public string? MinDate { get; set; }
    public string? MaxDate { get; set; }
    public int? MinItems { get; set; }
    public int? MaxItems { get; set; }
    /// <summary>email、phone、url、taxId 或 custom。</summary>
    public string? Format { get; set; }
    public string? Pattern { get; set; }
    public string? PatternMessage { get; set; }
}

public sealed class FormProps
{
    public int? Rows { get; set; }
    public int? Decimals { get; set; }
    public string? Unit { get; set; }
    /// <summary>單一 checkbox 和開關交給流程判斷時代表的文字。</summary>
    public string? TrueValue { get; set; }
    public string? FalseValue { get; set; }
    /// <summary>「表格代號.欄位代號」：這個數字等於表格某一欄的合計。</summary>
    public string? SumFrom { get; set; }
    public List<string>? Accept { get; set; }
    public int? MaxFiles { get; set; }
    public int? MaxSizeMb { get; set; }
    /// <summary>按鈕動作：submit、draft、reset、custom。</summary>
    public string? Action { get; set; }
    public string? Variant { get; set; }
    public string? SetField { get; set; }
    public string? SetValue { get; set; }
    public bool? ThenSubmit { get; set; }
    public int? Level { get; set; }
    public string? Text { get; set; }
}

public sealed class TableColumn
{
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>text、number、currency、date、select、checkbox。</summary>
    public string Type { get; set; } = "text";
    public bool Required { get; set; }
    public bool Sum { get; set; }
    public List<FormOption>? Options { get; set; }
}

public sealed class StageSetting
{
    public StageMode Mode { get; set; }
    public string? RoleId { get; set; }
}

public sealed class FlowBinding
{
    /// <summary>流程條件欄位 → 表單元件代號。</summary>
    public Dictionary<string, string> FieldMap { get; set; } = [];
    public Dictionary<string, StageSetting> Stages { get; set; } = [];
}

public static class ComponentTypes
{
    public static readonly HashSet<string> Inputs =
        ["text", "textarea", "number", "currency", "date", "time", "daterange", "select", "multiselect", "radio", "checkbox", "checkboxgroup", "switch", "file", "table"];
    public static readonly HashSet<string> Static = ["heading", "paragraph", "divider", "button"];
    public static readonly HashSet<string> Containers = ["section", "columns"];
    /// <summary>可以拿來對應流程條件的：值能變成單一文字或數字。</summary>
    public static readonly HashSet<string> Mappable =
        ["text", "textarea", "number", "currency", "date", "time", "select", "radio", "checkbox", "switch"];
    public static readonly HashSet<string> Choices = ["select", "multiselect", "radio", "checkboxgroup"];
    public static readonly HashSet<string> Columns = ["text", "number", "currency", "date", "select", "checkbox"];

    public static bool IsInput(string t) => Inputs.Contains(t);
    public static bool IsNumber(string t) => t is "number" or "currency";
    public static bool IsKnown(string t) => Inputs.Contains(t) || Static.Contains(t) || Containers.Contains(t);
}
