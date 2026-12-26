using System.Text.Json.Nodes;
using Bpm.Api.Components;
using Bpm.Api.Data;
using Bpm.Api.Flow;
using Bpm.Api.Forms;

namespace Bpm.Api.Cases;

/// <summary>
/// 整個後端唯一決定「這個人看不看得到某個欄位內容」的地方。看不到的內容在這裡就拿掉，不會送到瀏覽器：
/// 欄位本身、經過、附件，以及會洩漏內容的流程條件和卡住原因。
/// </summary>
public sealed class Redaction
{
    /// <summary>看不到內容的欄位代號。</summary>
    public HashSet<string> Keys { get; } = [];
    private readonly HashSet<string> _ids = [];

    /// <param name="applicant">是不是申請人。申請人要被明確允許才看得到，就算他剛好有別的角色。</param>
    /// <param name="stages">他負責、處理過或被請來加簽的關卡。</param>
    public Redaction(FormSchema schema, bool applicant, IReadOnlySet<string> stages, IReadOnlySet<string> roles)
    {
        bool Denied(FieldReaders? r) => r is not null && !(applicant ? r.Applicant : r.Stages.Any(stages.Contains) || r.Roles.Any(roles.Contains));
        // 自己填的一定看得到
        bool Filled(FormComponent c) => c.Stages is { Count: > 0 } s ? s.Any(stages.Contains) : applicant;
        bool Walk(IEnumerable<FormComponent> list, bool parent)
        {
            var any = false;
            foreach (var c in list)
            {
                var denied = parent || Denied(c.Readers);
                var input = ComponentTypes.IsInput(c.Type);
                var seen = ComponentTypes.IsContainer(c.Type) ? Walk((c.Slots ?? []).SelectMany(s => s), denied) || !denied : !denied || (input && Filled(c));
                if (!seen) { _ids.Add(c.Id); if (input) Keys.Add(c.Key); }
                any |= seen;
            }
            return any;
        }
        Walk(schema.Components, false);
    }

    public static Redaction For(FormSchema schema, Case c, Access access) => new(schema, c.ApplicantId == access.Me.Id,
        c.Nodes.Where(n => access.CanHandle(c.ApplicantId, n) || access.Signs(n) || n.CompletedById == access.Me.Id).Select(n => n.NodeId).ToHashSet(), access.Me.Roles);

    /// <summary>拿掉看不到的欄位。其他欄位的顯示條件如果用到它們，先在這裡判斷完，不把條件送出去。</summary>
    public FormSchema Schema(FormSchema schema, JsonObject data)
    {
        var fields = FormValues.Fields(schema);
        string Get(string key) => fields.TryGetValue(key, out var f) ? FormValues.ToFlowText(f, data[key]) : "";
        List<FormComponent> Keep(IEnumerable<FormComponent> list)
        {
            var kept = new List<FormComponent>();
            foreach (var c in list.Where(c => !_ids.Contains(c.Id)))
            {
                var (known, rest) = Reduce(c.VisibleWhen, Get);
                if (known == false) continue;
                (c.VisibleWhen, c.Readers) = (rest, null);
                c.Slots = c.Slots?.Select(Keep).ToList();
                kept.Add(c);
            }
            return kept;
        }
        var copy = Json.Read<FormSchema>(Json.Write(schema));
        copy.Components = Keep(copy.Components);
        return copy;
    }

    /// <summary>把用到隱藏欄位的部分換成結果，剩下的條件原樣留著。</summary>
    private (bool? Known, ConditionGroup? Remaining) Reduce(ConditionGroup? g, Func<string, string> get)
    {
        if (g is null || (g.Leaves ?? []).Count + (g.Groups ?? []).Count == 0) return (true, null);
        var parts = new List<(bool? Known, ConditionLeaf? Leaf, ConditionGroup? Group)>();
        foreach (var l in g.Leaves ?? []) parts.Add(Keys.Contains(l.Field) ? (Conditions.Evaluate(new("AND", [l], null), get), null, null) : (null, l, null));
        foreach (var x in g.Groups ?? []) { var (known, rest) = Reduce(x, get); parts.Add((known, null, rest)); }
        var decisive = g.Operator != "AND";
        if (parts.Any(p => p.Known == decisive)) return (decisive, null);
        parts.RemoveAll(p => p.Known is not null);
        return parts.Count == 0 ? (!decisive, null) : (null, new(g.Operator, [.. parts.Select(p => p.Leaf).OfType<ConditionLeaf>()], [.. parts.Select(p => p.Group).OfType<ConditionGroup>()]));
    }

    public JsonObject Data(JsonObject data)
    {
        foreach (var k in Keys) data.Remove(k);
        return data;
    }

    /// <summary>附件屬於哪個欄位，就跟著那個欄位的權限。</summary>
    public bool CanSeeFile(JsonObject data, Guid file) =>
        data.Any(x => !Keys.Contains(x.Key) && x.Value is JsonArray list && list.OfType<JsonObject>().Any(o => Guid.TryParse(o["id"]?.ToString(), out var id) && id == file));

    private static readonly ConditionGroup Secret = new("AND", [new("條件", "=", "不公開")], null);
    public static string HiddenReason => L.T("沒有符合的出口。原因和你看不到的欄位有關，請找流程管理員或處理這一關的人。");

    /// <summary>流程條件會寫出「金額 ≥ 50 萬」這類內容，用到隱藏欄位的都遮起來。</summary>
    public FlowView Flow(FlowSnapshot flow, FlowBinding binding)
    {
        var names = binding.FieldMap.Where(m => Keys.Contains(m.Value)).Select(m => m.Key).ToHashSet();
        if (names.Count == 0) return new(flow, [], []);
        bool Uses(ConditionGroup? g) => Conditions.Leaves(g).Any(l => names.Contains(l.Field));
        var messages = flow.Nodes.SelectMany(n => (n.Rules ?? []).Where(r => Uses(r.Condition)).Select(r => (n.Id, r.Action?.Message))).ToHashSet();
        return new(flow with
        {
            Edges = [.. flow.Edges.Select(e => Uses(e.Condition) ? e with { Condition = Secret } : e)],
            Nodes = [.. flow.Nodes.Select(n => n with { Rules = [.. (n.Rules ?? []).Where(r => !Uses(r.Condition))] })],
        }, flow.Edges.Where(e => Uses(e.Condition)).Select(e => e.SourceNodeId).ToHashSet(), messages);
    }

    /// <param name="Secretive">出口條件用到隱藏欄位的關卡，卡住的原因不能照實說。</param>
    /// <param name="Messages">因為隱藏欄位而發的通知，不列出來。</param>
    public sealed record FlowView(FlowSnapshot Flow, HashSet<string> Secretive, HashSet<(string, string?)> Messages)
    {
        public string? Reason(string? nodeId, string? reason) => reason is not null && nodeId is not null && Secretive.Contains(nodeId) ? HiddenReason : L.Show(reason);
    }
}
