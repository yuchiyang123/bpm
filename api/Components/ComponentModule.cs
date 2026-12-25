using System.Text.Json;
using System.Text.Json.Nodes;
using Bpm.Api.Forms;

namespace Bpm.Api.Components;

public enum ComponentKind { Input, Static, Container }

public sealed record FileRef(Guid Id, string Name, long Size);

/// <summary>指到公司資料裡某一筆的值：員工、假別、請假紀錄。名稱在送出時一起存，之後改名不影響舊案件。</summary>
public sealed record RefItem(string Id, string Name);

/// <summary>整理值的時候可以查的東西。檔案與公司資料一律以伺服器查到的為準。</summary>
/// <param name="Ref">（種類, id）→ 那一筆；查不到是 null。</param>
public sealed record ValueSource(Func<Guid, FileRef?> File, Func<string, string, RefItem?> Ref);

/// <summary>
/// 一種表單元件的全部後端行為。新增或客製一種元件：在這個資料夾加一個繼承它的類別，啟動時會自動找到；
/// 畫面在 web/app/kit/{type}。Feature 有值的元件要開通那項功能才能使用。
/// </summary>
public abstract class ComponentModule
{
    public abstract string Type { get; }
    public virtual ComponentKind Kind => ComponentKind.Input;
    public virtual string? Feature => null;
    /// <summary>值能變成單一文字或數字，可以拿來對應流程條件。</summary>
    public virtual bool Mappable => false;
    public virtual bool IsNumber => false;
    public virtual bool IsChoice => false;

    /// <summary>整理送來的值。格式不對丟 FormatException，訊息會直接顯示給使用者。</summary>
    public virtual JsonNode? Normalize(FormComponent c, JsonNode? v, ValueSource source) =>
        v is null || Values.Text(v) is not { Length: > 0 } s ? null : JsonValue.Create(s);
    public virtual bool IsEmpty(JsonNode? v) => v is null || v is JsonArray { Count: 0 };
    public virtual string EmptyMessage => L.T("必填");
    /// <summary>檢查有填的值；沒問題回 null。</summary>
    public virtual string? Check(FormComponent c, JsonNode v) => null;
    /// <summary>有固定選項時，流程可能看到的所有值。</summary>
    public virtual List<string>? Possible(FormComponent c) => null;
    /// <summary>流程條件比對用的文字。</summary>
    public virtual string FlowText(FormComponent c, JsonNode? v) => v switch
    {
        null => "",
        JsonValue x when x.GetValueKind() == JsonValueKind.Number => Values.Show(Values.Decimal(x)),
        JsonValue x => x.ToString(),
        JsonArray a => string.Join(",", a.OfType<JsonValue>()),
        _ => "",
    };
    /// <summary>發布前檢查這個元件自己的設定。</summary>
    public virtual IEnumerable<(string Code, string Message)> CheckSetup(FormComponent c, string name) => [];
}

/// <summary>值是 { id, name } 的元件。</summary>
public abstract class RefModule(string kind, string missing) : ComponentModule
{
    public string RefKind { get; } = kind;
    public override bool Mappable => true;
    public override string EmptyMessage => L.T("請選擇");
    public override JsonNode? Normalize(FormComponent c, JsonNode? v, ValueSource source)
    {
        var id = v is JsonObject o ? o["id"]?.ToString() : v is JsonValue ? v.ToString() : null;
        if (string.IsNullOrEmpty(id)) return null;
        var found = source.Ref(RefKind, id) ?? throw new FormatException(L.T(missing));
        return new JsonObject { ["id"] = found.Id, ["name"] = found.Name };
    }
    public override string FlowText(FormComponent c, JsonNode? v) => v?["name"]?.ToString() ?? "";
}

public static class ComponentTypes
{
    private static readonly Dictionary<string, ComponentModule> All = typeof(ComponentModule).Assembly.GetTypes()
        .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(ComponentModule))).Select(t => (ComponentModule)Activator.CreateInstance(t)!)
        .ToDictionary(m => m.Type);

    public static readonly HashSet<string> Columns = ["text", "number", "currency", "date", "select", "checkbox"];

    public static ComponentModule? Find(string type) => All.GetValueOrDefault(type);
    public static ComponentModule Of(FormComponent c) => All[c.Type];
    public static bool IsKnown(string t) => All.ContainsKey(t);
    public static bool IsInput(string t) => Find(t)?.Kind == ComponentKind.Input;
    public static bool IsContainer(string t) => Find(t)?.Kind == ComponentKind.Container;
    public static bool IsMappable(string t) => Find(t)?.Mappable == true;
    public static bool IsNumber(string t) => Find(t)?.IsNumber == true;
}
