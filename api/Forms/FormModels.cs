using System.Text.Json.Nodes;
using Bpm.Api.Company;
using Bpm.Api.Components;
using Bpm.Api.Flow;
using Bpm.Api.Identity;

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
    /// <summary>誰看得到內容；空的代表看得到案件的人都看得到。放在區塊上就管整個區塊。</summary>
    public FieldReaders? Readers { get; set; }
    public FormProps? Props { get; set; }
    /// <summary>容器的內容。區塊有一格，分欄有 2–4 格。</summary>
    public List<List<FormComponent>>? Slots { get; set; }
    public List<TableColumn>? Columns { get; set; }

    public bool FilledByStage(string? nodeId) => nodeId is null ? Stages is not { Count: > 0 } : Stages?.Contains(nodeId) == true;
}

/// <summary>除了填的人以外，還有誰看得到。</summary>
public sealed class FieldReaders
{
    public bool Applicant { get; set; }
    /// <summary>處理這幾關的人。</summary>
    public List<string> Stages { get; set; } = [];
    public List<string> Roles { get; set; } = [];
}

/// <summary>一群人：符合任何一項就算。全部空的就是沒有人。</summary>
public sealed class Audience
{
    public List<string> Roles { get; set; } = [];
    public List<string> Departments { get; set; } = [];
    public List<RefItem> People { get; set; } = [];

    public bool Includes(ICurrentUser me, Employee? self) => Roles.Any(me.Roles.Contains)
        || (self is not null && (Departments.Contains(self.Department) || People.Any(p => p.Id == self.Id)));
}

/// <summary>表單的權限。和分類一樣改了馬上生效，不跟著版本走。</summary>
public sealed class FormAccess
{
    /// <summary>誰看得到這張表單、可以申請；null 是所有人。</summary>
    public Audience? Apply { get; set; }
    /// <summary>除了申請人和經手的人，還有誰可以看這張表單的所有案件；null 是沒有。</summary>
    public Audience? Watch { get; set; }
    /// <summary>誰可以查自己部門的人申請的案件；null 是沒有。</summary>
    public Audience? WatchDepartment { get; set; }
    /// <summary>主管可以查部屬申請的案件，包含部屬的部屬。</summary>
    public bool WatchTeam { get; set; }
    /// <summary>經手的人只有在輪到他的時候看得到，處理完就查不到了。</summary>
    public bool HandlersOnlyWhileWaiting { get; set; }

    public bool CanApply(ICurrentUser me, Employee? self) => Apply?.Includes(me, self) ?? true;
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
    /// <summary>這個值由系統算，不給人填。</summary>
    public FormCalc? Calc { get; set; }
    /// <summary>員工欄位：這段期間他也請假時提醒。填期間欄位的代號。</summary>
    public string? BusyDuring { get; set; }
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

public enum CalcKind { Duration, Formula, Lookup, Balance, When }
public enum CalcMeasure { Workdays, Workhours, Days }

public sealed record CalcCase(ConditionGroup? When, string Value);

/// <summary>值怎麼算。依 Kind 使用不同的設定。</summary>
public sealed class FormCalc
{
    public CalcKind Kind { get; set; }
    /// <summary>Duration：期間欄位的代號。</summary>
    public string? From { get; set; }
    public CalcMeasure Measure { get; set; }
    /// <summary>Duration、Balance：假別欄位的代號，用它的最小單位和假日規則。</summary>
    public string? TypeKey { get; set; }
    /// <summary>Formula：算式。</summary>
    public string? Expr { get; set; }
    /// <summary>Lookup：員工欄位的代號；空的是申請人。</summary>
    public string? Of { get; set; }
    /// <summary>Lookup：id、name、department、title、manager、email、hireDate，或「custom:欄位名稱」。</summary>
    public string? Field { get; set; }
    /// <summary>When：由上往下，第一個成立的就用它的值。</summary>
    public List<CalcCase>? Cases { get; set; }
    public string? Else { get; set; }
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
    /// <summary>角色代號，或 Approvers 裡的「申請人的主管」「指定的人」等。</summary>
    public string? RoleId { get; set; }
    /// <summary>RoleId 是「指定的人」時：哪一位員工。</summary>
    public string? PersonId { get; set; }
    public string? PersonName { get; set; }
    /// <summary>RoleId 是「表單裡選的人」時：哪一個員工欄位。</summary>
    public string? FieldKey { get; set; }
}

public sealed class FlowBinding
{
    /// <summary>流程條件欄位 → 表單元件代號。</summary>
    public Dictionary<string, string> FieldMap { get; set; } = [];
    public Dictionary<string, StageSetting> Stages { get; set; } = [];
    public LeaveSetting? Leave { get; set; }
}

public enum LeaveAction { Request, Cancel }

/// <summary>這張表單是請假單或銷假單：送出時檢查並保留額度，走到指定的關卡才算數。</summary>
public sealed class LeaveSetting
{
    public LeaveAction Action { get; set; }
    public string? TypeKey { get; set; }
    public string? PeriodKey { get; set; }
    /// <summary>證明文件的欄位；假別需要證明時必填。</summary>
    public string? ProofKey { get; set; }
    /// <summary>銷假單：要取消哪一筆假的欄位。</summary>
    public string? RecordKey { get; set; }
    /// <summary>走到這一關就是核准。</summary>
    public string? ApprovedNodeId { get; set; }
}
