namespace Bpm.Api.Flow;

public enum StageMode
{
    /// <summary>不停，自動通過。</summary>
    Auto,
    /// <summary>一定停下來等負責角色處理。</summary>
    Manual,
    /// <summary>進關時有觸發「指派」規則才停。</summary>
    Assigned,
}

public enum NodeState
{
    /// <summary>已有分支走到，但其他分支還可能走過來，先等。</summary>
    Joining,
    /// <summary>等負責角色處理。</summary>
    Waiting,
    Done,
    /// <summary>處理完了，但沒有任何出口成立。</summary>
    Stuck,
}

public enum FlowStatus { Running, Completed, Stuck }

public enum FlowEventType { Entered, Waiting, AutoPassed, Completed, Joining, Rule, Stuck, Finished }

public sealed record FlowEvent(FlowEventType Type, string NodeId, string? Message = null, int? ActionType = null);

/// <summary>引擎要知道的表單設定：每關怎麼停、每個流程欄位由哪幾關填（不在表裡代表申請人填）。</summary>
public sealed record FlowPolicy(
    IReadOnlyDictionary<string, StageMode> Modes,
    IReadOnlyDictionary<string, IReadOnlyCollection<string>> FieldOwners);

public sealed class NodeProgress(NodeState state, int order)
{
    public NodeState State { get; set; } = state;
    public int Order { get; set; } = order;
    public string? Reason { get; set; }
}

/// <summary>
/// 流程引擎。純邏輯，不碰資料庫；狀態由呼叫端存取。
/// 每一關最多啟動一次。匯合點要等所有「還可能走過來」的分支結束才啟動。
/// </summary>
public sealed class FlowRuntime(FlowGraph graph, FlowPolicy policy)
{
    public Dictionary<string, NodeProgress> Nodes { get; init; } = [];
    public HashSet<int> TakenEdges { get; init; } = [];
    public List<FlowEvent> Events { get; } = [];

    private Func<string, string> _get = static _ => "";

    public FlowStatus Status =>
        Nodes.Values.Any(n => n.State == NodeState.Waiting) ? FlowStatus.Running
        : Nodes.Values.Any(n => n.State == NodeState.Stuck) ? FlowStatus.Stuck
        : FlowStatus.Completed;

    public string? StuckReason => string.Join("\n", Nodes.Values.Where(n => n.State == NodeState.Stuck).Select(n => n.Reason)) is { Length: > 0 } s ? s : null;

    public void Start(IReadOnlyDictionary<string, string> data)
    {
        if (Nodes.Count > 0) throw new InvalidOperationException(L.T("流程已經開始"));
        var start = graph.Start ?? throw new InvalidOperationException(L.T("流程沒有開始節點"));
        Use(data);
        Arrive(start.Id);
        Advance();
    }

    /// <summary>負責的人處理完某一關，帶著最新的資料往下走。</summary>
    public void Complete(string nodeId, IReadOnlyDictionary<string, string> data)
    {
        if (!Nodes.TryGetValue(nodeId, out var n) || n.State != NodeState.Waiting)
            throw new InvalidOperationException(L.T("這一關目前不需要處理"));
        Use(data);
        Events.Add(new(FlowEventType.Completed, nodeId));
        Leave(nodeId);
        Advance();
    }

    /// <summary>卡住的關卡退回「等待處理」，讓同一個角色重填。</summary>
    public void Reopen(string nodeId)
    {
        if (!Nodes.TryGetValue(nodeId, out var n) || n.State != NodeState.Stuck)
            throw new InvalidOperationException(L.T("這一關沒有卡住"));
        n.State = NodeState.Waiting;
        n.Reason = null;
    }

    private void Use(IReadOnlyDictionary<string, string> data) => _get = f => data.GetValueOrDefault(f, "");

    private void Advance()
    {
        while (NextStartable() is { } id) Enter(id);
        foreach (var (id, n) in Nodes)
            if (n.State == NodeState.Joining && !Events.Any(e => e.Type == FlowEventType.Joining && e.NodeId == id))
                Events.Add(new(FlowEventType.Joining, id));
    }

    private string? NextStartable()
    {
        var joining = Nodes.Where(n => n.Value.State == NodeState.Joining).OrderBy(n => n.Value.Order).Select(n => n.Key).ToList();
        if (joining.Count == 0) return null;
        // 只有一個到達、也沒有別的關卡在跑，就不用算可達性
        var active = Nodes.Where(n => n.Value.State is NodeState.Waiting or NodeState.Stuck).Select(n => n.Key).ToList();
        if (joining.Count == 1 && active.Count == 0) return joining[0];

        var reach = joining.Concat(active).ToDictionary(id => id, MayReach);
        return joining.FirstOrDefault(x =>
            !active.Any(y => reach[y].Contains(x)) &&
            // 兩個到達點互相走得到（迴圈）時，先到的先走，避免互等
            !joining.Any(y => y != x && reach[y].Contains(x) && !(reach[x].Contains(y) && Nodes[x].Order < Nodes[y].Order)));
    }

    /// <summary>某個進行中的關卡之後還可能走到哪些節點。已完成的節點不會再跑，已經確定不成立的連線也不算。</summary>
    private HashSet<string> MayReach(string from)
    {
        var seen = new HashSet<string>();
        var stack = new Stack<string>([from]);
        while (stack.TryPop(out var id))
            foreach (var i in graph.Outgoing(id))
            {
                var edge = graph.Edge(i);
                // 卡住的關卡之後可能被重填，所以它的出口一律當作還有可能，匯合點不會丟下它先走
                var stuck = id == from && Nodes[from].State == NodeState.Stuck;
                if (!stuck && Conditions.Evaluate(edge.Condition, _get, IsSettled) == false) continue;
                if (Nodes.TryGetValue(edge.TargetNodeId, out var t) && t.State == NodeState.Done) continue;
                if (seen.Add(edge.TargetNodeId)) stack.Push(edge.TargetNodeId);
            }
        return seen;
    }

    private bool IsSettled(string field) =>
        !policy.FieldOwners.TryGetValue(field, out var owners)
        || owners.All(o => Nodes.TryGetValue(o, out var n) && n.State == NodeState.Done);

    private void Arrive(string nodeId)
    {
        if (!Nodes.ContainsKey(nodeId)) Nodes[nodeId] = new(NodeState.Joining, Nodes.Count);
    }

    private void Enter(string nodeId)
    {
        var node = graph.Nodes[nodeId];
        Events.Add(new(FlowEventType.Entered, nodeId));
        if (node.Type == NodeType.End)
        {
            Nodes[nodeId].State = NodeState.Done;
            Events.Add(new(FlowEventType.Finished, nodeId));
            return;
        }

        // 規則用到「這一關自己要填的欄位」時，等填完才判斷，其他的進關就判斷
        var assigned = FireRules(node, r => !UsesOwnField(r, nodeId));
        var mode = node.Type == NodeType.Stage ? policy.Modes.GetValueOrDefault(nodeId, StageMode.Auto) : StageMode.Auto;
        if (mode == StageMode.Manual || (mode == StageMode.Assigned && assigned))
        {
            Nodes[nodeId].State = NodeState.Waiting;
            Events.Add(new(FlowEventType.Waiting, nodeId));
            return;
        }

        if (node.Type == NodeType.Stage) Events.Add(new(FlowEventType.AutoPassed, nodeId));
        Leave(nodeId);
    }

    private void Leave(string nodeId)
    {
        var node = graph.Nodes[nodeId];
        FireRules(node, r => UsesOwnField(r, nodeId));

        var outgoing = graph.Outgoing(nodeId).ToList();
        var passed = outgoing.Where(i => Conditions.Evaluate(graph.Edge(i).Condition, _get)).ToList();
        Nodes[nodeId].State = NodeState.Done;
        TakenEdges.UnionWith(passed);

        if (passed.Count == 0)
            Stick(nodeId, () => outgoing.Count == 0 ? L.T($"「{node.StageName}」沒有畫出口，走不到結束。") : DescribeStuck(node, outgoing));
        else if (passed.All(i => Nodes.TryGetValue(graph.Edge(i).TargetNodeId, out var t) && t.State == NodeState.Done))
            Stick(nodeId, () => L.T($"「{node.StageName}」的出口都回到已經走過的關卡（{string.Join(L.T("、"), passed.Select(i => graph.Nodes[graph.Edge(i).TargetNodeId].StageName))}），每一關只會啟動一次。"));
        else
            foreach (var i in passed) Arrive(graph.Edge(i).TargetNodeId);
    }

    private void Stick(string nodeId, Func<string> why)
    {
        var reason = L.Keep(why); // 會存進案件，之後每個人用自己的語系看
        Nodes[nodeId].State = NodeState.Stuck;
        Nodes[nodeId].Reason = reason;
        Events.Add(new(FlowEventType.Stuck, nodeId, reason));
    }

    private string DescribeStuck(FlowNode node, List<int> outgoing)
    {
        var fields = outgoing.SelectMany(i => Conditions.Leaves(graph.Edge(i).Condition)).Select(l => l.Field).Distinct();
        var actual = string.Join(L.T("、"), fields.Select(f => $"{f} = {Conditions.Show(_get(f))}"));
        var wanted = string.Join(L.T("；"), outgoing.Select(i => L.T($"到「{graph.Nodes[graph.Edge(i).TargetNodeId].StageName}」需要 {Conditions.Describe(graph.Edge(i).Condition)}")));
        return L.T($"「{node.StageName}」沒有任何出口成立。目前 {actual}。{wanted}。");
    }

    private bool UsesOwnField(FlowRule rule, string nodeId) =>
        Conditions.Leaves(rule.Condition).Any(l => policy.FieldOwners.TryGetValue(l.Field, out var o) && o.Contains(nodeId));

    /// <returns>有沒有觸發「指派」。</returns>
    private bool FireRules(FlowNode node, Func<FlowRule, bool> when)
    {
        var assigned = false;
        foreach (var r in (node.Rules ?? []).Where(when).OrderBy(r => r.Sort))
        {
            if (r.Action is null || !Conditions.Evaluate(r.Condition, _get)) continue;
            Events.Add(new(FlowEventType.Rule, node.Id, r.Action.Message, r.Action.Type));
            assigned |= r.Action.Type == RuleAction.Assign;
        }
        return assigned;
    }
}
