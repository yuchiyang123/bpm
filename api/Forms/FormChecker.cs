using System.Text.RegularExpressions;
using Bpm.Api.Cases;
using Bpm.Api.Company;
using Bpm.Api.Components;
using Bpm.Api.Flow;

namespace Bpm.Api.Forms;

public enum IssueLevel { Error, Warning }

/// <param name="Target">要跳去哪裡修：form、fields、stages。</param>
/// <param name="Ref">元件 id、流程欄位名稱或關卡 id。</param>
public sealed record Issue(IssueLevel Level, string Code, string Message, string Target, string? Ref = null);

/// <summary>發布前檢查。有 Error 就不能發布，Warning 只提醒。</summary>
public static partial class FormChecker
{
    public static List<Issue> Check(FormSchema schema, FlowSnapshot? flow, FlowBinding binding, IReadOnlySet<string> roles, Features? features = null)
    {
        var issues = new List<Issue>();
        CheckComponents(schema, issues);
        foreach (var (f, c) in features?.Missing(schema, binding) ?? [])
            issues.Add(new(IssueLevel.Error, "no-feature", L.T($"{(c is null ? L.T("請假設定") : $"「{(c.Label.Length > 0 ? c.Label : c.Key)}」")}要先開通「{Features.NameOf(f)}」。"), c is null ? "stages" : "form", c?.Id));
        if (flow is null)
        {
            issues.Add(new(IssueLevel.Error, "no-flow", L.T("還沒有選流程。"), "fields"));
            return issues;
        }

        var graph = new FlowGraph(flow);
        var reach = graph.Nodes.Keys.ToDictionary(id => id, graph.ReachableFrom);
        CheckGraph(graph, reach, issues);
        CheckStages(schema, graph, reach, binding, roles, issues);
        CheckFields(schema, graph, reach, binding, issues);
        CheckLeave(schema, graph, binding, issues);
        CheckReaders(schema, graph, binding, roles, issues);
        if (issues.All(i => i.Level != IssueLevel.Error)) CheckDeadEnds(schema, graph, binding, issues);
        return issues;
    }

    private static void CheckComponents(FormSchema schema, List<Issue> issues)
    {
        void Error(FormComponent c, string code, string message) => issues.Add(new(IssueLevel.Error, code, message, "form", c.Id));
        var all = schema.All().ToList();
        var inputs = all.Where(c => ComponentTypes.IsInput(c.Type)).ToList();
        if (inputs.All(c => !c.FilledByStage(null))) issues.Add(new(IssueLevel.Error, "empty-form", L.T("表單沒有任何給申請人填的欄位。"), "form"));

        foreach (var c in all.Where(c => !ComponentTypes.IsKnown(c.Type))) Error(c, "unknown-type", L.T($"不認得的元件類型「{c.Type}」。"));
        foreach (var g in inputs.GroupBy(c => c.Key).Where(g => g.Count() > 1))
            Error(g.Last(), "duplicate-key", L.T($"欄位代號「{g.Key}」重複了 {g.Count()} 次。"));

        var fields = FormValues.Fields(schema);
        var keys = fields.Keys.ToHashSet();
        foreach (var c in Calculator.Cycles(fields)) Error(c, "calc-cycle", L.T($"「{c.Label}」的計算繞回自己，算不出來。"));
        foreach (var c in all)
        {
            var name = c.Label.Length > 0 ? c.Label : c.Key;
            if (ComponentTypes.IsInput(c.Type))
            {
                if (!KeyRegex().IsMatch(c.Key)) Error(c, "bad-key", L.T($"「{name}」的欄位代號只能用文字、數字和底線。"));
                if (c.Label.Trim().Length == 0) issues.Add(new(IssueLevel.Warning, "no-label", L.T($"「{c.Key}」沒有標籤。"), "form", c.Id));
            }
            foreach (var (code, message) in ComponentTypes.Find(c.Type)?.CheckSetup(c, name) ?? []) Error(c, code, message);
            foreach (var (code, message) in Calculator.CheckSetup(c, name, fields)) Error(c, code, message);
            if (c.Rules is { Min: { } lo, Max: { } hi } && lo > hi || c.Rules is { MinLength: { } l1, MaxLength: { } l2 } && l1 > l2)
                Error(c, "bad-range", L.T($"「{name}」的最小值大於最大值。"));
            foreach (var f in Conditions.Leaves(c.VisibleWhen).Select(l => l.Field).Distinct().Where(f => !keys.Contains(f)))
                Error(c, "bad-visible", L.T($"「{name}」的顯示條件用到不存在的欄位「{f}」。"));
            if (c.Props?.BusyDuring is { Length: > 0 } during && fields.GetValueOrDefault(during)?.Type is not ("period" or "daterange"))
                Error(c, "bad-busy", L.T($"「{name}」要對照的期間欄位「{during}」不存在。"));
            if (c is { Type: "button", Props: { Action: "custom", SetField: { Length: > 0 } set } } && !keys.Contains(set))
                Error(c, "bad-button", L.T($"按鈕「{name}」要填的欄位「{set}」不存在。"));
        }
    }

    /// <summary>請假單與銷假單的設定。</summary>
    private static void CheckLeave(FormSchema schema, FlowGraph graph, FlowBinding binding, List<Issue> issues)
    {
        if (binding.Leave is not { } leave) return;
        var fields = FormValues.Fields(schema);
        void Need(string? key, string what, params string[] types)
        {
            if (key is null || !fields.TryGetValue(key, out var f) || !types.Contains(f.Type)) issues.Add(new(IssueLevel.Error, "bad-leave", L.T($"請假設定還沒選{what}。"), "stages"));
            else if (!f.FilledByStage(null) || !f.Required || f.VisibleWhen is not null) issues.Add(new(IssueLevel.Error, "bad-leave", L.T($"「{f.Label}」是請假要用的欄位，要由申請人填、必填，而且一直顯示。"), "form", f.Id));
        }
        if (leave.Action == LeaveAction.Request)
        {
            Need(leave.TypeKey, L.T("假別欄位"), "leavetype");
            Need(leave.PeriodKey, L.T("期間欄位"), "period", "daterange");
            if (leave.ProofKey is { Length: > 0 } proof && (!fields.TryGetValue(proof, out var f) || f.Type != "file" || !f.FilledByStage(null)))
                issues.Add(new(IssueLevel.Error, "bad-leave", L.T("請假設定的證明文件欄位不存在，或不是由申請人上傳。"), "stages"));
        }
        else Need(leave.RecordKey, L.T("要取消的假"), "leaverecord");
        if (leave.ApprovedNodeId is null || !graph.Nodes.TryGetValue(leave.ApprovedNodeId, out var n) || n.Type != NodeType.Stage)
            issues.Add(new(IssueLevel.Error, "bad-leave", L.T("請假設定還沒選「走到哪一關算核准」。"), "stages"));
        else if (binding.Stages.GetValueOrDefault(n.Id) is { Mode: not StageMode.Auto, RoleId: Approvers.Applicant })
            issues.Add(new(IssueLevel.Error, "bad-leave", L.T($"「{n.StageName}」由申請人自己處理，不能當成核准。"), "stages", n.Id));
    }

    /// <summary>設定了「誰看得到」的欄位：設定本身對不對，會不會從別的地方被看出來。</summary>
    private static void CheckReaders(FormSchema schema, FlowGraph graph, FlowBinding binding, IReadOnlySet<string> roles, List<Issue> issues)
    {
        void Add(IssueLevel level, string code, string message, FormComponent c) => issues.Add(new(level, code, message, "form", c.Id));
        static string Name(FormComponent c) => c.Label.Length > 0 ? c.Label : c.Key;
        var limited = schema.All().Where(c => c.Readers is not null).ToList();
        if (limited.Count == 0) return;
        foreach (var c in limited)
        {
            if (c.Readers!.Stages.Any(s => !graph.Nodes.TryGetValue(s, out var n) || n.Type != NodeType.Stage)) Add(IssueLevel.Error, "bad-readers", L.T($"「{Name(c)}」開放給不存在的關卡看，請重新選。"), c);
            if (c.Readers.Roles.Any(r => !roles.Contains(r))) Add(IssueLevel.Error, "bad-readers", L.T($"「{Name(c)}」開放給不存在的角色看，請重新選。"), c);
            if (c.Readers is { Applicant: false, Stages.Count: 0, Roles.Count: 0 }) Add(IssueLevel.Warning, "no-readers", L.T($"「{Name(c)}」除了填的人，沒有人看得到內容。"), c);
        }

        var fields = FormValues.Fields(schema);
        var stages = graph.Snapshot.Nodes.Where(n => n.Type == NodeType.Stage).Select(n => n.Id).ToList();
        // 每一種看的人各算一次他看不到什麼，再看有沒有從別的欄位漏出去
        var viewers = stages.Select(s => (Stage: (string?)s, Hidden: new Redaction(schema, binding.Stages.GetValueOrDefault(s)?.RoleId == Approvers.Applicant, new HashSet<string> { s }, binding.Stages.GetValueOrDefault(s)?.RoleId is { } r ? new HashSet<string> { r } : []).Keys))
            .Prepend((null, new Redaction(schema, true, new HashSet<string>(), new HashSet<string>()).Keys)).ToList();
        if (schema.TitleKey is { Length: > 0 } title && fields.TryGetValue(title, out var t) && viewers.Any(v => v.Hidden.Contains(title)))
            Add(IssueLevel.Error, "title-leak", L.T($"「{Name(t)}」是案件標題，列表上每個人都看得到，不能限制誰看。請換一個欄位當標題。"), t);
        foreach (var c in fields.Values)
        {
            if (Calculator.IsCalculated(c) && Calculator.Uses(c).Where(fields.ContainsKey).FirstOrDefault(k => viewers.Any(v => v.Hidden.Contains(k) && !v.Hidden.Contains(c.Key))) is { } from)
                Add(IssueLevel.Warning, "calc-leak", L.T($"「{Name(c)}」是用「{Name(fields[from])}」算出來的，看不到「{Name(fields[from])}」的人還是能從這裡推回去。"), c);
            if (c.Props?.SumFrom is { Length: > 0 } sum && viewers.Any(v => c.FilledByStage(v.Stage) && v.Hidden.Contains(sum.Split('.')[0])))
                Add(IssueLevel.Error, "sum-hidden", L.T($"負責「{Name(c)}」的人看不到它要加總的表格，請讓他看得到。"), c);
            if (Conditions.Leaves(c.VisibleWhen).Select(l => l.Field).Where(fields.ContainsKey).FirstOrDefault(k => viewers.Any(v => v.Hidden.Contains(k) && !v.Hidden.Contains(c.Key))) is { } when)
                Add(IssueLevel.Warning, "show-leak", L.T($"「{Name(c)}」會依「{Name(fields[when])}」決定要不要出現，看不到「{Name(fields[when])}」的人可以從這裡猜到。"), c);
        }
    }

    /// <summary>只看流程圖本身，畫流程的時候用。</summary>
    public static List<Issue> CheckFlow(FlowSnapshot flow)
    {
        var issues = new List<Issue>();
        var graph = new FlowGraph(flow);
        CheckGraph(graph, graph.Nodes.Keys.ToDictionary(id => id, graph.ReachableFrom), issues);
        foreach (var n in flow.Nodes)
        {
            void Add(IssueLevel level, string code, string message) => issues.Add(new(level, code, message, "stages", n.Id));
            if (n.StageName.Trim().Length == 0) Add(IssueLevel.Error, "no-name", L.T("有關卡還沒取名。"));
            var outgoing = graph.Outgoing(n.Id).Select(graph.Edge).ToList();
            var conditions = outgoing.Select(e => e.Condition).Concat((n.Rules ?? []).Select(r => r.Condition)).SelectMany(Conditions.Leaves).ToList();
            if (conditions.Any(l => l.Field.Trim().Length == 0)) Add(IssueLevel.Error, "no-field", L.T($"「{n.StageName}」有條件還沒選欄位。"));
            foreach (var l in conditions.Where(l => Conditions.IsNumericOp(l.Op) && (l.Value.Trim().Length == 0 || !double.IsFinite(Conditions.ToNumber(l.Value)))))
                Add(IssueLevel.Error, "not-a-number", L.T($"「{n.StageName}」的條件用「{l.Field}」比大小，後面要填數字。"));
            if (outgoing.Count > 1 && outgoing.Any(e => e.Condition is null) && outgoing.Any(e => e.Condition is not null))
                Add(IssueLevel.Warning, "always-taken", L.T($"「{n.StageName}」有一條沒有條件的出口，不管其他條件成不成立都會走。"));
        }
        foreach (var g in flow.Nodes.Where(n => n.Type == NodeType.Stage && n.StageName.Trim().Length > 0).GroupBy(n => n.StageName.Trim()).Where(g => g.Count() > 1))
            issues.Add(new(IssueLevel.Warning, "same-name", L.T($"有 {g.Count()} 關都叫「{g.Key}」，之後會分不清楚。"), "stages", g.Last().Id));
        return issues;
    }

    private static void CheckGraph(FlowGraph graph, Dictionary<string, HashSet<string>> reach, List<Issue> issues)
    {
        var nodes = graph.Snapshot.Nodes;
        var starts = nodes.Count(n => n.Type == NodeType.Start);
        if (starts != 1) issues.Add(new(IssueLevel.Error, "start", L.T($"流程要剛好一個開始節點，現在有 {starts} 個。"), "stages"));
        var ends = nodes.Where(n => n.Type == NodeType.End).Select(n => n.Id).ToHashSet();
        if (ends.Count == 0) issues.Add(new(IssueLevel.Error, "no-end", L.T("流程沒有結束節點。"), "stages"));

        var fromStart = graph.Start is { } s ? reach[s.Id] : [];
        foreach (var n in nodes)
        {
            if (n.Type != NodeType.End && ends.Count > 0 && !reach[n.Id].Overlaps(ends))
                issues.Add(new(IssueLevel.Error, "no-exit", L.T($"「{n.StageName}」走不到結束。"), "stages", n.Id));
            if (n.Type != NodeType.Start && starts == 1 && !fromStart.Contains(n.Id))
                issues.Add(new(IssueLevel.Warning, "unreachable", L.T($"從開始走不到「{n.StageName}」。"), "stages", n.Id));
        }
    }

    private static void CheckStages(FormSchema schema, FlowGraph graph, Dictionary<string, HashSet<string>> reach, FlowBinding binding, IReadOnlySet<string> roles, List<Issue> issues)
    {
        var fields = FormValues.Fields(schema);
        // 這一關由某個員工欄位選的人處理：那個欄位要在走到這一關之前就填好
        void CheckPicked(FlowNode n, string? key)
        {
            if (string.IsNullOrEmpty(key)) { issues.Add(new(IssueLevel.Error, "no-person", L.T($"「{n.StageName}」還沒選要看哪個員工欄位。"), "stages", n.Id)); return; }
            if (!fields.TryGetValue(key, out var f) || f.Type != "employee") { issues.Add(new(IssueLevel.Error, "no-person", L.T($"「{n.StageName}」要看的員工欄位不在表單裡，請重新選。"), "stages", n.Id)); return; }
            var name = f.Label.Length > 0 ? f.Label : f.Key;
            if (!f.FilledByStage(null) && !(f.Stages ?? []).Any(s => s != n.Id && reach.TryGetValue(s, out var after) && after.Contains(n.Id)))
                issues.Add(new(IssueLevel.Error, "no-person", L.T($"走到「{n.StageName}」時，「{name}」還沒有人填，不知道要給誰處理。"), "stages", n.Id));
            else if (!f.Required || f.VisibleWhen is not null)
                issues.Add(new(IssueLevel.Warning, "maybe-person", L.T($"「{name}」可能沒填，那時「{n.StageName}」會改由申請人的直屬主管處理。"), "stages", n.Id));
            if (f.Readers is not null)
                issues.Add(new(IssueLevel.Warning, "person-leak", L.T($"「{name}」有限制誰看得到，但輪到「{n.StageName}」時，看得到案件的人都會知道選了誰。"), "stages", n.Id));
        }

        // 只看自動通過的關卡：能繞回自己，就是整圈都沒有人處理
        var auto = graph.Snapshot.Nodes.Where(n => n.Type == NodeType.Stage && binding.Stages.GetValueOrDefault(n.Id) is null or { Mode: StageMode.Auto }).ToDictionary(n => n.Id);
        var circle = new FlowGraph(graph.Snapshot with { Nodes = [.. auto.Values] });
        foreach (var n in auto.Values.Where(n => circle.ReachableFrom(n.Id).Contains(n.Id)))
            issues.Add(new(IssueLevel.Warning, "loop", L.T($"「{n.StageName}」在迴圈裡，而且整圈都自動通過。繞回來時案件會卡住，至少要有一關有人處理。"), "stages", n.Id));

        // 每個迴圈裡，至少要有一關會重新填「往哪走」的欄位
        var seen = new HashSet<string>();
        foreach (var n in graph.Snapshot.Nodes.Where(n => !circle.ReachableFrom(n.Id).Contains(n.Id) && graph.ReachableFrom(n.Id).Contains(n.Id) && !seen.Contains(n.Id)))
        {
            var loop = graph.ReachableFrom(n.Id).Where(id => graph.ReachableFrom(id).Contains(n.Id)).ToHashSet();
            seen.UnionWith(loop);
            var decides = loop.SelectMany(graph.Outgoing).SelectMany(i => Conditions.Leaves(graph.Edge(i).Condition)).Select(l => binding.FieldMap.GetValueOrDefault(l.Field)).OfType<string>();
            if (!decides.Any(k => fields.TryGetValue(k, out var c) && (c.Stages ?? []).Any(loop.Contains)))
                issues.Add(new(IssueLevel.Warning, "endless", L.T($"「{n.StageName}」在迴圈裡，但繞回來的路上沒有人會重新填決定往哪走的欄位，會一直走同一條路。"), "stages", n.Id));
        }

        var owned = schema.All().Where(c => ComponentTypes.IsInput(c.Type)).SelectMany(c => (c.Stages ?? []).Select(s => (Stage: s, c))).ToLookup(x => x.Stage, x => x.c);
        foreach (var g in owned.Where(g => !graph.Nodes.TryGetValue(g.Key, out var n) || n.Type != NodeType.Stage))
            foreach (var c in g) issues.Add(new(IssueLevel.Error, "bad-stage", L.T($"「{c.Label}」指定的關卡不在這個流程裡。"), "form", c.Id));

        foreach (var n in graph.Snapshot.Nodes.Where(n => n.Type == NodeType.Stage))
        {
            var setting = binding.Stages.GetValueOrDefault(n.Id) ?? new();
            if (setting.Mode != StageMode.Auto && string.IsNullOrEmpty(setting.RoleId))
                issues.Add(new(IssueLevel.Error, "no-role", L.T($"「{n.StageName}」需要人處理，但沒有指定負責角色。"), "stages", n.Id));
            else if (setting.Mode != StageMode.Auto && !roles.Contains(setting.RoleId!) && Approvers.All.All(a => a.Id != setting.RoleId))
                issues.Add(new(IssueLevel.Error, "bad-role", L.T($"「{n.StageName}」的負責角色不存在。"), "stages", n.Id));
            else if (setting is { Mode: not StageMode.Auto, RoleId: Approvers.Person } && string.IsNullOrEmpty(setting.PersonId))
                issues.Add(new(IssueLevel.Error, "no-person", L.T($"「{n.StageName}」還沒選要由哪個人處理。"), "stages", n.Id));
            else if (setting is { Mode: not StageMode.Auto, RoleId: Approvers.Field })
                CheckPicked(n, setting.FieldKey);
            if (setting.Mode != StageMode.Manual && owned[n.Id].Any())
                issues.Add(new(IssueLevel.Error, "skipped-fields", L.T($"「{n.StageName}」有欄位要填（{string.Join(L.T("、"), owned[n.Id].Select(c => c.Label))}），但設定成不一定會停。請改成「一定要處理」。"), "stages", n.Id));
            if (setting.Mode == StageMode.Assigned && (n.Rules ?? []).All(r => r.Action?.Type != RuleAction.Assign))
                issues.Add(new(IssueLevel.Warning, "never-assigned", L.T($"「{n.StageName}」設定成有指派才停，但這一關沒有指派規則，等於永遠自動通過。"), "stages", n.Id));
        }
    }

    private static void CheckFields(FormSchema schema, FlowGraph graph, Dictionary<string, HashSet<string>> reach, FlowBinding binding, List<Issue> issues)
    {
        var byKey = FormValues.Fields(schema);
        foreach (var f in FlowAnalyzer.Analyze(graph.Snapshot).Fields)
        {
            void Add(IssueLevel level, string code, string message) => issues.Add(new(level, code, message, "fields", f.Name));
            if (!binding.FieldMap.TryGetValue(f.Name, out var key) || key.Length == 0)
            {
                Add(IssueLevel.Error, "unmapped", L.T($"流程欄位「{f.Name}」還沒有對應到表單元件。"));
                continue;
            }
            if (!byKey.TryGetValue(key, out var c))
            {
                Add(IssueLevel.Error, "missing-component", L.T($"流程欄位「{f.Name}」對應的元件「{key}」已經不存在。"));
                continue;
            }
            if (!ComponentTypes.IsMappable(c.Type))
            {
                Add(IssueLevel.Error, "not-mappable", L.T($"「{c.Label}」是一次多個值的元件，不能拿來判斷流程欄位「{f.Name}」。"));
                continue;
            }
            if (f.Numeric && !ComponentTypes.IsNumber(c.Type))
                Add(IssueLevel.Warning, "not-number", L.T($"流程用「{f.Name}」比大小，但「{c.Label}」不是數字欄。"));

            var possible = ComponentTypes.Of(c).Possible(c);
            var missing = f.Numeric || possible is null ? [] : f.Values.Where(v => v.Length > 0 && !possible.Contains(v)).ToList();
            if (missing.Count > 0)
                Add(IssueLevel.Error, "option-mismatch", L.T($"流程用到「{f.Name} = {string.Join(L.T("、"), missing)}」，但「{c.Label}」沒有這個選項（現有：{string.Join(L.T("、"), possible!)}）。"));

            // 走到某一關要用這個欄位時，得已經有人填過
            if (c.Stages is { Count: > 0 } owners)
                foreach (var use in f.UsedAt.Where(u => !owners.Any(o => o == u || (reach.TryGetValue(o, out var r) && r.Contains(u)))))
                    Add(IssueLevel.Error, "used-before-filled", L.T($"「{graph.Nodes[use].StageName}」要用「{f.Name}」判斷，但負責填的關卡在它之後。"));
        }
    }

    /// <summary>把每一關出口用到的欄位值排列組合，找出一種都不成立、會讓流程卡住的情況。</summary>
    private static void CheckDeadEnds(FormSchema schema, FlowGraph graph, FlowBinding binding, List<Issue> issues)
    {
        var byKey = FormValues.Fields(schema);
        var numbers = FlowAnalyzer.Analyze(graph.Snapshot).Fields.ToDictionary(f => f.Name);
        foreach (var node in graph.Snapshot.Nodes.Where(n => n.Type != NodeType.End))
        {
            var edges = graph.Outgoing(node.Id).Select(graph.Edge).ToList();
            if (edges.Any(e => e.Condition is null)) continue;
            var fields = edges.SelectMany(e => Conditions.Leaves(e.Condition)).Select(l => l.Field).Distinct().ToList();
            var domains = fields.Select(f => Domain(byKey[binding.FieldMap[f]], numbers[f], node.Id)).ToList();
            if (domains.Aggregate(1L, (n, d) => Math.Min(n * d.Count, 100_000)) > 20_000) continue;

            foreach (var combo in Combine(domains))
            {
                var data = fields.Zip(combo).ToDictionary(x => x.First, x => x.Second);
                if (edges.Any(e => Conditions.Evaluate(e.Condition, f => data[f]))) continue;
                issues.Add(new(IssueLevel.Warning, "may-stick",
                    L.T($"「{node.StageName}」可能卡住：{string.Join(L.T("、"), data.Select(d => $"{d.Key} = {Conditions.Show(d.Value)}"))} 時沒有任何出口成立。"), "stages", node.Id));
                break;
            }
        }
    }

    private static List<string> Domain(FormComponent c, FlowField f, string nodeId)
    {
        // 別關填的欄位在這條路上可能沒有人填過，所以要考慮空白
        var filledHere = c.FilledByStage(nodeId) || c.FilledByStage(null);
        var canBeEmpty = c.Type is not ("checkbox" or "switch") && (!c.Required || c.VisibleWhen is not null) && filledHere;
        var values = ComponentTypes.Of(c).Possible(c) ?? f.Values;
        if (f.Numeric)
            values = [.. f.Values.Select(Conditions.ToNumber).Where(double.IsFinite).SelectMany(v => new[] { v - 1, v, v + 1 })
                .Where(v => (c.Rules?.Min is not { } lo || v >= (double)lo) && (c.Rules?.Max is not { } hi || v <= (double)hi))
                .Distinct().Select(v => v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture))];
        return canBeEmpty ? [.. values, ""] : values.Count > 0 ? [.. values] : [""];
    }

    private static IEnumerable<List<string>> Combine(List<List<string>> domains) =>
        domains.Aggregate<List<string>, IEnumerable<List<string>>>([[]], (acc, d) => acc.SelectMany(a => d.Select(v => new List<string>(a) { v })));

    public static bool IsKey(string s) => KeyRegex().IsMatch(s);

    [GeneratedRegex(@"^[\p{L}_][\p{L}\p{N}_]*$")] private static partial Regex KeyRegex();
}
