using System.Text.Json.Nodes;
using Bpm.Api.Company;
using Bpm.Api.Components;
using Bpm.Api.Data;
using Bpm.Api.Flow;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Cases;

/// <summary>案件的所有寫入。流程怎麼走交給 FlowRuntime，這裡負責權限、驗證、存檔。</summary>
public sealed class CaseService(BpmDb db, ICurrentUser me, RoleDirectory roles, Features features, TimeProvider clock)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;
    private Access? _access;

    private async Task<Access> AccessAsync(CancellationToken ct) => _access ??= await Access.LoadAsync(db, me, clock, ct);

    public async Task<int> CreateAsync(int formId, JsonObject values, bool submit, CancellationToken ct)
    {
        var found = await (from f in db.Forms
                           join v in db.FormVersions on f.CurrentVersionId equals v.Id
                           where f.Id == formId && !f.Archived
                           select new { v, f.AccessJson }).FirstOrDefaultAsync(ct);
        if (found is null || !Json.Read<FormAccess>(found.AccessJson).CanApply(me, (await AccessAsync(ct)).Self)) throw AppException.NotFound(L.T("可以申請的表單"));
        var version = found.v;
        var now = Now;
        // 檢查額度到存檔之間不能有別的寫入，所以整段包在同一個交易裡（SQLite 一次只有一個寫入者）
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var item = new Case
        {
            FormId = formId, FormVersion = version, ApplicantId = me.Id, ApplicantName = me.Name,
            Status = CaseStatus.Draft, CreatedAt = now, UpdatedAt = now,
        };
        db.Cases.Add(item);
        await db.SaveChangesAsync(ct); // 先拿到案件編號
        await FillDraftAsync(item, values, submit, ct);
        await db.SaveChangesAsync(ct);
        await AttachFilesAsync(item, ct);
        await tx.CommitAsync(ct);
        return item.Id;
    }

    public async Task SaveDraftAsync(int id, JsonObject values, bool submit, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        if (item.ApplicantId != me.Id) throw AppException.NotFound(L.T("這個案件"));
        if (item.Status != CaseStatus.Draft) throw AppException.Conflict(L.T("這個案件已經送出了。"));
        // 存草稿之後才被收回權限的，草稿留著但不能送
        if (submit && !Json.Read<FormAccess>(await db.Forms.Where(f => f.Id == item.FormId).Select(f => f.AccessJson).FirstAsync(ct)).CanApply(me, _access!.Self))
            throw AppException.Forbidden(L.T("你現在沒有權限申請這張表單。"));
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await FillDraftAsync(item, values, submit, ct);
        await SaveOrConflictAsync(item, L.T("這份草稿在別的視窗改過了，請重新整理。"), ct);
        await AttachFilesAsync(item, ct);
        await tx.CommitAsync(ct);
    }

    public async Task DeleteDraftAsync(int id, CancellationToken ct)
    {
        var item = await db.Cases.FirstOrDefaultAsync(c => c.Id == id && c.ApplicantId == me.Id, ct) ?? throw AppException.NotFound(L.T("這份草稿"));
        if (item.Status != CaseStatus.Draft) throw AppException.Conflict(L.T("已經送出的案件不能刪除，可以撤回。"));
        db.Cases.Remove(item);
        await SaveOrConflictAsync(null, L.T("這份草稿剛剛被更新過，請重新整理。"), ct);
    }

    public async Task CompleteAsync(int id, string nodeId, JsonObject values, CancellationToken ct)
    {
        // 並行的兩關剛好同時送出時，後到的重讀一次再套用；同一關則會發現已經被處理
        for (var attempt = 0; ; attempt++)
        {
            db.ChangeTracker.Clear();
            var item = await LoadAsync(id, ct);
            var node = item.Nodes.FirstOrDefault(n => n.NodeId == nodeId);
            await RequireHandlerAsync(item, node, ct);
            if (item.Status == CaseStatus.Withdrawn) throw AppException.Conflict(L.T("申請人已經撤回這個案件。"));
            if (node!.State != NodeState.Waiting) throw AppException.Conflict(node.CompletedBy is { } by ? L.T($"「{node.Name}」已經由{L.Show(by)}處理完了。") : L.T($"「{node.Name}」目前不需要處理。"));

            var v = Unpack(item.FormVersion);
            var company = await CompanyData.LoadAsync(db, item.ApplicantId, values, clock, ct, item.Id);
            var result = FormValues.Apply(v.Schema, Json.Read<JsonObject>(item.DataJson), values, nodeId, await FileFinderAsync(values, item.Id, ct), true, company);
            ThrowIfInvalid(result);
            item.DataJson = Json.Write(result.Data);
            node.CompletedAt = Now;
            (node.CompletedBy, node.CompletedById) = (_access!.SignAs(node), me.Id);
            var runtime = Restore(item, v);
            runtime.Complete(nodeId, FormValues.ToFlowData(v.Schema, v.Binding, result.Data));
            Record(item, v, runtime, result.Submitted, company);
            await LeaveService.SettleAsync(db, item, v.Binding.Leave, ct);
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
        await RequireHandlerAsync(item, node, ct);
        if (item.Status == CaseStatus.Withdrawn || node!.State != NodeState.Stuck) throw AppException.Conflict(L.T("這一關沒有卡住。"));
        var v = Unpack(item.FormVersion);
        if (v.Binding.Stages.GetValueOrDefault(nodeId) is not { Mode: not StageMode.Auto }) throw AppException.Conflict(L.T("這一關沒有人工步驟，不能重填。請申請人撤回後重新送件。"));
        var runtime = Restore(item, v);
        runtime.Reopen(nodeId);
        AddEvent(item, CaseEventType.Reopened, nodeId, node.Name, null);
        Record(item, v, runtime, null, await CompanyData.LoadAsync(db, item.ApplicantId, null, clock, ct));
        await SaveOrConflictAsync(item, L.T("這個案件剛剛被別人更新了，請重新整理。"), ct);
    }

    public async Task WithdrawAsync(int id, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        if (item.ApplicantId != me.Id) throw AppException.Forbidden(L.T("只有申請人可以撤回案件。"));
        if (item.Status is not (CaseStatus.Running or CaseStatus.Stuck)) throw AppException.Conflict(L.T("這個案件現在不能撤回。"));
        item.Status = CaseStatus.Withdrawn;
        item.FinishedAt = Now;
        AddEvent(item, CaseEventType.Withdrawn, null, null, null);
        await LeaveService.SettleAsync(db, item, Json.Read<FlowBinding>(item.FormVersion.BindingJson).Leave, ct);
        await SaveOrConflictAsync(item, L.T("這個案件剛剛被別人更新了，請重新整理再撤回。"), ct);
    }

    private sealed record Definition(FormSchema Schema, FlowBinding Binding, FlowGraph Graph);

    private static Definition Unpack(FormVersion v) =>
        new(Json.Read<FormSchema>(v.SchemaJson), Json.Read<FlowBinding>(v.BindingJson), new(Json.Read<FlowSnapshot>(v.FlowJson)));

    private async Task<Case> LoadAsync(int id, CancellationToken ct) =>
        await (await AccessAsync(ct)).Visible(db.Cases.Include(c => c.FormVersion).Include(c => c.Nodes)).FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw AppException.NotFound(L.T("這個案件"));

    private async Task RequireHandlerAsync(Case item, CaseNode? node, CancellationToken ct)
    {
        if (node is null) throw AppException.Conflict(L.T("案件還沒走到這一關。"));
        if (!(await AccessAsync(ct)).CanHandle(item.ApplicantId, node))
            throw AppException.Forbidden(L.T($"「{node.Name}」由{node.AssigneeName ?? roles.NameOf(node.RoleId)}負責，你不能處理。"));
    }

    /// <summary>整理申請人填的值；submit 時一併檢查、保留額度並開始流程。</summary>
    private async Task FillDraftAsync(Case item, JsonObject values, bool submit, CancellationToken ct)
    {
        var v = Unpack(item.FormVersion);
        var company = await CompanyData.LoadAsync(db, me.Id, values, clock, ct, item.Id);
        if (submit && features.Missing(v.Schema, v.Binding).Select(m => m.Feature).FirstOrDefault() is { } missing)
            throw AppException.Forbidden(L.T($"這張表單用到「{Features.NameOf(missing)}」，目前沒有開通，不能提出新的申請。"));

        var result = FormValues.Apply(v.Schema, [], values, null, await FileFinderAsync(values, item.Id, ct), submit, company);
        item.DataJson = Json.Write(result.Data);
        var title = v.Schema.TitleKey is { Length: > 0 } key ? result.Data[key]?.ToString() : null;
        item.Title = string.IsNullOrWhiteSpace(title) ? item.FormVersion.Name : title.Length > 200 ? title[..200] : title;
        item.UpdatedAt = Now;
        if (!submit) return;

        if (v.Binding.Leave is { } leave) await LeaveService.SubmitAsync(db, item, leave, result.Data, company, result.Errors, ct);
        ThrowIfInvalid(result);
        if (company.Managers.Count == 0 && v.Binding.Stages.Values.Any(s => s.Mode != StageMode.Auto && Approvers.IsManager(s.RoleId)))
            throw AppException.Invalid(company.Applicant is null ? L.T("你還沒有員工資料，找不到直屬主管。請人資先建立。") : L.T("你的員工資料沒有設定直屬主管，請人資補上後再送出。"));

        item.SubmittedAt = Now;
        item.ApplicantRolesJson = Json.Write(me.Roles.Order());
        AddEvent(item, CaseEventType.Submitted, null, null, result.Data);
        var runtime = new FlowRuntime(v.Graph, FormEndpoints.PolicyFor(v.Schema, v.Binding));
        runtime.Start(FormValues.ToFlowData(v.Schema, v.Binding, result.Data));
        Record(item, v, runtime, null, company);
        await LeaveService.SettleAsync(db, item, v.Binding.Leave, ct);
    }

    /// <summary>
    /// 主管、部屬關係改過之後，把還在等主管簽的關卡改派給現在的主管。
    /// </summary>
    public async Task ReassignAsync(CancellationToken ct)
    {
        var waiting = await db.Cases.Include(c => c.Nodes).Where(c => (c.Status == CaseStatus.Running || c.Status == CaseStatus.Stuck)
            && c.Nodes.Any(n => n.State == NodeState.Waiting && n.AssigneeId != null && n.RoleId != Approvers.Applicant)).ToListAsync(ct);
        foreach (var item in waiting)
        {
            var company = await CompanyData.LoadAsync(db, item.ApplicantId, null, clock, ct);
            foreach (var n in item.Nodes.Where(n => n is { State: NodeState.Waiting, AssigneeId: not null, RoleId: not Approvers.Applicant }))
                if (Approvers.Pick(n.RoleId, company.Managers) is { } boss && boss.UserId != n.AssigneeId)
                {
                    (n.AssigneeId, n.AssigneeName) = (boss.UserId, boss.Name);
                    item.Version++;
                }
        }
        await db.SaveChangesAsync(ct);
    }

    private static FlowRuntime Restore(Case item, Definition v) => new(v.Graph, FormEndpoints.PolicyFor(v.Schema, v.Binding))
    {
        Nodes = item.Nodes.Where(n => n.State != NodeState.Past).ToDictionary(n => n.NodeId, n => new NodeProgress(n.State, n.Order) { Reason = n.Reason }),
        TakenEdges = Json.Read<HashSet<int>>(item.TakenEdgesJson),
    };

    /// <summary>把引擎跑完的結果寫回案件。</summary>
    private void Record(Case item, Definition v, FlowRuntime runtime, JsonObject? submitted, CompanyData company)
    {
        var now = Now;
        var own = Json.Read<HashSet<string>>(item.ApplicantRolesJson);
        var signers = item.Nodes.ToDictionary(n => n.NodeId, n => n.CompletedBy);
        var fresh = runtime.Events.Where(e => e.Type == FlowEventType.Entered).Select(e => e.NodeId).ToHashSet();
        // 退回之後還沒重新走到的關卡留著紀錄，處理過的人才看得到案件
        foreach (var n in item.Nodes.Where(n => !runtime.Nodes.ContainsKey(n.NodeId))) n.State = NodeState.Past;
        foreach (var (nodeId, p) in runtime.Nodes)
        {
            var node = item.Nodes.FirstOrDefault(n => n.NodeId == nodeId);
            var setting = v.Binding.Stages.GetValueOrDefault(nodeId);
            if (node is null)
                item.Nodes.Add(node = new() { NodeId = nodeId, Name = v.Graph.Nodes[nodeId].StageName, Order = p.Order, ArrivedAt = now });
            else if (node.State == NodeState.Past || (fresh.Contains(nodeId) && node.CompletedAt is not null))
                (node.ArrivedAt, node.CompletedAt, node.CompletedBy) = (now, null, null);
            node.Order = p.Order;
            // 有真的停下來等人的關卡才記角色；自動通過的不算那個角色經手過
            if (p.State == NodeState.Waiting)
            {
                node.RoleId = setting?.RoleId;
                // 申請人的主管；或這一關剛好是申請人自己的角色，不能自己簽，改送主管
                var boss = Approvers.IsManager(node.RoleId) || own.Contains(node.RoleId ?? "") ? Approvers.Pick(node.RoleId, company.Managers) : null;
                (node.AssigneeId, node.AssigneeName) = node.RoleId == Approvers.Applicant ? (item.ApplicantId, item.ApplicantName) : (boss?.UserId, boss?.Name);
                (node.CompletedAt, node.CompletedBy) = (null, null); // CompletedById 留著，上一輪處理過的人才看得到
            }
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
            var at = item.Nodes.First(n => n.NodeId == e.NodeId);
            if (t == CaseEventType.Completed) ev.ActorName = signers.GetValueOrDefault(e.NodeId) ?? me.Name;
            if (t is CaseEventType.Waiting or CaseEventType.Completed)
                ev.RoleName = at.AssigneeName is { } who ? L.Keep(() => L.T($"{who}（{(Approvers.IsManager(at.RoleId) ? L.T("主管") : roles.NameOf(at.RoleId))}）")) : roles.RawName(v.Binding.Stages.GetValueOrDefault(e.NodeId)?.RoleId);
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
        if (r.Errors.Count > 0) throw AppException.Invalid(L.T($"有 {r.Errors.Count} 個欄位需要修改。"), r.Errors);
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
