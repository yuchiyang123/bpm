namespace Bpm.Api.Flow;

/// <summary>流程圖格式，和 toolAPI 的 /api/Flow/{versionId} 一致。</summary>
public sealed record ConditionLeaf(string Field, string Op, string Value);

public sealed record ConditionGroup(string Operator, List<ConditionLeaf>? Leaves, List<ConditionGroup>? Groups);

/// <param name="TargetUser">主站的使用者編號，這裡用不到，原樣留著。</param>
/// <param name="To">通知要寄給誰；主站的流程沒有這一項，就寄給申請人。</param>
public sealed record FlowAction(int Type, int TargetUser, string? Message, Recipient? To = null);

/// <summary>收通知的人，選法和關卡的負責人一樣，欄位意義見 StageSetting。</summary>
public sealed record Recipient(string? RoleId, string? PersonId = null, string? PersonName = null, string? FieldKey = null);

public sealed record FlowRule(int Sort, ConditionGroup? Condition, FlowAction? Action);

public sealed record FlowNode(string Id, string StageName, int Type, double PositionX, double PositionY, List<FlowRule>? Rules);

public sealed record FlowEdge(string SourceNodeId, string TargetNodeId, ConditionGroup? Condition);

public sealed record FlowSnapshot(int VersionId, int FlowId, string? FlowName, string? FlowVersion, List<FlowNode> Nodes, List<FlowEdge> Edges, int? Revision = null);

public static class NodeType
{
    public const int Start = 0;
    public const int Stage = 1;
    public const int End = -1;
}

public static class RuleAction
{
    public const int Notify = 1;
    public const int SendMessage = 2;
    public const int Assign = 3;
}

/// <summary>查詢用的流程圖索引。連線沒有 id，用它在清單裡的順序當識別。</summary>
public sealed class FlowGraph
{
    public FlowSnapshot Snapshot { get; }
    public IReadOnlyDictionary<string, FlowNode> Nodes { get; }
    private readonly ILookup<string, int> _out, _in;
    private readonly Dictionary<string, HashSet<string>> _reach = [];

    public FlowGraph(FlowSnapshot snapshot)
    {
        Snapshot = snapshot;
        Nodes = snapshot.Nodes.GroupBy(n => n.Id).ToDictionary(g => g.Key, g => g.First());
        _out = Enumerable.Range(0, snapshot.Edges.Count).ToLookup(i => snapshot.Edges[i].SourceNodeId);
        _in = Enumerable.Range(0, snapshot.Edges.Count).ToLookup(i => snapshot.Edges[i].TargetNodeId);
    }

    public FlowEdge Edge(int i) => Snapshot.Edges[i];

    public IEnumerable<int> Outgoing(string nodeId) => _out[nodeId].Where(i => Nodes.ContainsKey(Edge(i).TargetNodeId));

    public IEnumerable<int> Incoming(string nodeId) => _in[nodeId].Where(i => Nodes.ContainsKey(Edge(i).SourceNodeId));

    public FlowNode? Start => Snapshot.Nodes.FirstOrDefault(n => n.Type == NodeType.Start);

    /// <summary>只看連線、不看條件，從某個節點能走到的所有節點（不含自己，除非有迴圈）。</summary>
    public HashSet<string> ReachableFrom(string nodeId)
    {
        if (_reach.TryGetValue(nodeId, out var known)) return known;
        var seen = new HashSet<string>();
        var stack = new Stack<string>([nodeId]);
        while (stack.TryPop(out var id))
            foreach (var e in Outgoing(id))
                if (seen.Add(Edge(e).TargetNodeId)) stack.Push(Edge(e).TargetNodeId);
        return _reach[nodeId] = seen;
    }
}
