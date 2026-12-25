using System.Text.Json.Nodes;
using Bpm.Api.Forms;

namespace Bpm.Api.Components;

public class NumberModule : ComponentModule
{
    public override string Type => "number";
    public override bool Mappable => true;
    public override bool IsNumber => true;
    protected virtual int DefaultDecimals => 6;

    public override JsonNode? Normalize(FormComponent c, JsonNode? v, ValueSource source) => v is null ? null : Values.Number(v);

    public override string? Check(FormComponent c, JsonNode v)
    {
        var n = Values.Decimal(v)!.Value;
        if (c.Rules?.Min is { } lo && n < lo) return L.T($"不能小於 {lo:0.####}");
        if (c.Rules?.Max is { } hi && n > hi) return L.T($"不能大於 {hi:0.####}");
        var decimals = Math.Clamp(c.Props?.Decimals ?? DefaultDecimals, 0, 12);
        return decimal.Round(n, decimals) == n ? null : decimals == 0 ? L.T("請填整數") : L.T($"最多 {decimals} 位小數");
    }
}

public sealed class CurrencyModule : NumberModule
{
    public override string Type => "currency";
    protected override int DefaultDecimals => 2;
}
