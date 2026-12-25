using System.Text.RegularExpressions;
using Bpm.Api.Flow;

namespace Bpm.Api.Forms;

public enum IssueLevel { Error, Warning }

/// <param name="Target">要跳去哪裡修：form、fields、stages。</param>
/// <param name="Ref">元件 id、流程欄位名稱或關卡 id。</param>
public sealed record Issue(IssueLevel Level, string Code, string Message, string Target, string? Ref = null);

/// <summary>發布前檢查。有 Error 就不能發布，Warning 只提醒。</summary>
public static partial class FormChecker
{
    public static List<Issue> Check(FormSchema schema, FlowSnapshot? flow, FlowBinding binding, IReadOnlySet<string> roles)
    {
        var issues = new List<Issue>();
        CheckComponents(schema, issues);
        if (flow is null)
        {
            issues.Add(new(IssueLevel.Error, "no-flow", "還沒有選流程。", "fields"));
            return issues;
        }

        var graph = new FlowGraph(flow);
        var reach = graph.Nodes.Keys.ToDictionary(id => id, graph.ReachableFrom);
        CheckGraph(graph, reach, issues);
        CheckStages(schema, graph, binding, roles, issues);
        CheckFields(schema, graph, reach, binding, issues);
        if (issues.All(i => i.Level != IssueLevel.Error)) CheckDeadEnds(schema, graph, binding, issues);
        return issues;
    }

    private static void CheckComponents(FormSchema schema, List<Issue> issues)
    {
        void Error(FormComponent c, string code, string message) => issues.Add(new(IssueLevel.Error, code, message, "form", c.Id));
        var all = schema.All().ToList();
        var inputs = all.Where(c => ComponentTypes.IsInput(c.Type)).ToList();
        if (inputs.All(c => !c.FilledByStage(null))) issues.Add(new(IssueLevel.Error, "empty-form", "表單沒有任何給申請人填的欄位。", "form"));

        foreach (var c in all.Where(c => !ComponentTypes.IsKnown(c.Type))) Error(c, "unknown-type", $"不認得的元件類型「{c.Type}」。");
        foreach (var g in inputs.GroupBy(c => c.Key).Where(g => g.Count() > 1))
            Error(g.Last(), "duplicate-key", $"欄位代號「{g.Key}」重複了 {g.Count()} 次。");

        var keys = inputs.Select(c => c.Key).ToHashSet();
        foreach (var c in all)
        {
            var name = c.Label.Length > 0 ? c.Label : c.Key;
            if (ComponentTypes.IsInput(c.Type))
            {
                if (!KeyRegex().IsMatch(c.Key)) Error(c, "bad-key", $"「{name}」的欄位代號只能用文字、數字和底線。");
                if (c.Label.Trim().Length == 0) issues.Add(new(IssueLevel.Warning, "no-label", $"「{c.Key}」沒有標籤。", "form", c.Id));
            }
            if (ComponentTypes.Choices.Contains(c.Type)) CheckOptions(c.Options, name, m => Error(c, "bad-options", m));
            if (c.Type == "table")
            {
                if (c.Columns is not { Count: > 0 }) Error(c, "no-columns", $"表格「{name}」沒有欄位。");
                foreach (var g in (c.Columns ?? []).GroupBy(x => x.Key))
                {
                    if (g.Count() > 1 || !KeyRegex().IsMatch(g.Key)) Error(c, "bad-column", $"表格「{name}」的欄位代號「{g.Key}」重複或格式不對。");
                    if (!ComponentTypes.Columns.Contains(g.First().Type)) Error(c, "bad-column", $"表格「{name}」的欄位型別「{g.First().Type}」不支援。");
                    if (g.First().Type == "select") CheckOptions(g.First().Options, $"{name}／{g.First().Label}", m => Error(c, "bad-options", m));
                }
            }
            if (c.Rules is { Format: "custom", Pattern: { Length: > 0 } p } && !IsRegex(p)) Error(c, "bad-pattern", $"「{name}」的格式規則不是正確的正規表示式。");
            if (c.Rules is { Min: { } lo, Max: { } hi } && lo > hi || c.Rules is { MinLength: { } l1, MaxLength: { } l2 } && l1 > l2)
                Error(c, "bad-range", $"「{name}」的最小值大於最大值。");
            foreach (var f in Conditions.Leaves(c.VisibleWhen).Select(l => l.Field).Distinct().Where(f => !keys.Contains(f)))
                Error(c, "bad-visible", $"「{name}」的顯示條件用到不存在的欄位「{f}」。");
            if (c.Props?.SumFrom is { Length: > 0 } from && !all.Any(t => t.Type == "table" && (t.Columns ?? []).Any(x => $"{t.Key}.{x.Key}" == from && ComponentTypes.IsNumber(x.Type))))
                Error(c, "bad-sum", $"「{name}」要加總的表格欄位「{from}」不存在。");
            if (c is { Type: "button", Props: { Action: "custom", SetField: { Length: > 0 } set } } && !keys.Contains(set))
                Error(c, "bad-button", $"按鈕「{name}」要填的欄位「{set}」不存在。");
        }
    }

    private static void CheckOptions(List<FormOption>? options, string name, Action<string> error)
    {
        if (options is not { Count: > 0 }) error($"「{name}」沒有選項。");
        else if (options.Any(o => o.Value.Length == 0)) error($"「{name}」有空白的選項。");
        else if (options.GroupBy(o => o.Value).Any(g => g.Count() > 1)) error($"「{name}」有重複的選項。");
    }

    private static void CheckGraph(FlowGraph graph, Dictionary<string, HashSet<string>> reach, List<Issue> issues)
    {
        var nodes = graph.Snapshot.Nodes;
        var starts = nodes.Count(n => n.Type == NodeType.Start);
        if (starts != 1) issues.Add(new(IssueLevel.Error, "start", $"流程要剛好一個開始節點，現在有 {starts} 個。", "stages"));
        var ends = nodes.Where(n => n.Type == NodeType.End).Select(n => n.Id).ToHashSet();
        if (ends.Count == 0) issues.Add(new(IssueLevel.Error, "no-end", "流程沒有結束節點。", "stages"));

        var fromStart = graph.Start is { } s ? reach[s.Id] : [];
        foreach (var n in nodes)
        {
            if (n.Type != NodeType.End && ends.Count > 0 && !reach[n.Id].Overlaps(ends))
                issues.Add(new(IssueLevel.Error, "no-exit", $"「{n.StageName}」走不到結束。", "stages", n.Id));
            if (n.Type != NodeType.Start && starts == 1 && !fromStart.Contains(n.Id))
                issues.Add(new(IssueLevel.Warning, "unreachable", $"從開始走不到「{n.StageName}」。", "stages", n.Id));
            if (reach[n.Id].Contains(n.Id))
                issues.Add(new(IssueLevel.Warning, "loop", $"「{n.StageName}」在迴圈裡。每一關只會啟動一次，繞回來時不會重跑。", "stages", n.Id));
        }
    }

    private static void CheckStages(FormSchema schema, FlowGraph graph, FlowBinding binding, IReadOnlySet<string> roles, List<Issue> issues)
    {
        var owned = schema.All().Where(c => ComponentTypes.IsInput(c.Type)).SelectMany(c => (c.Stages ?? []).Select(s => (Stage: s, c))).ToLookup(x => x.Stage, x => x.c);
        foreach (var g in owned.Where(g => !graph.Nodes.TryGetValue(g.Key, out var n) || n.Type != NodeType.Stage))
            foreach (var c in g) issues.Add(new(IssueLevel.Error, "bad-stage", $"「{c.Label}」指定的關卡不在這個流程裡。", "form", c.Id));

        foreach (var n in graph.Snapshot.Nodes.Where(n => n.Type == NodeType.Stage))
        {
            var setting = binding.Stages.GetValueOrDefault(n.Id) ?? new();
            if (setting.Mode != StageMode.Auto && string.IsNullOrEmpty(setting.RoleId))
                issues.Add(new(IssueLevel.Error, "no-role", $"「{n.StageName}」需要人處理，但沒有指定負責角色。", "stages", n.Id));
            else if (setting.Mode != StageMode.Auto && !roles.Contains(setting.RoleId!))
                issues.Add(new(IssueLevel.Error, "bad-role", $"「{n.StageName}」的負責角色不存在。", "stages", n.Id));
            if (setting.Mode != StageMode.Manual && owned[n.Id].Any())
                issues.Add(new(IssueLevel.Error, "skipped-fields", $"「{n.StageName}」有欄位要填（{string.Join("、", owned[n.Id].Select(c => c.Label))}），但設定成不一定會停。請改成「一定要處理」。", "stages", n.Id));
            if (setting.Mode == StageMode.Assigned && (n.Rules ?? []).All(r => r.Action?.Type != RuleAction.Assign))
                issues.Add(new(IssueLevel.Warning, "never-assigned", $"「{n.StageName}」設定成有指派才停，但這一關沒有指派規則，等於永遠自動通過。", "stages", n.Id));
        }
    }

    private static void CheckFields(FormSchema schema, FlowGraph graph, Dictionary<string, HashSet<string>> reach, FlowBinding binding, List<Issue> issues)
    {
        var byKey = schema.All().Where(c => ComponentTypes.IsInput(c.Type)).GroupBy(c => c.Key).ToDictionary(g => g.Key, g => g.First());
        foreach (var f in FlowAnalyzer.Analyze(graph.Snapshot).Fields)
        {
            void Add(IssueLevel level, string code, string message) => issues.Add(new(level, code, message, "fields", f.Name));
            if (!binding.FieldMap.TryGetValue(f.Name, out var key) || key.Length == 0)
            {
                Add(IssueLevel.Error, "unmapped", $"流程欄位「{f.Name}」還沒有對應到表單元件。");
                continue;
            }
            if (!byKey.TryGetValue(key, out var c))
            {
                Add(IssueLevel.Error, "missing-component", $"流程欄位「{f.Name}」對應的元件「{key}」已經不存在。");
                continue;
            }
            if (!ComponentTypes.Mappable.Contains(c.Type))
            {
                Add(IssueLevel.Error, "not-mappable", $"「{c.Label}」是一次多個值的元件，不能拿來判斷流程欄位「{f.Name}」。");
                continue;
            }
            if (f.Numeric && !ComponentTypes.IsNumber(c.Type))
                Add(IssueLevel.Warning, "not-number", $"流程用「{f.Name}」比大小，但「{c.Label}」不是數字欄。");

            var possible = Possible(c);
            var missing = f.Numeric || possible is null ? [] : f.Values.Where(v => v.Length > 0 && !possible.Contains(v)).ToList();
            if (missing.Count > 0)
                Add(IssueLevel.Error, "option-mismatch", $"流程用到「{f.Name} = {string.Join("、", missing)}」，但「{c.Label}」沒有這個選項（現有：{string.Join("、", possible!)}）。");

            // 走到某一關要用這個欄位時，得已經有人填過
            if (c.Stages is { Count: > 0 } owners)
                foreach (var use in f.UsedAt.Where(u => !owners.Any(o => o == u || (reach.TryGetValue(o, out var r) && r.Contains(u)))))
                    Add(IssueLevel.Error, "used-before-filled", $"「{graph.Nodes[use].StageName}」要用「{f.Name}」判斷，但負責填的關卡在它之後。");
        }
    }

    /// <summary>把每一關出口用到的欄位值排列組合，找出一種都不成立、會讓流程卡住的情況。</summary>
    private static void CheckDeadEnds(FormSchema schema, FlowGraph graph, FlowBinding binding, List<Issue> issues)
    {
        var byKey = schema.All().Where(c => ComponentTypes.IsInput(c.Type)).ToDictionary(c => c.Key);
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
                    $"「{node.StageName}」可能卡住：{string.Join("、", data.Select(d => $"{d.Key} = {Conditions.Show(d.Value)}"))} 時沒有任何出口成立。", "stages", node.Id));
                break;
            }
        }
    }

    private static List<string> Domain(FormComponent c, FlowField f, string nodeId)
    {
        // 別關填的欄位在這條路上可能沒有人填過，所以要考慮空白
        var filledHere = c.FilledByStage(nodeId) || c.FilledByStage(null);
        var canBeEmpty = c.Type is not ("checkbox" or "switch") && (!c.Required || c.VisibleWhen is not null) && filledHere;
        var values = Possible(c) ?? f.Values;
        if (f.Numeric)
            values = [.. f.Values.Select(Conditions.ToNumber).Where(double.IsFinite).SelectMany(v => new[] { v - 1, v, v + 1 })
                .Where(v => (c.Rules?.Min is not { } lo || v >= (double)lo) && (c.Rules?.Max is not { } hi || v <= (double)hi))
                .Distinct().Select(v => v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture))];
        return canBeEmpty ? [.. values, ""] : values.Count > 0 ? [.. values] : [""];
    }

    private static IEnumerable<List<string>> Combine(List<List<string>> domains) =>
        domains.Aggregate<List<string>, IEnumerable<List<string>>>([[]], (acc, d) => acc.SelectMany(a => d.Select(v => new List<string>(a) { v })));

    private static List<string>? Possible(FormComponent c) => c.Type switch
    {
        "select" or "radio" => [.. (c.Options ?? []).Select(o => o.Value)],
        "checkbox" or "switch" => [c.Props?.TrueValue ?? "是", c.Props?.FalseValue ?? "否"],
        _ => null,
    };

    private static bool IsRegex(string p)
    {
        try { _ = new Regex(p); return true; } catch (ArgumentException) { return false; }
    }

    [GeneratedRegex(@"^[\p{L}_][\p{L}\p{N}_]*$")] private static partial Regex KeyRegex();
}
