using System.Text.Json.Nodes;
using Bpm.Api.Cases;
using Bpm.Api.Company;
using Bpm.Api.Data;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Forms;

/// <summary>要算哪一張：已發布的表單、設計中的表單，或某個案件（加上關卡）。三選一。</summary>
public sealed record CalcRequest(int? FormId, int? DraftId, int? CaseId, string? NodeId, JsonObject Values);
public sealed record CalcResponse(Dictionary<string, JsonNode?> Values, Dictionary<string, string> Notes, Dictionary<string, List<DayPart>> Parts);

public static class CalcEndpoints
{
    /// <summary>填表途中即時計算。只回計算欄位和提醒，不存任何東西。</summary>
    public static void MapCalc(this IEndpointRouteBuilder app) => app.MapPost("/api/calc", async (CalcRequest body, BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct) =>
    {
        var (schema, binding, current, applicant) = await SourceAsync(body, db, me, clock, ct);
        var company = await CompanyData.LoadAsync(db, applicant, body.Values, clock, ct, body.CaseId);
        var r = FormValues.Apply(schema, current, body.Values, body.NodeId, _ => null, false, company);
        var notes = r.Notes;
        if (body.NodeId is null) foreach (var (key, text) in LeaveService.Hints(schema, binding.Leave, r.Data, company)) notes[key] = text;
        var calculated = schema.All().Where(c => Calculator.IsCalculated(c) && c.FilledByStage(body.NodeId)).Select(c => c.Key).Distinct();
        return new CalcResponse(calculated.ToDictionary(k => k, k => r.Data[k]?.DeepClone()), notes, r.Parts);
    });

    private static async Task<(FormSchema, FlowBinding, JsonObject, string)> SourceAsync(CalcRequest body, BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct)
    {
        if (body.CaseId is { } caseId)
        {
            var access = await Access.LoadAsync(db, me, clock, ct);
            var c = await access.Visible(db.Cases.AsNoTracking().Include(x => x.FormVersion).Include(x => x.Nodes)).FirstOrDefaultAsync(x => x.Id == caseId, ct) ?? throw AppException.NotFound("這個案件");
            var node = c.Nodes.FirstOrDefault(n => n.NodeId == body.NodeId);
            if (body.NodeId is null ? c.ApplicantId != me.Id || c.Status != CaseStatus.Draft : node is null || !access.CanHandle(c.ApplicantId, node))
                throw AppException.Forbidden("現在不是由你填寫。");
            return (Json.Read<FormSchema>(c.FormVersion.SchemaJson), Json.Read<FlowBinding>(c.FormVersion.BindingJson), body.NodeId is null ? [] : Json.Read<JsonObject>(c.DataJson), c.ApplicantId);
        }
        if (body.DraftId is { } draftId)
        {
            if (!me.IsDesigner()) throw AppException.Forbidden("只有流程管理員可以設計表單。");
            var f = await db.Forms.AsNoTracking().FirstOrDefaultAsync(x => x.Id == draftId, ct) ?? throw AppException.NotFound("這份表單");
            return (Json.Read<FormSchema>(f.SchemaJson), Json.Read<FlowBinding>(f.BindingJson), [], me.Id);
        }
        var v = await (from f in db.Forms.AsNoTracking() join x in db.FormVersions on f.CurrentVersionId equals x.Id where f.Id == body.FormId && !f.Archived select x)
            .FirstOrDefaultAsync(ct) ?? throw AppException.NotFound("可以申請的表單");
        return (Json.Read<FormSchema>(v.SchemaJson), Json.Read<FlowBinding>(v.BindingJson), [], me.Id);
    }
}
