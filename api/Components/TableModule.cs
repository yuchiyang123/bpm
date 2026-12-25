using System.Text.Json.Nodes;
using Bpm.Api.Forms;

namespace Bpm.Api.Components;

public sealed class TableModule : ComponentModule
{
    public override string Type => "table";
    public override string EmptyMessage => L.T("請至少填一列");

    public override JsonNode? Normalize(FormComponent c, JsonNode? v, ValueSource source)
    {
        if (v is null) return null;
        if (v is not JsonArray rows) throw new FormatException(L.T("格式不對"));
        if (rows.Count > 500) throw new FormatException(L.T("表格最多 500 列"));
        var result = new JsonArray();
        foreach (var row in rows.OfType<JsonObject>())
        {
            var clean = new JsonObject();
            foreach (var col in c.Columns ?? [])
                clean[col.Key] = col.Type switch
                {
                    "checkbox" => JsonValue.Create(Values.IsTrue(row[col.Key])),
                    "number" or "currency" => row[col.Key] is { } n ? Values.Number(n) : null,
                    "date" => Values.Date(row[col.Key]) is { } d ? JsonValue.Create(d) : null,
                    _ => row[col.Key] is { } s ? JsonValue.Create(Values.Text(s)) : null,
                };
            result.Add(clean);
        }
        return result;
    }

    public override string? Check(FormComponent c, JsonNode v)
    {
        var rows = v.AsArray();
        for (var i = 0; i < rows.Count; i++)
            foreach (var col in c.Columns ?? [])
            {
                var cell = rows[i]![col.Key];
                if (col.Required && (cell is null || (col.Type == "checkbox" && !Values.IsTrue(cell)))) return L.T($"第 {i + 1} 列「{col.Label}」必填");
                if (col.Type == "select" && cell is not null && (col.Options ?? []).All(o => o.Value != cell.ToString())) return L.T($"第 {i + 1} 列「{col.Label}」的選項不存在");
            }
        return Values.CheckCount(c.Rules, rows.Count, L.T("列"));
    }

    public override IEnumerable<(string, string)> CheckSetup(FormComponent c, string name)
    {
        if (c.Columns is not { Count: > 0 }) yield return ("no-columns", L.T($"表格「{name}」沒有欄位。"));
        foreach (var g in (c.Columns ?? []).GroupBy(x => x.Key))
        {
            var col = g.First();
            if (g.Count() > 1 || !FormChecker.IsKey(g.Key)) yield return ("bad-column", L.T($"表格「{name}」的欄位代號「{g.Key}」重複或格式不對。"));
            if (!ComponentTypes.Columns.Contains(col.Type)) yield return ("bad-column", L.T($"表格「{name}」的欄位型別「{col.Type}」不支援。"));
            if (col.Type == "select") foreach (var x in Values.CheckOptions(col.Options, $"{name}／{col.Label}")) yield return x;
        }
    }

    public static decimal Sum(JsonObject data, string from)
    {
        var dot = from.IndexOf('.');
        if (dot < 1 || data[from[..dot]] is not JsonArray rows) return 0;
        return rows.OfType<JsonObject>().Sum(r => Values.Decimal(r[from[(dot + 1)..]]) ?? 0);
    }
}
