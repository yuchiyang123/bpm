using Bpm.Api.Data;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Flow;

public sealed record SaveOwnFlow(string? Name, List<FlowNode>? Nodes, List<FlowEdge>? Edges, int? Revision);
public sealed record OwnFlowSummary(int VersionId, string Name, string FlowVersion, DateTime UpdatedAt, string UpdatedBy, List<string> UsedBy);

/// <summary>在這個系統裡畫的流程。編號從 -1001 往下排，和主站（正數）、內建流程（-1、-2…）錯開。</summary>
public static class OwnFlows
{
    private const int Base = -1000;
    private static readonly HashSet<string> Ops = ["=", "!=", ">", ">=", "<", "<="];

    public static int VersionId(int id) => Base - id;
    public static bool IsOwn(int versionId) => versionId < Base;
    public static string Label(int revision) => L.T($"第 {revision} 版");

    public static async Task<OwnFlow> FindAsync(BpmDb db, int versionId, CancellationToken ct) =>
        (IsOwn(versionId) ? await db.OwnFlows.FindAsync([Base - versionId], ct) : null) ?? throw AppException.NotFound(L.T("這張流程"));

    public static FlowSnapshot Read(OwnFlow f) => Json.Read<FlowSnapshot>(f.FlowJson) with
    {
        VersionId = VersionId(f.Id), FlowId = VersionId(f.Id), FlowName = f.Name, FlowVersion = Label(f.Revision), Revision = f.Revision,
    };

    public static void MapOwnFlows(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/flows").AddEndpointFilter(async (ctx, next) =>
            ctx.HttpContext.RequestServices.GetRequiredService<ICurrentUser>().IsDesigner()
                ? await next(ctx) : throw AppException.Forbidden(L.T("只有流程管理員可以改流程。")));

        g.MapGet("/own", async (BpmDb db, CancellationToken ct) =>
        {
            var used = (await db.Forms.AsNoTracking().Where(f => f.FlowVersionId < Base).Select(f => new { f.FlowVersionId, f.Name }).ToListAsync(ct)).ToLookup(f => f.FlowVersionId, f => f.Name);
            return (await db.OwnFlows.AsNoTracking().OrderByDescending(f => f.UpdatedAt).ToListAsync(ct))
                .Select(f => new OwnFlowSummary(VersionId(f.Id), f.Name, Label(f.Revision), f.UpdatedAt, f.UpdatedBy, [.. used[VersionId(f.Id)]]));
        });

        g.MapGet("/own/{versionId:int}", async (int versionId, BpmDb db, CancellationToken ct) => Read(await FindAsync(db, versionId, ct)));

        g.MapPost("/own", async (SaveOwnFlow body, BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            var flow = new OwnFlow { Revision = 1 };
            Write(flow, body, me, clock);
            db.OwnFlows.Add(flow);
            await db.SaveChangesAsync(ct);
            return Read(flow);
        });

        g.MapPut("/own/{versionId:int}", async (int versionId, SaveOwnFlow body, BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            var flow = await FindAsync(db, versionId, ct);
            if (flow.Revision != body.Revision) throw Changed();
            Write(flow, body, me, clock);
            flow.Revision++;
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { throw Changed(); }
            return Read(flow);
        });

        // 表單存的是快照，但設計中的表單還指著它；先擋下來，免得之後讀不到
        g.MapDelete("/own/{versionId:int}", async (int versionId, BpmDb db, CancellationToken ct) =>
        {
            var flow = await FindAsync(db, versionId, ct);
            var used = await db.Forms.Where(f => f.FlowVersionId == versionId).Select(f => f.Name).ToListAsync(ct);
            if (used.Count > 0) throw AppException.Conflict(L.T($"「{string.Join(L.T("、"), used)}」還在用這張流程，先幫它換別張再刪。"));
            db.OwnFlows.Remove(flow);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        // 只轉成草稿給編輯器看，不存任何東西
        g.MapPost("/bpmn", async (IFormFile file, RoleDirectory roles, CancellationToken ct) =>
        {
            if (file.Length is 0 or > BpmnReader.MaxBytes) throw AppException.Invalid(L.T("檔案是空的，或超過 4 MB。"));
            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);
            return BpmnReader.Read(buffer.ToArray(), file.FileName, roles);
        }).DisableAntiforgery();

        g.MapPost("/check", (SaveOwnFlow body) => FormChecker.CheckFlow(Guard(body)));
    }

    private static AppException Changed() => AppException.Conflict(L.T("這張流程在別的視窗改過了，請重新打開再改。"));

    private static void Write(OwnFlow flow, SaveOwnFlow body, ICurrentUser me, TimeProvider clock)
    {
        flow.Name = body.Name?.Trim() is { Length: > 0 } n ? n[..Math.Min(n.Length, 100)] : throw AppException.Invalid(L.T("流程要有名稱。"));
        flow.FlowJson = Json.Write(Guard(body));
        (flow.UpdatedAt, flow.UpdatedBy) = (clock.GetUtcNow().UtcDateTime, me.Name);
    }

    /// <summary>擋掉結構不對的內容；還沒畫完可以先存，畫得對不對由檢查和發布來把關。</summary>
    internal static FlowSnapshot Guard(SaveOwnFlow body)
    {
        var (nodes, edges) = (body.Nodes ?? [], body.Edges ?? []);
        if (nodes.Count is 0 or > 200 || edges.Count > 600) throw AppException.Invalid(L.T("一張流程最多 200 關、600 條連線，而且不能是空的。"));
        if (nodes.Any(n => n is null || string.IsNullOrEmpty(n.Id) || n.Id.Length > 100 || n.StageName is null || n.StageName.Length > 100 || n.Type is not (NodeType.Start or NodeType.Stage or NodeType.End) || !double.IsFinite(n.PositionX) || !double.IsFinite(n.PositionY)))
            throw AppException.Invalid(L.T("流程裡有內容不對的關卡。"));
        var ids = nodes.Select(n => n.Id).ToHashSet();
        if (ids.Count != nodes.Count) throw AppException.Invalid(L.T("關卡的 id 重複了。"));
        if (edges.Any(e => e is null || !ids.Contains(e.SourceNodeId ?? "") || !ids.Contains(e.TargetNodeId ?? ""))) throw AppException.Invalid(L.T("有連線接到不存在的關卡。"));
        foreach (var n in nodes)
            if ((n.Rules?.Count ?? 0) > 50 || (n.Rules ?? []).Any(r => r is null || r.Action is not { Type: >= RuleAction.Notify and <= RuleAction.Assign } || r.Action.Message?.Length > 500 || r.Action.To is { } to && new[] { to.RoleId, to.PersonId, to.PersonName, to.FieldKey }.Any(x => x?.Length > 100)))
                throw AppException.Invalid(L.T($"「{n.StageName}」的通知設定不對。"));
        foreach (var c in edges.Select(e => e.Condition).Concat(nodes.SelectMany(n => n.Rules ?? []).Select(r => r.Condition))) Guard(c, 0);
        return new(0, 0, null, null, nodes, edges);
    }

    private static void Guard(ConditionGroup? group, int depth)
    {
        if (group is null) return;
        if (depth > 5 || group.Operator is not ("AND" or "OR") || (group.Leaves?.Count ?? 0) + (group.Groups?.Count ?? 0) > 50
            || (group.Leaves ?? []).Any(l => l is null || l.Field is null || l.Field.Length > 100 || l.Value is null || l.Value.Length > 200 || !Ops.Contains(l.Op ?? "")))
            throw AppException.Invalid(L.T("流程裡有看不懂的條件。"));
        foreach (var g in group.Groups ?? []) Guard(g ?? throw AppException.Invalid(L.T("流程裡有看不懂的條件。")), depth + 1);
    }
}
