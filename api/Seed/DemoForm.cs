using System.Text.Json;
using Bpm.Api.Company;
using Bpm.Api.Data;
using Bpm.Api.Flow;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Seed;

/// <summary>啟動時放做好並發布的示範表單：採購（資料庫是空的時候）、請假與銷假（還沒有的時候）。流程圖內建，不用連主站。</summary>
public static class DemoForm
{
    /// <param name="Approvers">關卡名稱 → 負責角色；沒寫的照關卡名稱猜。</param>
    /// <param name="Leave">請假設定，ApprovedNodeId 寫關卡名稱。</param>
    private sealed record DemoFile(string Name, string Description, FormSchema Schema, Dictionary<string, string>? Approvers = null, LeaveSetting? Leave = null, string Category = "");

    public static async Task EnsureAsync(BpmDb db, RoleDirectory roles, Features features)
    {
        async Task Publish(Form form)
        {
            await db.SaveChangesAsync();
            // 沒開通請假時，表單留在設計器裡，不發布
            if ((await FormEndpoints.IssuesAsync(db, form, roles, features, default)).All(i => i.Level != IssueLevel.Error)) await FormEndpoints.Publish(db, form, roles, features, "系統", DateTime.UtcNow, default);
        }

        if (!await db.Forms.AnyAsync()) { var f = Build(roles).Form; db.Forms.Add(f); await Publish(f); }
        foreach (var (flow, build) in new[] { (BuiltInFlows.Leave, (Func<RoleDirectory, (Form Form, FlowSnapshot)>)BuildLeave), (BuiltInFlows.Cancel, BuildCancel) })
        {
            var old = await db.Forms.Where(f => f.FlowVersionId == flow.VersionId).OrderBy(f => f.Id).ToListAsync();
            if (old.Count == 0) { var f = build(roles).Form; db.Forms.Add(f); await Publish(f); continue; }
            // 舊版自己填天數的示範表單，沒被改過就換成新版；進行中的案件仍照舊版走完
            if (old.FirstOrDefault(f => f is { UpdatedBy: "系統", Revision: 1 } && Json.Read<FlowBinding>(f.BindingJson).Leave is null) is not { } outdated) continue;
            var next = build(roles).Form;
            (outdated.SchemaJson, outdated.BindingJson, outdated.Description, outdated.FlowJson) = (next.SchemaJson, next.BindingJson, next.Description, next.FlowJson);
            outdated.Revision++;
            await Publish(outdated);
        }
    }

    public static (Form Form, FlowSnapshot Flow) Build(RoleDirectory roles) =>
        Build(Load<FlowSnapshot>("flow-v15.json") with { FlowName = "跨國採購與付款簽核" }, Load<DemoFile>("demo-form.json"), roles);

    public static (Form Form, FlowSnapshot Flow) BuildLeave(RoleDirectory roles) => Build(BuiltInFlows.Leave, Load<DemoFile>("leave-form.json"), roles);
    public static (Form Form, FlowSnapshot Flow) BuildCancel(RoleDirectory roles) => Build(BuiltInFlows.Cancel, Load<DemoFile>("cancel-form.json"), roles);

    private static (Form Form, FlowSnapshot Flow) Build(FlowSnapshot flow, DemoFile demo, RoleDirectory roles)
    {
        // 檔案裡用關卡名稱寫，比較好讀；這裡換成流程圖的節點 id
        var ids = flow.Nodes.ToDictionary(n => n.StageName, n => n.Id);
        foreach (var c in demo.Schema.All()) c.Stages = c.Stages?.Select(s => ids[s]).ToList();

        var binding = FormEndpoints.Suggest(flow, new(), demo.Schema, roles);
        foreach (var id in demo.Schema.All().SelectMany(c => c.Stages ?? [])) binding.Stages[id].Mode = StageMode.Manual;
        foreach (var (stage, role) in demo.Approvers ?? []) binding.Stages[ids[stage]].RoleId = role;
        if (demo.Leave is { } leave) { leave.ApprovedNodeId = ids[leave.ApprovedNodeId!]; binding.Leave = leave; }
        var now = DateTime.UtcNow;
        return (new Form
        {
            Name = demo.Name, Description = demo.Description, Category = demo.Category, SchemaJson = Json.Write(demo.Schema), BindingJson = Json.Write(binding),
            FlowJson = Json.Write(flow), FlowVersionId = flow.VersionId, Revision = 1, CreatedAt = now, UpdatedAt = now, UpdatedBy = "系統",
        }, flow);
    }

    internal static T Load<T>(string name)
    {
        using var s = typeof(DemoForm).Assembly.GetManifestResourceStream($"Bpm.Api.Seed.{name}")!;
        return JsonSerializer.Deserialize<T>(s, Json.Options)!;
    }
}
