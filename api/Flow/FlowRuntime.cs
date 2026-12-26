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
    /// <summary>上一輪走過，退回之後還沒重新走到。只存在案件紀錄裡，引擎不會用到。</summary>
    Past,
}

public enum FlowStatus { Running, Completed, Stuck }

public enum FlowEventType { Entered, Waiting, AutoPassed, Completed, Joining, Rule, Stuck, Finished }

public sealed record FlowEvent(FlowEventType Type, string NodeId, string? Message = null, int? ActionType = null, Recipient? To = null);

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
/// 匯合點要等所有「還可能走過來」的分支結束才啟動。
/// 退回到已經走過的關卡時，那一關和它後面走過的都重來一輪；其他還在等人處理的分支不受影響。
/// </summary>
public sealed class FlowRuntime(FlowGraph graph, FlowPolicy policy)
{
    public Dictionary<string, NodeProgress> Nodes { get; init; } = [];
    public HashSet<int> TakenEdges { get; init; } = [];
    public List<FlowEvent> Events { get; } = [];

    private Func<string, string> _get = static _ => "";
    /// <summary>這一次處理期間啟動過的關卡。中間沒有人處理就繞回來，代表整圈都是自動的，會停不下來。</summary>
    private readonly HashSet<string> _entered = [];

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

    /// <summary>退回到走過的關卡，不需要畫線。那一關和它後面的都重來，包含還在等人處理的；不在它後面的分支不受影響。</summary>
    public void Return(string nodeId, string targetId, IReadOnlyDictionary<string, string> data)
    {
        if (!Nodes.TryGetValue(nodeId, out var n) || n.State != NodeState.Waiting || !CanReturn(nodeId, targetId))
            throw new InvalidOperationException(L.T("這一關目前不需要處理"));
        Use(data);
        StartOver([targetId], whole: true);
        // StartOver 已經讓那一關直接停下來等人，不看它原本要不要停，也不重發通知
        Events.Add(new(FlowEventType.Entered, targetId));
        Events.Add(new(FlowEventType.Waiting, targetId));
        Advance();
    }

    public bool CanReturn(string nodeId, string targetId) => nodeId != targetId && IsDone(targetId) && graph.ReachableFrom(targetId).Contains(nodeId);

    private int Next => Nodes.Count == 0 ? 0 : Nodes.Values.Max(n => n.Order) + 1;

    private void Use(IReadOnlyDictionary<string, string> data)
    {
        _get = f => data.GetValueOrDefault(f, "");
        _entered.Clear();
    }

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
        bool Ahead(string y, string x) => reach[y].Ahead.Contains(x);
        // 退回之後會重新走到 x。只有一條路進來、而且已經走過的關卡不用等
        bool Again(string y, string x) => reach[y].Again.Contains(x) && graph.Incoming(x).Any(i => !TakenEdges.Contains(i));
        bool First(string x, string y) => Nodes[x].Order < Nodes[y].Order;
        return joining.FirstOrDefault(x =>
                !active.Any(y => Ahead(y, x) || Again(y, x)) &&
                // 兩個到達點互相走得到時，要退回去的先走，不然先到的先走，避免互等
                !joining.Any(y => y != x && (Again(y, x) ? !(Again(x, y) && First(x, y)) : Ahead(y, x) && !Again(x, y) && !(Ahead(x, y) && First(x, y)))))
            ?? (active.Count == 0 ? joining[0] : null);
    }

    /// <summary>某個進行中的關卡之後還可能走到哪些節點。已經確定不成立的連線不算。</summary>
    /// <returns>Ahead 是一路往前走得到的；Again 是先退回走過的關卡、重來一輪才走得到的。</returns>
    private (HashSet<string> Ahead, HashSet<string> Again) MayReach(string from)
    {
        var (ahead, again) = (new HashSet<string>(), new HashSet<string>());
        var stack = new Stack<(string Id, bool Again)>([(from, false)]);
        while (stack.TryPop(out var at))
            foreach (var i in graph.Outgoing(at.Id))
            {
                var (edge, second) = (graph.Edge(i), at.Again);
                // 卡住的關卡之後可能被重填，所以它的出口一律當作還有可能，匯合點不會丟下它先走
                var stuck = at.Id == from && Nodes[from].State == NodeState.Stuck;
                // 重來一輪時，各關填的值都會重填，不能拿現在的值判斷
                if (!stuck && Conditions.Evaluate(edge.Condition, _get, second ? f => !policy.FieldOwners.ContainsKey(f) : IsSettled) == false) continue;
                if (!second && IsDone(edge.TargetNodeId))
                {
                    if (!graph.ReachableFrom(edge.TargetNodeId).Contains(from)) continue;
                    second = true;
                }
                if ((second ? again : ahead).Add(edge.TargetNodeId)) stack.Push((edge.TargetNodeId, second));
            }
        return (ahead, again);
    }

    private bool IsDone(string id) => Nodes.TryGetValue(id, out var n) && n.State == NodeState.Done;

    private bool IsSettled(string field) =>
        !policy.FieldOwners.TryGetValue(field, out var owners)
        || owners.All(o => Nodes.TryGetValue(o, out var n) && n.State == NodeState.Done);

    private void Arrive(string nodeId)
    {
        if (!Nodes.ContainsKey(nodeId)) Nodes[nodeId] = new(NodeState.Joining, Next);
    }

    private void Enter(string nodeId)
    {
        var node = graph.Nodes[nodeId];
        Events.Add(new(FlowEventType.Entered, nodeId));
        _entered.Add(nodeId);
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
        else
        {
            var targets = passed.Select(i => graph.Edge(i).TargetNodeId).ToList();
            var back = targets.Where(t => IsDone(t) && graph.ReachableFrom(t).Contains(nodeId)).ToList();
            if (back.Any(_entered.Contains))
            {
                Stick(nodeId, () => L.T($"「{node.StageName}」繞回「{string.Join(L.T("、"), back.Select(t => graph.Nodes[t].StageName))}」，中間沒有任何人要處理，會一直繞下去。"));
                return;
            }
            if (back.Count == 0 && targets.All(IsDone))
            {
                Stick(nodeId, () => L.T($"「{node.StageName}」的出口都回到已經走過的關卡（{string.Join(L.T("、"), targets.Select(t => graph.Nodes[t].StageName))}），每一關只會啟動一次。"));
                return;
            }
            if (back.Count > 0) StartOver(back);
            foreach (var t in targets) Arrive(t);
        }
    }

    /// <summary>退回：這幾關和後面走過的都清掉，等著重新走到。還在等人處理的分支留著。</summary>
    /// <param name="whole">還在等人處理的也清掉，這幾關直接停下來等人，而且走過的匯合點會記得其他分支已經到了。</param>
    private void StartOver(List<string> targets, bool whole = false)
    {
        var again = targets.Concat(targets.SelectMany(graph.ReachableFrom)).Where(id => Nodes.TryGetValue(id, out var n) && (whole || n.State != NodeState.Waiting)).ToHashSet();
        var joining = again.Where(id => whole || Nodes[id].State == NodeState.Joining).Except(whole ? targets : []).ToHashSet();
        foreach (var id in again) Nodes.Remove(id);
        if (whole) foreach (var t in targets) Nodes[t] = new(NodeState.Waiting, Next);
        TakenEdges.RemoveWhere(i => again.Contains(graph.Edge(i).SourceNodeId));
        // 匯合點已經等到、而且不會重來的分支要留著
        foreach (var i in TakenEdges.Where(i => joining.Contains(graph.Edge(i).TargetNodeId)).Order()) Arrive(graph.Edge(i).TargetNodeId);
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
            Events.Add(new(FlowEventType.Rule, node.Id, r.Action.Message, r.Action.Type, r.Action.To));
            assigned |= r.Action.Type == RuleAction.Assign;
        }
        return assigned;
    }
}
