using System.Text.Json.Nodes;
using Bpm.Api.Company;
using Bpm.Api.Components;
using Bpm.Api.Data;
using Bpm.Api.Flow;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Cases;

public sealed record SubmitCase(int FormId, JsonObject Values, bool Submit);
public sealed record DraftValues(JsonObject Values, bool Submit);
public sealed record StageValues(JsonObject Values);
public sealed record TransferTo(string? PersonId, string? Reason);
public sealed record AskSigners(List<string>? People, string? Reason, List<Guid>? Files = null);
public sealed record SignerAnswer(bool Agree, string? Comment, List<Guid>? Files = null);
/// <param name="To">退回到哪一關；空的是申請人。</param>
public sealed record ReturnTo(string? To, string? Reason);
public sealed record CaseSummary(int Id, string No, string Title, string FormName, string ApplicantName, CaseStatus Status, string? Outcome, List<string> CurrentStages, DateTime UpdatedAt, DateTime? SubmittedAt);
/// <param name="Count">這個人看得到、符合其他條件的件數。</param>
public sealed record CaseForm(int Id, string Name, string Category, string CategoryName, int Count);
public sealed record CasePage(List<CaseSummary> Items, int Total, int Page, int PageSize, Dictionary<string, int> Counts, List<CaseForm> Forms);
public sealed record Todo(int CaseId, string No, string Title, string FormName, string ApplicantName, string NodeId, string StageName, string RoleName, DateTime Since, TodoKind Kind = TodoKind.Handle);
public enum TodoKind { Handle, Sign, Revise }
public sealed record SignerView(int Id, string UserId, string Name, SignerState State, string Reason, string Comment, string? AskedBy, DateTime? AnsweredAt, bool CanAnswer, List<FileRef> AskFiles, List<FileRef> Files);
/// <summary>歷程裡出現的人。Id 是員工編號。</summary>
public sealed record CasePerson(string Id, string Department, string Title, Guid? PhotoId);
public sealed record StageRef(string NodeId, string Name);
public sealed record CaseNodeView(string NodeId, string Name, NodeState State, string? RoleId, string? RoleName, string? AssigneeId, string? Reason, DateTime ArrivedAt, DateTime? CompletedAt, string? CompletedBy, bool CanHandle, bool CanReopen,
    bool CanManage, bool CanTransfer, List<SignerView> Signers, List<StageRef> ReturnTo);
public sealed record CaseEventView(int Id, DateTime At, CaseEventType Type, string? NodeId, string? NodeName, string? ActorName, string? RoleName, string? Message, int? ActionType, JsonObject? Data, string? ActorId, string? PersonId, List<FileRef> Files);
public sealed record CaseDetail(int Id, string No, string Title, int FormId, string FormName, int FormNumber, string ApplicantName, bool IsMine, CaseStatus Status, string? Outcome,
    DateTime CreatedAt, DateTime? SubmittedAt, DateTime? FinishedAt, JsonObject Data, FormSchema Schema, FlowSnapshot Flow, Dictionary<string, string> StageRoles,
    List<CaseNodeView> Nodes, List<int> TakenEdges, List<CaseEventView> Events, bool CanWithdraw, List<DayPart>? LeaveParts, string? LeaveState, Dictionary<string, CasePerson> People);

public static class CaseEndpoints
{
    public static string No(int id) => $"BPM-{id:00000}";

    public static void MapCases(this IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/cases");

        g.MapGet("/", async (string? q, string? status, bool? mine, int? form, string? category, int? page, BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
        {
            const int size = 20;
            var query = (await Access.LoadAsync(db, me, clock, ct)).VisibleList(db);
            if (mine == true) query = query.Where(c => c.ApplicantId == me.Id);
            if (q?.Trim() is { Length: > 0 } text)
            {
                var like = $"%{text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
                var digits = text.StartsWith("BPM-", StringComparison.OrdinalIgnoreCase) ? text[4..] : text;
                var id = int.TryParse(digits, out var n) ? n : -1;
                query = query.Where(c => c.Id == id || EF.Functions.Like(c.Title, like, "\\") || EF.Functions.Like(c.ApplicantName, like, "\\") || EF.Functions.Like(c.FormVersion.Name, like, "\\"));
            }
            // 件數一次算好：表單清單照其他條件算、不受自己影響，才能直接換另一種單；狀態的件數再套上表單和分類
            var tally = await query.GroupBy(c => new { c.FormId, c.Status }).Select(x => new { x.Key.FormId, x.Key.Status, Count = x.Count() }).ToListAsync(ct);
            var ids = tally.Select(x => x.FormId).Distinct().ToList();
            var names = await db.Forms.AsNoTracking().Where(f => ids.Contains(f.Id)).Select(f => new { f.Id, f.Name, f.Category }).ToListAsync(ct);
            var forms = names.Select(f => new CaseForm(f.Id, f.Name, f.Category, f.Category, tally.Where(x => x.FormId == f.Id).Sum(x => x.Count))).ToList();
            var chosen = names.Where(f => (form is null || f.Id == form) && (category is null || f.Category == category)).Select(f => f.Id).ToHashSet();
            var counts = tally.Where(x => chosen.Contains(x.FormId)).GroupBy(x => x.Status).Select(x => new { x.Key, Count = x.Sum(y => y.Count) }).ToList();
            if (form is not null) query = query.Where(c => c.FormId == form);
            if (category is not null) query = query.Where(c => db.Forms.Any(f => f.Id == c.FormId && f.Category == category));
            var filtered = Enum.TryParse<CaseStatus>(status, ignoreCase: true, out var s);
            if (filtered) query = query.Where(c => c.Status == s);
            var total = counts.Where(c => !filtered || c.Key == s).Sum(c => c.Count);
            var index = Math.Clamp(page ?? 1, 1, 100_000);
            var items = await query.OrderByDescending(c => c.UpdatedAt).ThenByDescending(c => c.Id).Skip((index - 1) * size).Take(size)
                .Select(c => new
                {
                    c.Id, c.Title, FormName = c.FormVersion.Name, c.ApplicantName, c.Status, c.Outcome, c.UpdatedAt, c.SubmittedAt,
                    Stages = c.Nodes.Where(x => x.State == NodeState.Waiting || x.State == NodeState.Stuck).OrderBy(x => x.Order).Select(x => x.Name).ToList(),
                }).ToListAsync(ct);
            return new CasePage([.. items.Select(c => new CaseSummary(c.Id, No(c.Id), L.T(c.Title), L.T(c.FormName), c.ApplicantName, c.Status, L.T(c.Outcome),
                    c.Status is CaseStatus.Running or CaseStatus.Stuck ? [.. c.Stages.Select(s => L.T(s))] : [], c.UpdatedAt, c.SubmittedAt))],
                total, index, size, counts.ToDictionary(c => System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(c.Key.ToString()), c => c.Count),
                [.. forms.OrderBy(f => f.Category.Length == 0).ThenBy(f => f.Category, StringComparer.Ordinal).ThenBy(f => f.Name, StringComparer.Ordinal).Select(f => f with { Name = L.T(f.Name), CategoryName = L.T(f.Category) })]);
        });

        app.MapGet("/api/todos", async (BpmDb db, ICurrentUser me, RoleDirectory roles, TimeProvider clock, CancellationToken ct) =>
        {
            var access = await Access.LoadAsync(db, me, clock, ct);
            var list = await access.Mine(db)
                .Where(n => n.State == NodeState.Waiting && (n.Case.Status == CaseStatus.Running || n.Case.Status == CaseStatus.Stuck))
                .OrderBy(n => n.ArrivedAt).Take(200)
                .Select(n => new { n.CaseId, n.Case.Title, FormName = n.Case.FormVersion.Name, n.Case.ApplicantName, n.NodeId, n.Name, n.RoleId, n.AssigneeId, n.AssigneeName, n.ArrivedAt })
                .ToListAsync(ct);
            var sign = await access.ToSign(db).Where(s => s.CaseNode.State == NodeState.Waiting && (s.CaseNode.Case.Status == CaseStatus.Running || s.CaseNode.Case.Status == CaseStatus.Stuck))
                .OrderBy(s => s.AskedAt).Take(200)
                .Select(s => new { s.CaseId, s.CaseNode.Case.Title, FormName = s.CaseNode.Case.FormVersion.Name, s.CaseNode.Case.ApplicantName, s.CaseNode.NodeId, StageName = s.CaseNode.Name, s.UserId, s.Name, s.AskedAt })
                .ToListAsync(ct);
            var revise = await db.Cases.AsNoTracking().Where(c => c.ApplicantId == me.Id && c.Status == CaseStatus.Returned).OrderBy(c => c.UpdatedAt).Take(200)
                .Select(c => new { c.Id, c.Title, FormName = c.FormVersion.Name, c.ApplicantName, c.UpdatedAt }).ToListAsync(ct);
            return list.Select(n => new Todo(n.CaseId, No(n.CaseId), L.T(n.Title), L.T(n.FormName), n.ApplicantName, n.NodeId, L.T(n.Name),
                n.AssigneeId is not null && n.AssigneeId != me.Id && !me.Roles.Contains(n.RoleId!) ? L.T($"代理{n.AssigneeName}") : roles.NameOf(n.RoleId), n.ArrivedAt))
                .Concat(sign.Select(s => new Todo(s.CaseId, No(s.CaseId), L.T(s.Title), L.T(s.FormName), s.ApplicantName, s.NodeId, L.T(s.StageName), s.UserId == me.Id ? "" : L.T($"代理{s.Name}"), s.AskedAt, TodoKind.Sign)))
                .Concat(revise.Select(c => new Todo(c.Id, No(c.Id), L.T(c.Title), L.T(c.FormName), c.ApplicantName, "", "", "", c.UpdatedAt, TodoKind.Revise)))
                .OrderBy(t => t.Since);
        });

        g.MapPost("/", async (SubmitCase body, CaseService service, CancellationToken ct) =>
        {
            var id = await service.CreateAsync(body.FormId, AppException.Need(body.Values), body.Submit, ct);
            return new { id, no = No(id) };
        });

        g.MapGet("/{id:int}", async (int id, BpmDb db, ICurrentUser me, RoleDirectory roles, IRoleMembers members, TimeProvider clock, CancellationToken ct) =>
        {
            var access = await Access.LoadAsync(db, me, clock, ct);
            var c = await access.Visible(db.Cases.AsNoTracking().AsSplitQuery().Include(x => x.FormVersion).Include(x => x.Nodes).ThenInclude(n => n.Signers).Include(x => x.Events))
                .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound(L.T("這個案件"));
            var v = c.FormVersion;
            var binding = Json.Read<FlowBinding>(v.BindingJson);
            var active = c.Status is CaseStatus.Running or CaseStatus.Stuck;
            var mine = c.ApplicantId == me.Id;
            var leave = await db.LeaveRecords.AsNoTracking().FirstOrDefaultAsync(r => r.CaseId == id, ct);
            // 看不到的內容在這裡就拿掉，不送到瀏覽器
            var data = Json.Read<JsonObject>(c.DataJson);
            var schema = Json.Read<FormSchema>(v.SchemaJson);
            var hide = Redaction.For(schema, c, access);
            var snapshot = Json.Read<FlowSnapshot>(v.FlowJson);
            var graph = new FlowGraph(snapshot);
            var flow = hide.Flow(snapshot, binding);
            var inRole = await members.LoadAsync(ct);
            string Who(string? roleId, string role) => RoleMembersExtensions.Label(inRole.Of(roleId, c.ApplicantId), role);
            var shown = hide.Schema(schema, data);
            static List<FileRef> Files(string? json) => json is null ? [] : Json.Read<List<FileRef>>(json);
            // 以前的紀錄只有名字，從這個案件裡經手過的人找回是誰；同名的分不出來就不猜
            var known = c.Nodes.SelectMany(n => new[] { (Name: n.CompletedBy, Id: n.CompletedById), (Name: n.AssigneeName, Id: n.AssigneeId) }.Concat(n.Signers.Select(s => (Name: (string?)s.Name, Id: (string?)s.UserId))))
                .Append((Name: (string?)c.ApplicantName, Id: (string?)c.ApplicantId)).Where(x => x is { Name: not null, Id: not null }).Distinct().ToLookup(x => x.Name!, x => x.Id!);
            string? Known(string? name) => name is not null && known[name].ToList() is [var only] ? only : null;
            string? Actor(CaseEvent e) => e.ActorId ?? Known(e.ActorName);
            string? Person(CaseEvent e) => e.PersonId ?? (e.Type is CaseEventType.Transferred or CaseEventType.SignerAsked or CaseEventType.SignerCancelled ? Known(e.RoleName) : null);
            var ids = c.Events.SelectMany(e => new[] { Actor(e), Person(e) }).Concat(c.Nodes.SelectMany(n => n.Signers).Select(s => s.UserId)).OfType<string>().Distinct().ToList();
            var people = await db.Employees.AsNoTracking().Where(e => ids.Contains(e.UserId)).ToDictionaryAsync(e => e.UserId, e => new CasePerson(e.Id, e.Department, e.Title, e.PhotoId), ct);
            return new CaseDetail(c.Id, No(c.Id), L.T(c.Title), c.FormId, L.T(v.Name), v.Number, c.ApplicantName, mine, c.Status, L.T(c.Outcome), c.CreatedAt, c.SubmittedAt, c.FinishedAt,
                Translate.Data(schema, hide.Data(data)), Translate.Form(shown), Translate.Flow(flow.Flow),
                binding.Stages.Where(s => s.Value.Mode != StageMode.Auto).ToDictionary(s => s.Key, s => Who(s.Value.RoleId, roles.NameOf(s.Value))),
                [.. c.Nodes.Where(n => n.State != NodeState.Past).OrderBy(n => n.Order).Select(n =>
                {
                    var myRole = active && access.CanHandle(c.ApplicantId, n);
                    var waiting = active && n.State == NodeState.Waiting;
                    var manage = waiting && myRole && n.RoleId != Approvers.Applicant;
                    return new CaseNodeView(n.NodeId, L.T(n.Name), n.State, n.RoleId, n.AssigneeName ?? (n.RoleId is null ? null : Who(n.RoleId, roles.NameOf(n.RoleId))), n.AssigneeId, flow.Reason(n.NodeId, n.Reason), n.ArrivedAt, n.CompletedAt, L.Show(n.CompletedBy),
                        myRole && n.State == NodeState.Waiting && n.Signers.All(s => s.State != SignerState.Asked), myRole && n.State == NodeState.Stuck,
                        manage, manage || (waiting && n.RoleId != Approvers.Applicant && me.IsDesigner() && !mine),
                        // 只列這一輪的，退回重走之前的在經過裡看
                        [.. n.Signers.Where(s => s.State is not (SignerState.Handed or SignerState.Cancelled) && s.AskedAt >= n.ArrivedAt).OrderBy(s => s.Id)
                            .Select(s => new SignerView(s.Id, s.UserId, s.Name, s.State, s.Reason, s.Comment, L.Show(s.AskedBy), s.AnsweredAt, waiting && access.CanSign(c.ApplicantId, s), Files(s.AskFilesJson), Files(s.FilesJson)))],
                        manage ? [.. CaseService.ReturnTargets(c, n, graph, binding).Select(t => new StageRef(t.NodeId, L.T(t.Name)))] : []);
                })],
                Json.Read<List<int>>(c.TakenEdgesJson),
                [.. c.Events.Where(e => e.Type != CaseEventType.Notice || !flow.Messages.Contains((e.NodeId ?? "", e.Message))).OrderBy(e => e.Id).Select(e => new CaseEventView(e.Id, e.At, e.Type, e.NodeId, L.T(e.NodeName), L.Show(e.ActorName), L.Show(e.RoleName), e.Type == CaseEventType.Stuck ? flow.Reason(e.NodeId, e.Message) : L.Show(e.Message), e.ActionType, e.DataJson is null ? null : Translate.Data(schema, hide.Data(Json.Read<JsonObject>(e.DataJson))), Actor(e), Person(e), Files(e.FilesJson)))],
                mine && (active || c.Status == CaseStatus.Returned), leave is null || hide.Keys.Contains(binding.Leave?.PeriodKey ?? "") ? null : Translate.Days(Json.Read<List<DayPart>>(leave.PartsJson)),
                leave?.State switch { LeaveState.Held => "held", LeaveState.Approved => "approved", LeaveState.Cancelled => "cancelled", _ => null }, people);
        });

        g.MapPut("/{id:int}/draft", async (int id, DraftValues body, CaseService service, CancellationToken ct) =>
        {
            await service.SaveDraftAsync(id, AppException.Need(body.Values), body.Submit, ct);
            return new { id, no = No(id) };
        });
        g.MapDelete("/{id:int}/draft", async (int id, CaseService service, CancellationToken ct) => { await service.DeleteDraftAsync(id, ct); return Results.NoContent(); });
        g.MapPost("/{id:int}/nodes/{nodeId}/complete", async (int id, string nodeId, StageValues body, CaseService service, CancellationToken ct) => { await service.CompleteAsync(id, nodeId, AppException.Need(body.Values), ct); return Results.NoContent(); });
        g.MapPost("/{id:int}/nodes/{nodeId}/reopen", async (int id, string nodeId, CaseService service, CancellationToken ct) => { await service.ReopenAsync(id, nodeId, ct); return Results.NoContent(); });
        g.MapPost("/{id:int}/nodes/{nodeId}/transfer", async (int id, string nodeId, TransferTo body, CaseService service, CancellationToken ct) => { await service.TransferAsync(id, nodeId, body.PersonId ?? "", body.Reason ?? "", ct); return Results.NoContent(); });
        g.MapPost("/{id:int}/nodes/{nodeId}/signers", async (int id, string nodeId, AskSigners body, CaseService service, CancellationToken ct) => { await service.AskAsync(id, nodeId, body.People ?? [], body.Reason ?? "", body.Files, ct); return Results.NoContent(); });
        g.MapPost("/{id:int}/nodes/{nodeId}/return", async (int id, string nodeId, ReturnTo body, CaseService service, CancellationToken ct) => { await service.ReturnAsync(id, nodeId, body.To, body.Reason ?? "", ct); return Results.NoContent(); });
        g.MapPost("/{id:int}/signers/{signerId:int}/answer", async (int id, int signerId, SignerAnswer body, CaseService service, CancellationToken ct) => { await service.AnswerAsync(id, signerId, body.Agree, body.Comment, body.Files, ct); return Results.NoContent(); });
        g.MapDelete("/{id:int}/signers/{signerId:int}", async (int id, int signerId, CaseService service, CancellationToken ct) => { await service.CancelAskAsync(id, signerId, ct); return Results.NoContent(); });
        g.MapPost("/{id:int}/withdraw", async (int id, CaseService service, CancellationToken ct) => { await service.WithdrawAsync(id, ct); return Results.NoContent(); });
    }
}
