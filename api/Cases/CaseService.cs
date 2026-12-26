using System.Text.Json.Nodes;
using Bpm.Api.Company;
using Bpm.Api.Components;
using Bpm.Api.Data;
using Bpm.Api.Flow;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Bpm.Api.Mail;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Cases;

/// <summary>案件的所有寫入。流程怎麼走交給 FlowRuntime，這裡負責權限、驗證、存檔。</summary>
public sealed class CaseService(BpmDb db, ICurrentUser me, RoleDirectory roles, Features features, Postman postman, TimeProvider clock)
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
        await postman.WriteAsync(item, ct);
        await db.SaveChangesAsync(ct);
        await AttachFilesAsync(item, ct);
        await tx.CommitAsync(ct);
        return item.Id;
    }

    public async Task SaveDraftAsync(int id, JsonObject values, bool submit, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        if (item.ApplicantId != me.Id) throw AppException.NotFound(L.T("這個案件"));
        if (item.Status is not (CaseStatus.Draft or CaseStatus.Returned)) throw AppException.Conflict(L.T("這個案件已經送出了。"));
        // 存草稿之後才被收回權限的，草稿留著但不能送。退回修改的早就送過了，不受影響
        if (submit && item.Status == CaseStatus.Draft && !Json.Read<FormAccess>(await db.Forms.Where(f => f.Id == item.FormId).Select(f => f.AccessJson).FirstAsync(ct)).CanApply(me, _access!.Self))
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
            if (item.Status == CaseStatus.Returned) throw AppException.Conflict(L.T("這個案件已經退回給申請人修改。"));
            if (node!.State != NodeState.Waiting) throw AppException.Conflict(node.CompletedBy is { } by ? L.T($"「{node.Name}」已經由{L.Show(by)}處理完了。") : L.T($"「{node.Name}」目前不需要處理。"));

            NoPending(node, L.T("還在等{0}回覆加簽，回覆之後才能完成這一關。"));
            var v = Unpack(item.FormVersion);
            var before = Json.Read<JsonObject>(item.DataJson);
            var company = await CompanyData.LoadAsync(db, item.ApplicantId, values, clock, ct, item.Id, people: PeopleIn(v.Binding, before));
            var result = FormValues.Apply(v.Schema, before, values, nodeId, await FileFinderAsync(values, item.Id, ct), true, company);
            CheckPicked(v, result, nodeId, company);
            ThrowIfInvalid(result);
            item.DataJson = Json.Write(result.Data);
            node.CompletedAt = Now;
            (node.CompletedBy, node.CompletedById) = (_access!.SignAs(node), me.Id);
            var runtime = Restore(item, v);
            runtime.Complete(nodeId, FormValues.ToFlowData(v.Schema, v.Binding, result.Data));
            Record(item, v, runtime, result.Submitted, company);
            await LeaveService.SettleAsync(db, item, v.Binding.Leave, ct);
            await postman.WriteAsync(item, ct);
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
        Record(item, v, runtime, null, await CompanyOfAsync(item, v, ct));
        await SaveOrConflictAsync(item, L.T("這個案件剛剛被別人更新了，請重新整理。"), ct);
    }

    // ── 轉給別人、加簽、退回 ──

    /// <summary>這一關改由另一個人處理，自己就不能處理了。流程管理員也可以轉，負責的人離職或找不到人時用。</summary>
    public async Task TransferAsync(int id, string nodeId, string personId, string reason, CancellationToken ct)
    {
        var why = Need(reason, L.T("請填原因。"));
        var (item, node) = await WaitingAsync(id, nodeId, true, ct);
        NoPending(node, L.T("還在等{0}回覆加簽。請先等他回覆或取消加簽，再轉給別人。"));
        var to = await PickAsync(item, node, personId, ct);
        var handler = _access!.CanHandle(item.ApplicantId, node);
        var by = handler ? _access.SignAs(node) : me.Name;
        // 原本負責的人和經手的人之後都還看得到這個案件
        var seen = new Dictionary<string, string>();
        if (node.AssigneeId is { } old) seen[old] = node.AssigneeName ?? "";
        if (handler) seen[me.Id] = me.Name;
        foreach (var (user, name) in seen) node.Signers.Add(new() { CaseId = item.Id, UserId = user, Name = name, State = SignerState.Handed, AskedBy = by, AskedAt = Now });
        (node.RoleId, node.AssigneeId, node.AssigneeName) = (Approvers.Person, to.UserId, to.Name);
        Tell(item, CaseEventType.Transferred, node, by, to.Name, why, to.UserId);
        await SaveOrConflictAsync(item, L.T("這個案件剛剛被別人更新了，請重新整理。"), ct);
    }

    public const int MaxSigners = 10;

    /// <summary>請別人先看過、給意見。全部回覆之後回到原本負責的人，由他決定。</summary>
    public async Task AskAsync(int id, string nodeId, List<string> people, string reason, List<Guid>? files, CancellationToken ct)
    {
        var why = Need(reason, L.T("請填要請他們看什麼。"));
        var ids = people.Distinct().ToList();
        if (ids.Count == 0) throw AppException.Invalid(L.T("請選要請誰加簽。"));
        var (item, node) = await WaitingAsync(id, nodeId, false, ct);
        var asked = node.Signers.Where(s => s.State == SignerState.Asked).ToList();
        if (ids.Count + asked.Count > MaxSigners) throw AppException.Invalid(L.T($"一關最多同時請 {MaxSigners} 個人加簽。"));
        var by = _access!.SignAs(node);
        var attached = await TakeFilesAsync(item, files, ct);
        foreach (var x in ids)
        {
            var who = await PickAsync(item, node, x, ct);
            if (asked.Any(s => s.UserId == who.UserId)) throw AppException.Invalid(L.T($"已經請{who.Name}加簽了。"));
            node.Signers.Add(new() { CaseId = item.Id, UserId = who.UserId, Name = who.Name, State = SignerState.Asked, Reason = why, AskFilesJson = attached, AskedBy = by, AskedAt = Now });
            Tell(item, CaseEventType.SignerAsked, node, by, who.Name, why, who.UserId).FilesJson = attached;
        }
        await SaveOrConflictAsync(item, L.T("這個案件剛剛被別人更新了，請重新整理。"), ct);
    }

    public async Task AnswerAsync(int id, int signerId, bool agree, string? comment, List<Guid>? files, CancellationToken ct)
    {
        var (item, node, signer) = await SignerAsync(id, signerId, ct);
        if (item.ApplicantId == me.Id || !_access!.ActsFor.Contains(signer.UserId)) throw AppException.Forbidden(L.T($"這是請{signer.Name}加簽的，你不能回覆。"));
        if (signer.State != SignerState.Asked) throw AppException.Conflict(L.T("這筆加簽已經回覆或取消了。"));
        var text = agree ? Clip(comment) : Need(comment, L.T("不同意時請寫原因。"));
        (signer.State, signer.Comment, signer.AnsweredAt, signer.FilesJson) = (agree ? SignerState.Agreed : SignerState.Objected, text, Now, await TakeFilesAsync(item, files, ct));
        Tell(item, agree ? CaseEventType.SignerAgreed : CaseEventType.SignerObjected, node, _access.SignAs(signer), null, text).FilesJson = signer.FilesJson;
        await SaveOrConflictAsync(item, L.T("這個案件剛剛被別人更新了，請重新整理。"), ct);
    }

    public async Task CancelAskAsync(int id, int signerId, CancellationToken ct)
    {
        var (item, node, signer) = await SignerAsync(id, signerId, ct);
        if (!Admin(item)) await RequireHandlerAsync(item, node, ct);
        if (signer.State != SignerState.Asked) throw AppException.Conflict(L.T("這筆加簽已經回覆或取消了。"));
        signer.State = SignerState.Cancelled;
        Tell(item, CaseEventType.SignerCancelled, node, _access!.CanHandle(item.ApplicantId, node) ? _access.SignAs(node) : me.Name, signer.Name, null, signer.UserId);
        await SaveOrConflictAsync(item, L.T("這個案件剛剛被別人更新了，請重新整理。"), ct);
    }

    /// <summary>退回，流程圖不用先畫線。</summary>
    /// <param name="to">退回到哪一關；空的是退給申請人修改後重新送出。</param>
    public async Task ReturnAsync(int id, string nodeId, string? to, string reason, CancellationToken ct)
    {
        var why = Need(reason, L.T("請填原因。"));
        var (item, node) = await WaitingAsync(id, nodeId, false, ct);
        var v = Unpack(item.FormVersion);
        var target = string.IsNullOrEmpty(to) ? null : ReturnTargets(item, node, v.Graph, v.Binding).FirstOrDefault(n => n.NodeId == to) ?? throw AppException.Invalid(L.T("不能退回到這一關，請重新選。"));
        Tell(item, CaseEventType.Returned, node, _access!.SignAs(node), target?.Name, why);
        node.CompletedById = me.Id; // 退回的人之後還看得到案件
        if (target is null)
        {
            foreach (var n in item.Nodes) n.State = NodeState.Past;
            (item.Status, item.TakenEdgesJson, item.UpdatedAt) = (CaseStatus.Returned, "[]", Now);
            CloseSigners(item);
            await LeaveService.ReleaseAsync(db, item, ct);
        }
        else
        {
            var runtime = Restore(item, v);
            runtime.Return(nodeId, target.NodeId, FormValues.ToFlowData(v.Schema, v.Binding, Json.Read<JsonObject>(item.DataJson)));
            Record(item, v, runtime, null, await CompanyOfAsync(item, v, ct));
            await LeaveService.SettleAsync(db, item, v.Binding.Leave, ct);
        }
        await SaveOrConflictAsync(item, L.T("這個案件剛剛被別人更新了，請重新整理。"), ct);
    }

    /// <summary>可以退回到哪幾關：有人處理過、而且走得到現在這一關的。</summary>
    public static IEnumerable<CaseNode> ReturnTargets(Case item, CaseNode from, FlowGraph graph, FlowBinding binding) =>
        item.Nodes.Where(n => n != from && n is { State: NodeState.Done, CompletedBy: not null } && binding.Stages.GetValueOrDefault(n.NodeId) is { Mode: not StageMode.Auto }
            && graph.ReachableFrom(n.NodeId).Contains(from.NodeId)).OrderBy(n => n.Order);

    /// <summary>流程管理員可以把等著處理的關卡轉給別人，自己申請的除外。</summary>
    private bool Admin(Case item) => me.IsDesigner() && item.ApplicantId != me.Id;

    private async Task<(Case Item, CaseNode Node)> WaitingAsync(int id, string nodeId, bool admin, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        var node = item.Nodes.FirstOrDefault(n => n.NodeId == nodeId);
        if (node is null || !admin || !Admin(item)) await RequireHandlerAsync(item, node, ct);
        if (item.Status is not (CaseStatus.Running or CaseStatus.Stuck) || node!.State != NodeState.Waiting) throw AppException.Conflict(L.T($"「{node!.Name}」目前不需要處理。"));
        if (node.RoleId == Approvers.Applicant) throw AppException.Conflict(L.T("這一關要由申請人自己處理。"));
        return (item, node);
    }

    private async Task<(Case Item, CaseNode Node, CaseSigner Signer)> SignerAsync(int id, int signerId, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        var node = item.Nodes.FirstOrDefault(n => n.Signers.Any(s => s.Id == signerId && s.State != SignerState.Handed)) ?? throw AppException.NotFound(L.T("這筆加簽"));
        return (item, node, node.Signers.First(s => s.Id == signerId));
    }

    private async Task<Employee> PickAsync(Case item, CaseNode node, string id, CancellationToken ct)
    {
        var who = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.Active && e.UserId != "", ct) ?? throw AppException.Invalid(L.T("找不到這位員工，或已經離職"));
        if (who.UserId == item.ApplicantId) throw AppException.Invalid(L.T("不能選申請人，自己的案件不能自己簽。"));
        if (who.UserId == me.Id) throw AppException.Invalid(L.T("不能選自己。"));
        if (who.UserId == node.AssigneeId) throw AppException.Invalid(L.T($"這一關本來就由{who.Name}處理。"));
        return who;
    }

    /// <param name="message">{0} 換成還沒回覆的人。</param>
    private static void NoPending(CaseNode node, string message)
    {
        var names = node.Signers.Where(s => s.State == SignerState.Asked).Select(s => s.Name).ToList();
        if (names.Count > 0) throw AppException.Conflict(message.Replace("{0}", L.Join(names)));
    }

    /// <summary>已經不在等的關卡，還沒回覆的加簽就不用回了。</summary>
    private static void CloseSigners(Case item)
    {
        var over = item.Status is CaseStatus.Withdrawn or CaseStatus.Returned;
        foreach (var s in item.Nodes.Where(n => over || n.State != NodeState.Waiting).SelectMany(n => n.Signers).Where(s => s.State == SignerState.Asked)) s.State = SignerState.Cancelled;
    }

    private CaseEvent Tell(Case item, CaseEventType type, CaseNode node, string by, string? whom, string? message, string? personId = null)
    {
        var e = AddEvent(item, type, node.NodeId, node.Name, null);
        (e.ActorName, e.RoleName, e.Message, e.PersonId) = (by, whom, string.IsNullOrEmpty(message) ? null : message, personId);
        item.UpdatedAt = Now;
        return e;
    }

    private const int MaxText = 500;
    private static string Clip(string? s) => s?.Trim() is { } t ? t.Length > MaxText ? throw AppException.Invalid(L.T($"最多 {MaxText} 個字。")) : t : "";
    private static string Need(string? s, string message) => Clip(s) is { Length: > 0 } t ? t : throw AppException.Invalid(message);

    public async Task WithdrawAsync(int id, CancellationToken ct)
    {
        var item = await LoadAsync(id, ct);
        if (item.ApplicantId != me.Id) throw AppException.Forbidden(L.T("只有申請人可以撤回案件。"));
        if (item.Status is not (CaseStatus.Running or CaseStatus.Stuck or CaseStatus.Returned)) throw AppException.Conflict(L.T("這個案件現在不能撤回。"));
        item.Status = CaseStatus.Withdrawn;
        item.FinishedAt = Now;
        CloseSigners(item);
        AddEvent(item, CaseEventType.Withdrawn, null, null, null);
        await LeaveService.SettleAsync(db, item, Json.Read<FlowBinding>(item.FormVersion.BindingJson).Leave, ct);
        await SaveOrConflictAsync(item, L.T("這個案件剛剛被別人更新了，請重新整理再撤回。"), ct);
    }

    private sealed record Definition(FormSchema Schema, FlowBinding Binding, FlowGraph Graph);

    private static Definition Unpack(FormVersion v) =>
        new(Json.Read<FormSchema>(v.SchemaJson), Json.Read<FlowBinding>(v.BindingJson), new(Json.Read<FlowSnapshot>(v.FlowJson)));

    private async Task<Case> LoadAsync(int id, CancellationToken ct) =>
        await (await AccessAsync(ct)).Visible(db.Cases.Include(c => c.FormVersion).Include(c => c.Nodes).ThenInclude(n => n.Signers)).FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw AppException.NotFound(L.T("這個案件"));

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
        var again = item.Status == CaseStatus.Returned;
        var company = await CompanyData.LoadAsync(db, me.Id, values, clock, ct, item.Id, people: PeopleIn(v.Binding, []));
        if (submit && !again && features.Missing(v.Schema, v.Binding).Select(m => m.Feature).FirstOrDefault() is { } missing)
            throw AppException.Forbidden(L.T($"這張表單用到「{Features.NameOf(missing)}」，目前沒有開通，不能提出新的申請。"));

        var result = FormValues.Apply(v.Schema, [], values, null, await FileFinderAsync(values, item.Id, ct), submit, company);
        item.DataJson = Json.Write(result.Data);
        var title = v.Schema.TitleKey is { Length: > 0 } key ? result.Data[key]?.ToString() : null;
        item.Title = string.IsNullOrWhiteSpace(title) ? item.FormVersion.Name : title.Length > 200 ? title[..200] : title;
        item.UpdatedAt = Now;
        if (!submit) return;

        if (v.Binding.Leave is { } leave) await LeaveService.SubmitAsync(db, item, leave, result.Data, company, result.Errors, ct);
        CheckPicked(v, result, null, company);
        ThrowIfInvalid(result);
        // 指定的人就是申請人自己，或已經離職時，也要送主管
        if (company.Managers.Count == 0 && v.Binding.Stages.Values.Any(s => s.Mode != StageMode.Auto && (Approvers.IsManager(s.RoleId) || (s.RoleId == Approvers.Person && Named(s, [], company, me.Id) is null))))
            throw AppException.Invalid(company.Applicant is null ? L.T("你還沒有員工資料，找不到直屬主管。請人資先建立。") : L.T("你的員工資料沒有設定直屬主管，請人資補上後再送出。"));

        item.SubmittedAt ??= Now;
        item.ApplicantRolesJson = Json.Write(me.Roles.Order());
        AddEvent(item, again ? CaseEventType.Resubmitted : CaseEventType.Submitted, null, null, result.Data);
        var runtime = new FlowRuntime(v.Graph, FormEndpoints.PolicyFor(v.Schema, v.Binding));
        runtime.Start(FormValues.ToFlowData(v.Schema, v.Binding, result.Data));
        Record(item, v, runtime, null, company);
        await LeaveService.SettleAsync(db, item, v.Binding.Leave, ct);
    }

    /// <summary>
    /// 主管、部屬關係改過之後，把還在等主管簽的關卡改派給現在的主管。指名給某個人的不動，除非那個人離職了，就交給他的主管。
    /// </summary>
    public async Task ReassignAsync(CancellationToken ct)
    {
        var waiting = await db.Cases.Include(c => c.FormVersion).Include(c => c.Nodes).Where(c => (c.Status == CaseStatus.Running || c.Status == CaseStatus.Stuck)
            && c.Nodes.Any(n => n.State == NodeState.Waiting && n.AssigneeId != null && n.RoleId != Approvers.Applicant)).ToListAsync(ct);
        foreach (var item in waiting)
        {
            var company = await CompanyData.LoadAsync(db, item.ApplicantId, null, clock, ct);
            foreach (var n in item.Nodes.Where(n => n is { State: NodeState.Waiting, AssigneeId: not null, RoleId: not Approvers.Applicant }))
            {
                var boss = Approvers.IsNamed(n.RoleId) ? await SuccessorAsync(n.AssigneeId!, item.ApplicantId, ct) : Approvers.Pick(n.RoleId, company.Managers);
                if (boss is null || boss.UserId == n.AssigneeId) continue;
                (n.AssigneeId, n.AssigneeName) = (boss.UserId, boss.Name);
                await postman.HandOverAsync(item, n, ct);
                item.Version++;
            }
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>這個人離職了，手上的關卡交給誰：往上找第一位還在職、又不是申請人的主管。還在職就是 null。</summary>
    private async Task<Employee?> SuccessorAsync(string userId, string applicantId, CancellationToken ct)
    {
        var e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (e is null || e.Active) return null;
        for (var seen = new HashSet<string> { e.Id }; e?.ManagerId is { } up && seen.Add(up);)
        {
            e = await db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == up, ct);
            if (e is { Active: true } && e.UserId != applicantId) return e;
        }
        return null;
    }

    /// <summary>關卡指名要用到的員工：固定的人，和表單裡已經選好的人。</summary>
    public static IEnumerable<string> PeopleIn(FlowBinding binding, JsonObject data) =>
        binding.Stages.Values.Where(s => Approvers.IsNamed(s.RoleId)).Select(s => PersonOf(s, data)).OfType<string>();

    private static string? PersonOf(StageSetting s, JsonObject data) => s.RoleId switch
    {
        Approvers.Person => s.PersonId,
        Approvers.Field => (data[s.FieldKey ?? ""] as JsonObject)?["id"]?.ToString(),
        _ => null,
    };

    /// <summary>指名的那個人。離職、沒選，或就是申請人自己，都是 null。</summary>
    private static Employee? Named(StageSetting? s, JsonObject data, CompanyData company, string applicantId) =>
        s is not null && company.Person(PersonOf(s, data)) is { Active: true } e && e.UserId != applicantId ? e : null;

    /// <summary>這一關會落到哪個人手上；由角色處理就是 null。指名的人、申請人的主管，或剛好是申請人自己（或他的角色）時不能自己簽，改送主管。</summary>
    public static Employee? HandlerOf(StageSetting? s, JsonObject data, CompanyData company, string applicantId, IReadOnlySet<string> own) =>
        Named(s, data, company, applicantId)
        ?? (Approvers.IsManager(s?.RoleId) || Approvers.IsNamed(s?.RoleId) || own.Contains(s?.RoleId ?? "") ? Approvers.Pick(s?.RoleId, company.Managers) : null);

    private Task<CompanyData> CompanyOfAsync(Case item, Definition v, CancellationToken ct) =>
        CompanyData.LoadAsync(db, item.ApplicantId, null, clock, ct, people: PeopleIn(v.Binding, Json.Read<JsonObject>(item.DataJson)));

    /// <summary>這次填的欄位要決定後面由誰簽：不能選申請人；沒選的話要有主管可以代替。</summary>
    private static void CheckPicked(Definition v, FormResult result, string? nodeId, CompanyData company)
    {
        var fields = FormValues.Fields(v.Schema);
        foreach (var (stage, s) in v.Binding.Stages.Where(x => x.Value is { Mode: not StageMode.Auto, RoleId: Approvers.Field, FieldKey: not null }))
        {
            if (!fields.TryGetValue(s.FieldKey!, out var f) || !f.FilledByStage(nodeId) || result.Errors.ContainsKey(f.Key) || !v.Graph.Nodes.TryGetValue(stage, out var n)) continue;
            if (PersonOf(s, result.Data) is not { } id) { if (company.Managers.Count == 0) result.Errors[f.Key] = L.T($"「{L.T(n.StageName)}」要由這裡選的人處理，請選一個人"); }
            else if (id == company.Applicant?.Id) result.Errors[f.Key] = L.T($"「{L.T(n.StageName)}」要由這裡選的人處理，不能選申請人");
        }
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
        var data = Json.Read<JsonObject>(item.DataJson);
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
            else if (p.State == NodeState.Joining && node.CompletedAt is not null) (node.CompletedAt, node.CompletedBy) = (null, null);
            node.Order = p.Order;
            // 有真的停下來等人的關卡才記角色；自動通過的不算那個角色經手過
            if (p.State == NodeState.Waiting)
            {
                // 剛走到才決定由誰處理；原本就在等的可能已經轉給別人，不能蓋掉
                if (fresh.Contains(nodeId))
                {
                    node.RoleId = setting?.RoleId;
                    var boss = HandlerOf(setting, data, company, item.ApplicantId, own);
                    (node.AssigneeId, node.AssigneeName) = node.RoleId == Approvers.Applicant ? (item.ApplicantId, item.ApplicantName) : (boss?.UserId, boss?.Name);
                }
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
            (ev.Message, ev.ActionType, ev.NotifyTo) = (e.Message, e.ActionType, e.To);
            var at = item.Nodes.First(n => n.NodeId == e.NodeId);
            if (t == CaseEventType.Completed) ev.ActorName = signers.GetValueOrDefault(e.NodeId) ?? me.Name;
            if (t == CaseEventType.Waiting) ev.PersonId = at.AssigneeId;
            if (t is CaseEventType.Waiting or CaseEventType.Completed)
                ev.RoleName = at.AssigneeName is { } who ? Approvers.IsNamed(at.RoleId) ? who : L.Keep(() => L.T($"{who}（{(Approvers.IsManager(at.RoleId) ? L.T("主管") : roles.NameOf(at.RoleId))}）")) : roles.RawName(v.Binding.Stages.GetValueOrDefault(e.NodeId)?.RoleId);
        }

        CloseSigners(item);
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
        var e = new CaseEvent { At = Now, Type = type, NodeId = nodeId, NodeName = nodeName, ActorId = byMe ? me.Id : null, ActorName = byMe ? me.Name : null, DataJson = data is null ? null : Json.Write(data) };
        item.Events.Add(e);
        return e;
    }

    private static void ThrowIfInvalid(FormResult r)
    {
        if (r.Errors.Count > 0) throw AppException.Invalid(L.T($"有 {r.Errors.Count} 個欄位需要修改。"), r.Errors);
    }

    private async Task SaveOrConflictAsync(Case? item, string message, CancellationToken ct)
    {
        if (item is not null)
        {
            await postman.WriteAsync(item, ct);
            item.Version++;
        }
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

    public const int MaxFiles = 5;

    /// <summary>把加簽附上的檔案綁到案件。只能用自己剛上傳、還沒用在別處的。</summary>
    private async Task<string?> TakeFilesAsync(Case item, List<Guid>? ids, CancellationToken ct)
    {
        var wanted = (ids ?? []).Distinct().ToList();
        if (wanted.Count == 0) return null;
        if (wanted.Count > MaxFiles) throw AppException.Invalid(L.T($"最多 {MaxFiles} 個檔案"));
        var files = await db.Files.Where(f => wanted.Contains(f.Id) && f.CaseId == null && f.UploaderId == me.Id).ToListAsync(ct);
        if (files.Count != wanted.Count) throw AppException.Invalid(L.T("找不到附件，請重新上傳。"));
        foreach (var f in files) f.CaseId = item.Id;
        return Json.Write(wanted.Select(id => files.First(f => f.Id == id)).Select(f => new FileRef(f.Id, f.Name, f.Size)));
    }

    private static IEnumerable<Guid> FileIds(JsonObject values) => values.Select(v => v.Value).OfType<JsonArray>()
        .SelectMany(a => a.OfType<JsonObject>()).Select(o => Guid.TryParse(o["id"]?.ToString(), out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty);
}
