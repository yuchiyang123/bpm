using System.Text.Json.Nodes;
using Bpm.Api.Cases;
using Bpm.Api.Company;
using Bpm.Api.Components;
using Bpm.Api.Data;
using Bpm.Api.Flow;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Forms;

/// <summary>要算哪一張：已發布的表單、設計中的表單，或某個案件（加上關卡）。三選一。</summary>
public sealed record CalcRequest(int? FormId, int? DraftId, int? CaseId, string? NodeId, JsonObject Values);
public sealed record CalcResponse(Dictionary<string, JsonNode?> Values, Dictionary<string, string> Notes, Dictionary<string, List<DayPart>> Parts);

/// <param name="Nodes">會走到的關卡，照順序。</param>
/// <param name="Handlers">整張流程裡要人處理的每一關，不只會走到的。</param>
/// <param name="Until">推算到哪一關為止；空的代表走得到結束。</param>
/// <param name="Next">推算停住的時候，接下來可能是哪幾關。</param>
/// <param name="People">以登入帳號查部門、工號、頭像。</param>
public sealed record RoutePlan(FlowSnapshot Flow, List<string> Nodes, List<int> Edges, Dictionary<string, RouteHandler> Handlers, string? Until, List<string> Next, Dictionary<string, CasePerson> People);
/// <param name="Label">寫在流程圖上的一行字。</param>
/// <param name="Role">人是照什麼找來的；指名給某個人時是空的。</param>
public sealed record RouteHandler(string Label, string Role, List<RefItem> People);

public static class CalcEndpoints
{
    /// <summary>填表途中即時計算。只回計算欄位和提醒，不存任何東西。</summary>
    public static void MapCalc(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/route", RouteAsync);
        app.MapPost("/api/calc", async (CalcRequest body, BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
    {
        AppException.Need(body.Values);
        var (schema, binding, current, applicant, _) = await SourceAsync(body, db, me, clock, ct);
        var company = await CompanyData.LoadAsync(db, applicant, body.Values, clock, ct, body.CaseId);
        var r = FormValues.Apply(schema, current, body.Values, body.NodeId, _ => null, false, company);
        var notes = r.Notes;
        if (body.NodeId is null) foreach (var (key, text) in LeaveService.Hints(schema, binding.Leave, r.Data, company)) notes[key] = text;
        var calculated = schema.All().Where(c => Calculator.IsCalculated(c) && c.FilledByStage(body.NodeId)).Select(c => c.Key).Distinct();
        return new CalcResponse(calculated.ToDictionary(k => k, k => r.Data[k]?.DeepClone()), notes, r.Parts.ToDictionary(p => p.Key, p => Translate.Days(p.Value)));
        });
    }

    /// <summary>還沒送出之前，照現在填的內容推算會走哪些關卡、每一關由誰處理。簽核的人要選的一律當作核准。</summary>
    private static async Task<RoutePlan> RouteAsync(CalcRequest body, BpmDb db, ICurrentUser me, RoleDirectory roles, IRoleMembers members, TimeProvider clock, CancellationToken ct)
    {
        AppException.Need(body.Values);
        if (body.NodeId is not null) throw AppException.Invalid(L.T("只有申請人填的內容可以推算流程。"));
        var (schema, binding, _, applicant, flowJson) = await SourceAsync(body, db, me, clock, ct);
        var flow = flowJson is null ? throw AppException.Invalid(L.T("還沒有選流程。")) : Json.Read<FlowSnapshot>(flowJson);
        var company = await CompanyData.LoadAsync(db, applicant, body.Values, clock, ct, body.CaseId, people: CaseService.PeopleIn(binding, []));
        var data = FormValues.Apply(schema, [], body.Values, null, _ => null, false, company).Data;
        var values = (JsonObject)body.Values.DeepClone();
        foreach (var c in FormValues.Fields(schema).Values.Where(c => !c.FilledByStage(null)))
        {
            values.Remove(c.Key);
            if (c.Type is "radio" or "select" && c.Options is { Count: > 0 } o) values[c.Key] = (o.FirstOrDefault(x => Approving.Any(x.Value.Contains)) ?? o[0]).Value;
        }
        var run = FormEndpoints.Simulate(schema, binding, flow, values, roles, company);
        var inRole = await members.LoadAsync(ct);
        var who = flow.Nodes.Where(n => n.Type == 1 && binding.Stages.GetValueOrDefault(n.Id) is { Mode: not StageMode.Auto }).ToDictionary(n => n.Id, n =>
        {
            var setting = binding.Stages[n.Id];
            var role = roles.NameOf(setting);
            if (setting.RoleId == Approvers.Applicant) return new RouteHandler(me.Name, "", [new(me.Id, me.Name)]);
            // 表單裡還沒選人時先不猜；真的沒選才會改送主管
            var e = setting.RoleId == Approvers.Field && CaseService.PeopleIn(binding, data).All(id => company.Person(id) is null) ? null : CaseService.HandlerOf(setting, data, company, applicant, me.Roles);
            if (e is null) { var all = inRole.Of(setting.RoleId, applicant); return new(RoleMembersExtensions.Label(all, role), role, all); }
            if (Approvers.IsNamed(setting.RoleId)) role = "";
            return new(RoleMembersExtensions.Label([new(e.UserId, e.Name)], role), role, [new(e.UserId, e.Name)]);
        });
        var next = Upcoming(flow, run.Steps.Where(s => s.State == NodeState.Stuck).Select(s => s.NodeId), who.ContainsKey, [.. run.Steps.Select(s => s.NodeId)]);
        var users = who.Values.SelectMany(h => h.People).Select(p => p.Id).Distinct().ToList();
        var people = await db.Employees.AsNoTracking().Where(x => users.Contains(x.UserId)).ToDictionaryAsync(x => x.UserId, x => new CasePerson(x.Id, x.Department, x.Title, x.PhotoId), ct);
        var shown = new Redaction(schema, true, new HashSet<string>(), me.Roles).Flow(flow, binding).Flow;
        return new(Translate.Flow(shown), [.. run.Steps.Select(s => s.NodeId)], run.Edges, who, run.Status == FlowStatus.Stuck ? L.T(run.Steps.LastOrDefault(s => s.State != NodeState.Done)?.Name) : null, next, people);
    }

    /// <summary>從停住的地方順著線往下，各找到第一個要人處理的關卡；中間自動通過的跳過。</summary>
    private static List<string> Upcoming(FlowSnapshot flow, IEnumerable<string> from, Func<string, bool> handled, HashSet<string> passed)
    {
        var (found, queue, seen) = (new List<string>(), new Queue<string>(from), new HashSet<string>(passed));
        while (queue.TryDequeue(out var at))
            foreach (var to in flow.Edges.Where(e => e.SourceNodeId == at).Select(e => e.TargetNodeId).Where(seen.Add))
                if (handled(to)) found.Add(to); else queue.Enqueue(to);
        return found;
    }

    private static readonly string[] Approving = ["核准", "同意", "通過"];

    private static async Task<(FormSchema, FlowBinding, JsonObject, string, string?)> SourceAsync(CalcRequest body, BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct)
    {
        if (body.CaseId is { } caseId)
        {
            var access = await Access.LoadAsync(db, me, clock, ct);
            var c = await access.Visible(db.Cases.AsNoTracking().Include(x => x.FormVersion).Include(x => x.Nodes)).FirstOrDefaultAsync(x => x.Id == caseId, ct) ?? throw AppException.NotFound(L.T("這個案件"));
            var node = c.Nodes.FirstOrDefault(n => n.NodeId == body.NodeId);
            if (body.NodeId is null ? c.ApplicantId != me.Id || c.Status is not (CaseStatus.Draft or CaseStatus.Returned) : node is null || !access.CanHandle(c.ApplicantId, node))
                throw AppException.Forbidden(L.T("現在不是由你填寫。"));
            return (Json.Read<FormSchema>(c.FormVersion.SchemaJson), Json.Read<FlowBinding>(c.FormVersion.BindingJson), body.NodeId is null ? [] : Json.Read<JsonObject>(c.DataJson), c.ApplicantId, c.FormVersion.FlowJson);
        }
        if (body.DraftId is { } draftId)
        {
            if (!me.IsDesigner()) throw AppException.Forbidden(L.T("只有流程管理員可以設計表單。"));
            var f = await db.Forms.AsNoTracking().FirstOrDefaultAsync(x => x.Id == draftId, ct) ?? throw AppException.NotFound(L.T("這份表單"));
            return (Json.Read<FormSchema>(f.SchemaJson), Json.Read<FlowBinding>(f.BindingJson), [], me.Id, f.FlowJson);
        }
        var v = await FormEndpoints.PublishedAsync(db, body.FormId ?? 0, await Access.LoadAsync(db, me, clock, ct), ct);
        return (Json.Read<FormSchema>(v.SchemaJson), Json.Read<FlowBinding>(v.BindingJson), [], me.Id, v.FlowJson);
    }
}
