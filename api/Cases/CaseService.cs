using System.Text.Json.Nodes;
using Bpm.Api.Data;
using Bpm.Api.Flow;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Cases;

public static class CaseQueries
{
    /// <summary>看得到的案件：自己申請的、走到過自己角色的，流程管理員看全部（別人的草稿除外）。</summary>
    public static IQueryable<Case> VisibleTo(this IQueryable<Case> cases, ICurrentUser me)
    {
        var (id, roles, all) = (me.Id, me.Roles.ToList(), me.IsDesigner());
        return cases.Where(c => c.ApplicantId == id || (c.Status != CaseStatus.Draft && (all || c.Nodes.Any(n => n.RoleId != null && roles.Contains(n.RoleId)))));
    }
}

/// <summary>案件的所有寫入。流程怎麼走交給 FlowRuntime，這裡負責權限、驗證、存檔。</summary>
public sealed class CaseService(BpmDb db, ICurrentUser me, RoleDirectory roles, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<int> CreateAsync(int formId, JsonObject values, bool submit, CancellationToken ct)
    {
        var version = await (from f in db.Forms
                             join v in db.FormVersions on f.CurrentVersionId equals v.Id
                             where f.Id == formId && !f.Archived
                             select v).FirstOrDefaultAsync(ct) ?? throw AppException.NotFound("可以申請的表單");
        var now = Now;
        var item = new Case
        {
            FormId = formId, FormVersion = version, ApplicantId = me.Id, ApplicantName = me.Name,
            Status = CaseStatus.Draft, CreatedAt = now, UpdatedAt = now,
        };
        await FillDraftAsync(item, values, submit, ct);
        db.Cases.Add(item);
        if (submit) Start(item);
        await db.SaveChangesAsync(ct);
        await AttachFilesAsync(item, ct);
        return item.Id;
    }

    public async Task SaveDraftAsync(int id, JsonObject values, bool submit, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        if (item.ApplicantId != me.Id) throw AppException.NotFound("這個案件");
        if (item.Status != CaseStatus.Draft) throw AppException.Conflict("這個案件已經送出了。");
        await FillDraftAsync(item, values, submit, ct);
        if (submit) Start(item);
        await SaveOrConflictAsync(item, "這份草稿在別的視窗改過了，請重新整理。", ct);
        await AttachFilesAsync(item, ct);
    }

    public async Task DeleteDraftAsync(int id, CancellationToken ct)
    {
        var item = await db.Cases.FirstOrDefaultAsync(c => c.Id == id && c.ApplicantId == me.Id, ct) ?? throw AppException.NotFound("這份草稿");
        if (item.Status != CaseStatus.Draft) throw AppException.Conflict("已經送出的案件不能刪除，可以撤回。");
        db.Cases.Remove(item);
        await SaveOrConflictAsync(null, "這份草稿剛剛被更新過，請重新整理。", ct);
    }

    public async Task CompleteAsync(int id, string nodeId, JsonObject values, CancellationToken ct)
    {
        // 並行的兩關剛好同時送出時，後到的重讀一次再套用；同一關則會發現已經被處理
        for (var attempt = 0; ; attempt++)
        {
            db.ChangeTracker.Clear();
            var item = await LoadAsync(id, ct);
            var node = item.Nodes.FirstOrDefault(n => n.NodeId == nodeId);
            RequireRole(item, node);
            if (item.Status == CaseStatus.Withdrawn) throw AppException.Conflict("申請人已經撤回這個案件。");
            if (node!.State != NodeState.Waiting) throw AppException.Conflict(node.CompletedBy is { } by ? $"「{node.Name}」已經由{by}處理完了。" : $"「{node.Name}」目前不需要處理。");

            var v = Unpack(item.FormVersion);
            var result = FormValues.Apply(v.Schema, Json.Read<JsonObject>(item.DataJson), values, nodeId, await FileFinderAsync(values, item.Id, ct));
            ThrowIfInvalid(result);
            item.DataJson = Json.Write(result.Data);
            node.CompletedAt = Now;
            node.CompletedBy = me.Name;
            var runtime = Restore(item, v);
            runtime.Complete(nodeId, FormValues.ToFlowData(v.Schema, v.Binding, result.Data));
            Record(item, v, runtime, result.Submitted);
            item.Version++;
            try
            {
                await db.SaveChangesAsync(ct);
                await AttachFilesAsync(item, ct);
                return;
            }
            catch (DbUpdateException e) when (IsConflict(e) && attempt < 5) { }
        }
    }

    public async Task ReopenAsync(int id, string nodeId, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        var node = item.Nodes.FirstOrDefault(n => n.NodeId == nodeId);
        RequireRole(item, node);
        if (item.Status == CaseStatus.Withdrawn || node!.State != NodeState.Stuck) throw AppException.Conflict("這一關沒有卡住。");
        var v = Unpack(item.FormVersion);
        if (v.Binding.Stages.GetValueOrDefault(nodeId) is not { Mode: not StageMode.Auto }) throw AppException.Conflict("這一關沒有人工步驟，不能重填。請申請人撤回後重新送件。");
        var runtime = Restore(item, v);
        runtime.Reopen(nodeId);
        AddEvent(item, CaseEventType.Reopened, nodeId, node.Name, null);
        Record(item, v, runtime, null);
        await SaveOrConflictAsync(item, "這個案件剛剛被別人更新了，請重新整理。", ct);
    }

    public async Task WithdrawAsync(int id, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        if (item.ApplicantId != me.Id) throw AppException.Forbidden("只有申請人可以撤回案件。");
        if (item.Status is not (CaseStatus.Running or CaseStatus.Stuck)) throw AppException.Conflict("這個案件現在不能撤回。");
        item.Status = CaseStatus.Withdrawn;
        item.FinishedAt = Now;
        AddEvent(item, CaseEventType.Withdrawn, null, null, null);
        await SaveOrConflictAsync(item, "這個案件剛剛被別人更新了，請重新整理再撤回。", ct);
    }

    private sealed record Definition(FormSchema Schema, FlowBinding Binding, FlowGraph Graph);

    private static Definition Unpack(FormVersion v) =>
        new(Json.Read<FormSchema>(v.SchemaJson), Json.Read<FlowBinding>(v.BindingJson), new(Json.Read<FlowSnapshot>(v.FlowJson)));

    private async Task<Case> LoadAsync(int id, CancellationToken ct) =>
        await db.Cases.Include(c => c.FormVersion).Include(c => c.Nodes).VisibleTo(me).FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw AppException.NotFound("這個案件");

    /// <summary>後端唯一決定「誰能處理這一關」的地方：必須有這一關的負責角色。</summary>
    private void RequireRole(Case item, CaseNode? node)
    {
        if (node is null) throw AppException.Conflict("案件還沒走到這一關。");
        if (node.RoleId is null || !me.Roles.Contains(node.RoleId))
            throw AppException.Forbidden($"「{node.Name}」由{roles.NameOf(node.RoleId)}負責，你不能處理。");
    }

    private async Task FillDraftAsync(Case item, JsonObject values, bool validate, CancellationToken ct)
    {
        var schema = Json.Read<FormSchema>(item.FormVersion.SchemaJson);
        var result = FormValues.Apply(schema, [], values, null, await FileFinderAsync(values, item.Id, ct), validate);
        if (validate) ThrowIfInvalid(result);
        item.DataJson = Json.Write(result.Data);
        var title = schema.TitleKey is { Length: > 0 } key ? result.Data[key]?.ToString() : null;
        item.Title = string.IsNullOrWhiteSpace(title) ? item.FormVersion.Name : title.Length > 200 ? title[..200] : title;
        item.UpdatedAt = Now;
    }

    private void Start(Case item)
    {
        var v = Unpack(item.FormVersion);
        var data = Json.Read<JsonObject>(item.DataJson);
        var now = Now;
        item.SubmittedAt = now;
        AddEvent(item, CaseEventType.Submitted, null, null, data);
        var runtime = new FlowRuntime(v.Graph, FormEndpoints.PolicyFor(v.Schema, v.Binding));
        runtime.Start(FormValues.ToFlowData(v.Schema, v.Binding, data));
        Record(item, v, runtime, null);
    }

    private static FlowRuntime Restore(Case item, Definition v) => new(v.Graph, FormEndpoints.PolicyFor(v.Schema, v.Binding))
    {
        Nodes = item.Nodes.ToDictionary(n => n.NodeId, n => new NodeProgress(n.State, n.Order) { Reason = n.Reason }),
        TakenEdges = Json.Read<HashSet<int>>(item.TakenEdgesJson),
    };

    /// <summary>把引擎跑完的結果寫回案件。</summary>
    private void Record(Case item, Definition v, FlowRuntime runtime, JsonObject? submitted)
    {
        var now = Now;
        foreach (var (nodeId, p) in runtime.Nodes)
        {
            var node = item.Nodes.FirstOrDefault(n => n.NodeId == nodeId);
            var setting = v.Binding.Stages.GetValueOrDefault(nodeId);
            if (node is null)
                item.Nodes.Add(node = new() { NodeId = nodeId, Name = v.Graph.Nodes[nodeId].StageName, Order = p.Order, ArrivedAt = now });
            // 有真的停下來等人的關卡才記角色；自動通過的不算那個角色經手過
            if (p.State == NodeState.Waiting) node.RoleId = setting?.RoleId;
            if (p.State == NodeState.Waiting) (node.CompletedAt, node.CompletedBy) = (null, null);
            else if (p.State != NodeState.Joining) node.CompletedAt ??= now;
            (node.State, node.Reason) = (p.State, p.Reason);
        }

        foreach (var e in runtime.Events)
        {
            CaseEventType? type = e.Type switch
            {
                FlowEventType.Waiting => CaseEventType.Waiting,
                FlowEventType.AutoPassed => CaseEventType.AutoPassed,
                FlowEventType.Completed => CaseEventType.Completed,
                FlowEventType.Joining => CaseEventType.Joining,
                FlowEventType.Rule => CaseEventType.Notice,
                FlowEventType.Stuck => CaseEventType.Stuck,
                FlowEventType.Finished => CaseEventType.Finished,
                _ => null,
            };
            if (type is not { } t) continue;
            var ev = AddEvent(item, t, e.NodeId, v.Graph.Nodes[e.NodeId].StageName, t == CaseEventType.Completed ? submitted : null, byMe: t == CaseEventType.Completed);
            (ev.Message, ev.ActionType) = (e.Message, e.ActionType);
            if (t is CaseEventType.Waiting or CaseEventType.Completed) ev.RoleName = roles.NameOf(v.Binding.Stages.GetValueOrDefault(e.NodeId)?.RoleId);
        }

        item.TakenEdgesJson = Json.Write(runtime.TakenEdges.Order());
        item.UpdatedAt = now;
        item.Status = runtime.Status switch { FlowStatus.Completed => CaseStatus.Completed, FlowStatus.Stuck => CaseStatus.Stuck, _ => CaseStatus.Running };
        if (item.Status != CaseStatus.Completed) return;
        item.FinishedAt = now;
        item.Outcome = runtime.TakenEdges.Select(v.Graph.Edge).Where(e => v.Graph.Nodes[e.TargetNodeId].Type == NodeType.End)
            .Select(e => v.Graph.Nodes[e.SourceNodeId].StageName).LastOrDefault();
    }

    private CaseEvent AddEvent(Case item, CaseEventType type, string? nodeId, string? nodeName, JsonObject? data, bool byMe = true)
    {
        var e = new CaseEvent { At = Now, Type = type, NodeId = nodeId, NodeName = nodeName, ActorName = byMe ? me.Name : null, DataJson = data is null ? null : Json.Write(data) };
        item.Events.Add(e);
        return e;
    }

    private static void ThrowIfInvalid(FormResult r)
    {
        if (r.Errors.Count > 0) throw AppException.Invalid($"有 {r.Errors.Count} 個欄位需要修改。", r.Errors);
    }

    private async Task SaveOrConflictAsync(Case? item, string message, CancellationToken ct)
    {
        if (item is not null) item.Version++;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException e) when (IsConflict(e)) { throw AppException.Conflict(message); }
    }

    /// <summary>別人先存了：版本號對不上，或兩邊都要新增同一關而撞到唯一鍵（同一批指令裡，唯一鍵會比版本號先報錯）。</summary>
    private static bool IsConflict(DbUpdateException e) =>
        e is DbUpdateConcurrencyException || e.InnerException is SqliteException { SqliteErrorCode: 19 };

    /// <summary>只能用自己上傳、還沒屬於別的案件的檔案，或這個案件原本就有的。</summary>
    private async Task<Func<Guid, FileRef?>> FileFinderAsync(JsonObject values, int caseId, CancellationToken ct)
    {
        var ids = FileIds(values).ToList();
        if (ids.Count == 0) return _ => null;
        var found = await db.Files.AsNoTracking().Where(f => ids.Contains(f.Id) && (f.CaseId == null ? f.UploaderId == me.Id : f.CaseId == caseId))
            .ToDictionaryAsync(f => f.Id, f => new FileRef(f.Id, f.Name, f.Size), ct);
        return id => found.GetValueOrDefault(id);
    }

    private async Task AttachFilesAsync(Case item, CancellationToken ct)
    {
        var ids = FileIds(Json.Read<JsonObject>(item.DataJson)).ToList();
        if (ids.Count > 0) await db.Files.Where(f => ids.Contains(f.Id) && f.CaseId == null).ExecuteUpdateAsync(s => s.SetProperty(f => f.CaseId, item.Id), ct);
    }

    private static IEnumerable<Guid> FileIds(JsonObject values) => values.Select(v => v.Value).OfType<JsonArray>()
        .SelectMany(a => a.OfType<JsonObject>()).Select(o => Guid.TryParse(o["id"]?.ToString(), out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty);
}
