using Bpm.Api.Components;
using Bpm.Api.Forms;

namespace Bpm.Api.Company;

public sealed record Feature(string Id, string Name, string[] Needs);

/// <summary>
/// 這家公司開通了哪些加購功能，來自設定檔的 Features。關掉之後：設計器選不到、不能再送新的申請；
/// 已經送出的案件照樣能看、能簽完。
/// </summary>
public sealed class Features(IConfiguration config)
{
    public const string Calc = "calc", Calendar = "calendar", Leave = "leave", Import = "import";

    public static readonly Feature[] All =
    [
        new(Calc, "自動計算", []),
        new(Calendar, "工作日曆與班表", [Calc]),
        new(Leave, "請假額度", [Calc, Calendar]),
        new(Import, "資料匯入", []),
    ];

    private readonly HashSet<string> _on = [.. All.Where(f => f.Needs.Append(f.Id).All(id => config.GetValue($"Features:{id}", false))).Select(f => f.Id)];

    public IReadOnlySet<string> On => _on;
    public bool Has(string id) => _on.Contains(id);
    public static string NameOf(string id) => All.FirstOrDefault(f => f.Id == id)is { } f ? L.T(f.Name) : id;

    public void Require(string id)
    {
        if (!Has(id)) throw AppException.Forbidden(L.T($"還沒有開通「{NameOf(id)}」。"));
    }

    /// <summary>這張表單用到、但沒有開通的功能，和用到它的元件（表單層級的設定是 null）。</summary>
    public IEnumerable<(string Feature, FormComponent? Component)> Missing(FormSchema schema, FlowBinding binding) =>
        schema.All().SelectMany(c => Used(c).Select(f => (Feature: f, Component: (FormComponent?)c)))
            .Concat(binding.Leave is null ? [] : [(Leave, null)]).Where(x => !Has(x.Feature));

    private static IEnumerable<string> Used(FormComponent c)
    {
        if (ComponentTypes.Find(c.Type)?.Feature is { } f) yield return f;
        if (c.Props?.Calc is not { } calc) yield break;
        yield return calc.Kind switch { CalcKind.Balance => Leave, CalcKind.Duration when calc.Measure is not CalcMeasure.Days => Calendar, _ => Calc };
    }
}
