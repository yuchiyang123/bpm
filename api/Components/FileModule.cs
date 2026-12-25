using System.Text.Json.Nodes;
using Bpm.Api.Forms;

namespace Bpm.Api.Components;

public sealed class FileModule : ComponentModule
{
    public override string Type => "file";
    public override string EmptyMessage => L.T("請上傳檔案");

    public override JsonNode? Normalize(FormComponent c, JsonNode? v, ValueSource source)
    {
        if (v is null) return null;
        if (v is not JsonArray files) throw new FormatException(L.T("格式不對"));
        var refs = new JsonArray();
        foreach (var f in files.OfType<JsonObject>())
        {
            // 檔名和大小以伺服器的紀錄為準
            var found = Guid.TryParse(f["id"]?.ToString(), out var id) ? source.File(id) : null;
            if (found is null) throw new FormatException(L.T("找不到上傳的檔案，請重新上傳"));
            refs.Add(new JsonObject { ["id"] = found.Id.ToString(), ["name"] = found.Name, ["size"] = found.Size });
        }
        return refs.Count == 0 ? null : refs;
    }

    public override string? Check(FormComponent c, JsonNode v)
    {
        var files = v.AsArray();
        if (files.Count > (c.Props?.MaxFiles ?? 5)) return L.T($"最多 {c.Props?.MaxFiles ?? 5} 個檔案");
        foreach (var f in files)
        {
            var name = f!["name"]!.ToString();
            if (c.Props?.Accept is { Count: > 0 } accept && !accept.Contains(Path.GetExtension(name).TrimStart('.').ToLowerInvariant())) return L.T($"「{name}」的檔案類型不接受");
            if (c.Props?.MaxSizeMb is { } mb && f["size"]!.GetValue<long>() > mb * 1024L * 1024) return L.T($"「{name}」超過 {mb} MB");
        }
        return null;
    }
}
