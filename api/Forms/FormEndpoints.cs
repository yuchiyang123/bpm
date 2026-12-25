using System.Text.Json.Nodes;
using Bpm.Api.Company;
using Bpm.Api.Components;
using Bpm.Api.Data;
using Bpm.Api.Flow;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Forms;

public sealed record FormSummary(int Id, string Name, string Description, string Category, string? FlowName, int? PublishedNumber, bool HasUnpublished, bool Archived, DateTime UpdatedAt, string UpdatedBy, int CaseCount);
public sealed record FormDetail(int Id, string Name, string Description, string Category, FormSchema Schema, FlowBinding Binding, FlowSnapshot? Flow, FlowAnalysis? Analysis, int Revision, int? PublishedNumber, bool HasUnpublished, bool Archived);
public sealed record CreateForm(string Name, string? Description, FormSchema? Schema);
public sealed record SaveForm(string Name, string? Description, FormSchema Schema, FlowBinding Binding, int Revision, string? Category = null);
public sealed record LinkFlow(int VersionId, bool Refresh, int Revision);
public sealed record SimulateForm(JsonObject Values);
public sealed record SimulatedNode(string NodeId, string Name, int Order, NodeState State, string? RoleName, string? Reason, List<FlowEvent> Rules);
public sealed record Simulation(List<SimulatedNode> Steps, List<int> Edges, FlowStatus Status, string? StuckReason);
public sealed record ApplyItem(int Id, string Name, string Description, int Number, DateTime PublishedAt, string? FlowName);
public sealed record ApplyForm(int FormId, int VersionId, int Number, string Name, string Description, FormSchema Schema);

public static class FormEndpoints
{
    public static void MapForms(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/forms").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetRequiredService<ICurrentUser>().IsDesigner()
                ? await next(ctx) : throw AppException.Forbidden("只有流程管理員可以設計表單。"));

        g.MapGet("/", async (BpmDb db, CancellationToken ct) =>
        {
            var forms = await db.Forms.AsNoTracking().OrderByDescending(f => f.UpdatedAt)
                .Select(f => new { f, Number = db.FormVersions.Where(v => v.Id == f.CurrentVersionId).Select(v => (int?)v.Number).FirstOrDefault(), Cases = db.Cases.Count(c => c.FormId == f.Id && c.Status != CaseStatus.Draft) })
                .ToListAsync(ct);
            return forms.Select(x => new FormSummary(x.f.Id, x.f.Name, x.f.Description, x.f.Category, Flow(x.f)?.FlowName, x.Number, Dirty(x.f), x.f.Archived, x.f.UpdatedAt, x.f.UpdatedBy, x.Cases));
        });

        g.MapPost("/", async (CreateForm body, BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var form = new Form
            {
                Name = CleanName(body.Name), Description = Clip(body.Description), SchemaJson = Json.Write(Guard(body.Schema ?? new())),
                BindingJson = Json.Write(new FlowBinding()), CreatedAt = now, UpdatedAt = now, UpdatedBy = me.Name, Revision = 1,
            };
            db.Forms.Add(form);
            await db.SaveChangesAsync(ct);
            return Detail(form, null);
        });

        g.MapGet("/{id:int}", async (int id, BpmDb db, CancellationToken ct) =>
        {
            var form = await Find(db, id, ct);
            return Detail(form, await PublishedNumber(db, form, ct));
        });

        g.MapPut("/{id:int}", async (int id, SaveForm body, BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            var form = await Find(db, id, ct);
            Expect(form, body.Revision);
            form.Name = CleanName(body.Name);
            form.Description = Clip(body.Description);
            if (body.Category?.Trim() is { } category) form.Category = category[..Math.Min(category.Length, 30)];
            form.SchemaJson = Json.Write(Guard(body.Schema));
            form.BindingJson = Json.Write(body.Binding);
            await Touch(db, form, me, clock, ct);
            return new { form.Revision };
        });

        // 選流程：存一份流程圖，還適用的對應留著，新出現的關卡帶入建議
        g.MapPost("/{id:int}/flow", async (int id, LinkFlow body, BpmDb db, FlowSource source, RoleDirectory roles, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            var form = await Find(db, id, ct);
            Expect(form, body.Revision);
            var flow = await source.GetAsync(body.VersionId, body.Refresh, ct);
            var binding = Json.Read<FlowBinding>(form.BindingJson);
            form.FlowJson = Json.Write(flow);
            form.FlowVersionId = flow.VersionId;
            form.BindingJson = Json.Write(Suggest(flow, binding, Json.Read<FormSchema>(form.SchemaJson), roles));
            await Touch(db, form, me, clock, ct);
            return Detail(form, await PublishedNumber(db, form, ct));
        });

        g.MapGet("/{id:int}/check", async (int id, BpmDb db, RoleDirectory roles, Features features, CancellationToken ct) => Issues(await Find(db, id, ct), roles, features));

        g.MapPost("/{id:int}/publish", async (int id, BpmDb db, RoleDirectory roles, Features features, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            var form = await Find(db, id, ct);
            var version = await Publish(db, form, roles, features, me.Name, clock.GetUtcNow().UtcDateTime, ct);
            return new { version.Number, version.Id };
        });

        g.MapPost("/{id:int}/archive", async (int id, bool archived, BpmDb db, CancellationToken ct) =>
        {
            var form = await Find(db, id, ct);
            form.Archived = archived;
            await db.SaveChangesAsync(ct);
            return new { form.Archived };
        });

        g.MapPost("/{id:int}/simulate", async (int id, SimulateForm body, BpmDb db, RoleDirectory roles, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            var form = await Find(db, id, ct);
            return Simulate(Json.Read<FormSchema>(form.SchemaJson), Json.Read<FlowBinding>(form.BindingJson),
                Flow(form) ?? throw AppException.Invalid("還沒有選流程。"), body.Values, roles, await CompanyData.LoadAsync(db, me.Id, body.Values, clock, ct));
        });

        app.MapGet("/api/flows", async (bool? refresh, FlowSource source, ICurrentUser me, CancellationToken ct) =>
            me.IsDesigner() ? await source.ListAsync(refresh == true, ct) : throw AppException.Forbidden("只有流程管理員可以選流程。"));

        // 所有人都能看的：已發布、可以申請的表單
        app.MapGet("/api/apply", async (BpmDb db, CancellationToken ct) =>
        {
            var list = await (from f in db.Forms.AsNoTracking()
                              join v in db.FormVersions on f.CurrentVersionId equals v.Id
                              where !f.Archived
                              orderby v.PublishedAt descending
                              select v).ToListAsync(ct);
            return list.Select(v => new ApplyItem(v.FormId, v.Name, v.Description, v.Number, v.PublishedAt, Json.Read<FlowSnapshot>(v.FlowJson).FlowName));
        });

        app.MapGet("/api/apply/{formId:int}", async (int formId, BpmDb db, CancellationToken ct) =>
        {
            var v = await (from f in db.Forms.AsNoTracking()
                           join x in db.FormVersions on f.CurrentVersionId equals x.Id
                           where f.Id == formId && !f.Archived
                           select x).FirstOrDefaultAsync(ct) ?? throw AppException.NotFound("可以申請的表單");
            return new ApplyForm(formId, v.Id, v.Number, v.Name, v.Description, Json.Read<FormSchema>(v.SchemaJson));
        });
    }

    public static List<Issue> Issues(Form form, RoleDirectory roles, Features features) =>
        FormChecker.Check(Json.Read<FormSchema>(form.SchemaJson), Flow(form), Json.Read<FlowBinding>(form.BindingJson), roles.Ids, features);

    public static async Task<FormVersion> Publish(BpmDb db, Form form, RoleDirectory roles, Features features, string by, DateTime now, CancellationToken ct)
    {
        var errors = Issues(form, roles, features).Where(i => i.Level == IssueLevel.Error).ToList();
        if (errors.Count > 0) throw AppException.Invalid($"還有 {errors.Count} 個問題要先修好：{errors[0].Message}");
        var last = await db.FormVersions.Where(v => v.FormId == form.Id).MaxAsync(v => (int?)v.Number, ct) ?? 0;
        var version = new FormVersion
        {
            FormId = form.Id, Number = last + 1, Name = form.Name, Description = form.Description,
            SchemaJson = form.SchemaJson, BindingJson = form.BindingJson, FlowJson = form.FlowJson!, PublishedAt = now, PublishedBy = by,
        };
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        db.FormVersions.Add(version);
        await db.SaveChangesAsync(ct);
        (form.CurrentVersionId, form.PublishedRevision, form.Archived) = (version.Id, form.Revision, false);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return version;
    }

    public static FlowBinding Suggest(FlowSnapshot flow, FlowBinding old, FormSchema schema, RoleDirectory roles)
    {
        var analysis = FlowAnalyzer.Analyze(flow);
        var keys = schema.All().Where(c => ComponentTypes.IsMappable(c.Type)).ToList();
        var binding = new FlowBinding { Leave = old.Leave };
        if (binding.Leave is { ApprovedNodeId: { } node } && flow.Nodes.All(n => n.Id != node)) binding.Leave.ApprovedNodeId = null;
        foreach (var f in analysis.Fields)
        {
            var key = old.FieldMap.GetValueOrDefault(f.Name) is { } k && keys.Any(c => c.Key == k) ? k
                : keys.FirstOrDefault(c => c.Key == f.Name || c.Label == f.Name)?.Key;
            if (key is not null) binding.FieldMap[f.Name] = key;
        }
        foreach (var s in analysis.Stages.Where(s => s.Type == NodeType.Stage))
            binding.Stages[s.Id] = old.Stages.GetValueOrDefault(s.Id) ?? new() { Mode = s.SuggestedMode, RoleId = roles.Guess(s.Name) };
        return binding;
    }

    public static Simulation Simulate(FormSchema schema, FlowBinding binding, FlowSnapshot flow, JsonObject values, RoleDirectory roles, CompanyData? company = null)
    {
        var graph = new FlowGraph(flow);
        if (graph.Start is null) throw AppException.Invalid("流程沒有開始節點。");
        var runtime = new FlowRuntime(graph, PolicyFor(schema, binding));

        // 和真的送件一樣：先只有申請人的值，每過一關才多出那一關填的值
        var data = FormValues.Apply(schema, [], values, null, _ => null, false, company).Data;
        runtime.Start(FormValues.ToFlowData(schema, binding, data));
        while (runtime.Nodes.Where(n => n.Value.State == NodeState.Waiting).OrderBy(n => n.Value.Order).Select(n => n.Key).FirstOrDefault() is { } id)
        {
            data = FormValues.Apply(schema, data, values, id, _ => null, false, company).Data;
            runtime.Complete(id, FormValues.ToFlowData(schema, binding, data));
        }

        // 步驟照「真正啟動」的先後排，不是照到達的先後
        var entered = runtime.Events.Where(e => e.Type == FlowEventType.Entered).Select(e => e.NodeId).ToList();
        var steps = entered.Select((id, i) => new SimulatedNode(id, graph.Nodes[id].StageName, i, runtime.Nodes[id].State,
            binding.Stages.GetValueOrDefault(id) is { Mode: not StageMode.Auto } s && runtime.Events.Any(e => e.NodeId == id && e.Type == FlowEventType.Waiting) ? roles.NameOf(s.RoleId) : null,
            runtime.Nodes[id].Reason, [.. runtime.Events.Where(e => e.NodeId == id && e.Type == FlowEventType.Rule)])).ToList();
        return new(steps, [.. runtime.TakenEdges.Order()], runtime.Status, runtime.StuckReason);
    }

    public static FlowPolicy PolicyFor(FormSchema schema, FlowBinding binding)
    {
        var owners = schema.All().Where(c => ComponentTypes.IsInput(c.Type) && c.Stages is { Count: > 0 }).GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.First().Stages!);
        return new(binding.Stages.ToDictionary(s => s.Key, s => s.Value.Mode),
            binding.FieldMap.Where(m => owners.ContainsKey(m.Value)).ToDictionary(m => m.Key, m => (IReadOnlyCollection<string>)owners[m.Value]));
    }

    private static async Task<Form> Find(BpmDb db, int id, CancellationToken ct) => await db.Forms.FindAsync([id], ct) ?? throw AppException.NotFound("這份表單");

    private static FlowSnapshot? Flow(Form f) => f.FlowJson is null ? null : Json.Read<FlowSnapshot>(f.FlowJson);

    private static bool Dirty(Form f) => f.PublishedRevision != f.Revision;

    private static async Task<int?> PublishedNumber(BpmDb db, Form f, CancellationToken ct) =>
        await db.FormVersions.Where(v => v.Id == f.CurrentVersionId).Select(v => (int?)v.Number).FirstOrDefaultAsync(ct);

    private static FormDetail Detail(Form f, int? number)
    {
        var flow = Flow(f);
        return new(f.Id, f.Name, f.Description, f.Category, Json.Read<FormSchema>(f.SchemaJson), Json.Read<FlowBinding>(f.BindingJson), flow,
            flow is null ? null : FlowAnalyzer.Analyze(flow), f.Revision, number, Dirty(f), f.Archived);
    }

    private static void Expect(Form form, int revision)
    {
        if (form.Revision != revision) throw AppException.Conflict("這份表單在別的視窗改過了，請重新整理再改。");
    }

    private static async Task Touch(BpmDb db, Form form, ICurrentUser me, TimeProvider clock, CancellationToken ct)
    {
        form.Revision++;
        form.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        form.UpdatedBy = me.Name;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw AppException.Conflict("這份表單在別的視窗改過了，請重新整理再改。"); }
    }

    private static string CleanName(string? name) => name?.Trim() is { Length: > 0 } n ? n[..Math.Min(n.Length, 100)] : "未命名表單";
    private static string Clip(string? s) => s is null ? "" : s[..Math.Min(s.Length, 500)];

    /// <summary>擋掉大到不合理或結構不對的內容（匯入 JSON 也走這裡）。內容對不對交給發布前檢查。</summary>
    private static FormSchema Guard(FormSchema schema)
    {
        var all = schema.All().ToList();
        if (all.Count > 500) throw AppException.Invalid("一份表單最多 500 個元件。");
        if (all.Any(c => !ComponentTypes.IsKnown(c.Type))) throw AppException.Invalid("表單裡有不認得的元件類型。");
        if (all.Any(c => c.Id.Length == 0) || all.Select(c => c.Id).Distinct().Count() != all.Count) throw AppException.Invalid("元件的 id 空白或重複。");
        if (all.Any(c => c.Slots is { Count: > 0 } && !ComponentTypes.IsContainer(c.Type))) throw AppException.Invalid("只有區塊和分欄可以放其他元件。");
        foreach (var c in all) c.Width = Math.Clamp(c.Width, 1, 12);
        return schema;
    }
}
