namespace Bpm.Api.Flow;

/// <summary>流程條件裡用到的一個欄位。</summary>
public sealed record FlowField(string Name, bool Numeric, List<string> Values, List<string> UsedAt, string Suggested, List<string> SuggestedOptions, List<string> SuggestedStages);

public sealed record FlowStage(string Id, string Name, int Type, StageMode SuggestedMode, List<string> Fields, List<string> Messages);

public sealed record FlowAnalysis(List<FlowField> Fields, List<FlowStage> Stages);

/// <summary>從流程圖推測表單需要的欄位、由誰填、每一關要不要停。都只是建議，使用者可以改。</summary>
public static class FlowAnalyzer
{
    private static readonly string[] ResultSuffixes = ["審查結果", "調查結果", "結果", "決議", "意見"];
    private static readonly string[] CheckWords = ["檢查", "評級", "查核", "審查", "審核", "覆核", "稽核"];

    private static readonly Dictionary<string, string> Opposites = new()
    {
        ["是"] = "否", ["否"] = "是", ["核准"] = "駁回", ["駁回"] = "核准", ["同意"] = "不同意", ["不同意"] = "同意",
        ["通過"] = "退回", ["退回"] = "通過", ["否決"] = "通過", ["拒絕"] = "通過", ["成功"] = "失敗", ["失敗"] = "成功",
        ["有"] = "無", ["無"] = "有", ["true"] = "false", ["false"] = "true", ["Y"] = "N", ["N"] = "Y",
    };

    public static FlowAnalysis Analyze(FlowSnapshot flow)
    {
        var graph = new FlowGraph(flow);
        var uses = new List<(ConditionLeaf Leaf, string NodeId, bool OnEdge)>();
        foreach (var e in flow.Edges) uses.AddRange(Conditions.Leaves(e.Condition).Select(l => (l, e.SourceNodeId, true)));
        foreach (var n in flow.Nodes)
            foreach (var r in n.Rules ?? [])
                uses.AddRange(Conditions.Leaves(r.Condition).Select(l => (l, n.Id, false)));

        var reach = graph.Nodes.Keys.ToDictionary(id => id, graph.ReachableFrom);
        var fields = uses.GroupBy(u => u.Leaf.Field).Select(g =>
        {
            var numeric = g.Any(u => Conditions.IsNumericOp(u.Leaf.Op));
            var values = g.Select(u => u.Leaf.Value).Distinct().ToList();
            if (numeric) values = [.. values.OrderBy(Conditions.ToNumber)];
            var onEdges = g.Where(u => u.OnEdge).Select(u => u.NodeId).Distinct().ToList();
            var everywhere = g.Select(u => u.NodeId).Distinct().ToList();
            return new FlowField(g.Key, numeric, values, everywhere,
                numeric ? "currency-or-number" : values.Count > 4 ? "select" : "radio",
                numeric ? [] : SuggestOptions(values),
                SuggestOwners(g.Key, onEdges, everywhere, graph, reach));
        }).ToList();

        var stages = flow.Nodes.Select(n =>
        {
            var own = fields.Where(f => f.SuggestedStages.Contains(n.Id)).Select(f => f.Name).ToList();
            var assigns = (n.Rules ?? []).Any(r => r.Action?.Type == RuleAction.Assign);
            var mode = own.Count > 0 ? StageMode.Manual : assigns ? StageMode.Assigned : StageMode.Auto;
            return new FlowStage(n.Id, n.StageName, n.Type, mode, own,
                [.. (n.Rules ?? []).Select(r => r.Action?.Message).OfType<string>()]);
        }).ToList();
        return new(fields, stages);
    }

    private static List<string> SuggestOptions(List<string> values)
    {
        var options = values.Where(v => v.Length > 0).ToList();
        if (options.Count == 1) options.Add(Opposites.GetValueOrDefault(options[0], "其他"));
        // 正面的選項排前面
        return [.. options.OrderBy(o => o is "否" or "駁回" or "退回" or "否決" or "拒絕" or "失敗" or "不同意" or "其他" ? 1 : 0)];
    }

    private static List<string> SuggestOwners(string field, List<string> onEdges, List<string> everywhere,
        FlowGraph graph, Dictionary<string, HashSet<string>> reach)
    {
        bool Stage(string id) => graph.Nodes.TryGetValue(id, out var n) && n.Type == NodeType.Stage;
        string Name(string id) => graph.Nodes[id].StageName.Replace(" ", "");
        var plain = field.Replace(" ", "");

        // 「XX 結果」：找名字裡有 XX 的關卡，優先選出口就用到這個欄位的，其次是走得到使用點的
        foreach (var suffix in ResultSuffixes)
        {
            if (!plain.EndsWith(suffix) || plain.Length == suffix.Length) continue;
            var stem = plain[..^suffix.Length];
            var named = graph.Nodes.Keys.Where(id => Stage(id) && Name(id).Contains(stem)).ToList();
            var direct = named.Where(onEdges.Contains).ToList();
            if (direct.Count > 0) return direct;
            var upstream = named.Where(id => everywhere.Any(u => reach[id].Contains(u))).ToList();
            if (upstream.Count > 0) return upstream;
        }

        // 其他欄位：最早用到它的那一關是檢查類、而且名字和欄位有關，就由那一關填；否則是申請人
        var first = everywhere.Where(id => Stage(id) && everywhere.All(o => o == id || reach[id].Contains(o))).ToList();
        if (first.Count == 1)
        {
            var name = Name(first[0]);
            var related = Enumerable.Range(0, Math.Max(0, plain.Length - 1)).Any(i => name.Contains(plain.Substring(i, 2)));
            if (related && CheckWords.Any(name.Contains)) return first;
        }
        // 用在會繞回來的地方：每繞一次都要重新決定，申請人只填一次的話會永遠走同一條路
        return [.. onEdges.Where(id => Stage(id) && reach[id].Contains(id))];
    }
}
