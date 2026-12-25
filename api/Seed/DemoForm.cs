using System.Text.Json;
using Bpm.Api.Data;
using Bpm.Api.Flow;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Seed;

/// <summary>資料庫是空的時候，放一份用「跨國採購與付款簽核」做好的示範表單並發布。流程圖內建，不用連主站。</summary>
public static class DemoForm
{
    private sealed record DemoFile(string Name, string Description, FormSchema Schema);

    public static async Task EnsureAsync(BpmDb db, RoleDirectory roles)
    {
        if (await db.Forms.AnyAsync()) return;
        var (form, _) = Build(roles);
        db.Forms.Add(form);
        await db.SaveChangesAsync();
        await FormEndpoints.Publish(db, form, roles, "系統", DateTime.UtcNow, default);
    }

    public static (Form Form, FlowSnapshot Flow) Build(RoleDirectory roles)
    {
        var flow = Load<FlowSnapshot>("flow-v15.json") with { FlowName = "跨國採購與付款簽核" };
        var demo = Load<DemoFile>("demo-form.json");
        // 檔案裡用關卡名稱寫，比較好讀；這裡換成流程圖的節點 id
        var ids = flow.Nodes.ToDictionary(n => n.StageName, n => n.Id);
        foreach (var c in demo.Schema.All()) c.Stages = c.Stages?.Select(s => ids[s]).ToList();

        var binding = FormEndpoints.Suggest(flow, new(), demo.Schema, roles);
        foreach (var id in demo.Schema.All().SelectMany(c => c.Stages ?? [])) binding.Stages[id].Mode = StageMode.Manual;
        var now = DateTime.UtcNow;
        return (new Form
        {
            Name = demo.Name, Description = demo.Description, SchemaJson = Json.Write(demo.Schema), BindingJson = Json.Write(binding),
            FlowJson = Json.Write(flow), FlowVersionId = flow.VersionId, Revision = 1, CreatedAt = now, UpdatedAt = now, UpdatedBy = "系統",
        }, flow);
    }

    private static T Load<T>(string name)
    {
        using var s = typeof(DemoForm).Assembly.GetManifestResourceStream($"Bpm.Api.Seed.{name}")!;
        return JsonSerializer.Deserialize<T>(s, Json.Options)!;
    }
}
