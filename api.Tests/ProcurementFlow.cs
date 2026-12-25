using System.Text.Json;
using System.Text.Json.Nodes;
using Bpm.Api;
using Bpm.Api.Flow;

namespace Bpm.Api.Tests;

/// <summary>主站 32 節點範例流程（versionId 15）與它的 24 個案例。</summary>
public static class ProcurementFlow
{
    public sealed record CaseFile(Dictionary<string, string> Defaults, List<Scenario> Cases);
    public sealed record Scenario(string Name, Dictionary<string, string> Input, List<string> Path, List<string>? Messages);

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    public static readonly FlowSnapshot Flow = Json.Read<FlowSnapshot>(Fixture("flow-v15.json"));
    public static readonly CaseFile File_ = Json.Read<CaseFile>(Fixture("global-procurement.cases.json"));
    public static readonly FlowGraph Graph = new(Flow);
    public static readonly FlowAnalysis Analysis = FlowAnalyzer.Analyze(Flow);

    public static string Id(string stage) => Flow.Nodes.Single(n => n.StageName == stage).Id;
    public static string Name(string id) => Graph.Nodes[id].StageName;

    public static Dictionary<string, string> Values(Scenario s)
    {
        var values = new Dictionary<string, string>(File_.Defaults);
        foreach (var (k, v) in s.Input) values[k] = v;
        return values;
    }

    /// <summary>每關誰填、停不停，用系統自己的推測；文件齊備改成受理關卡填，和示範表單一樣。</summary>
    public static readonly FlowPolicy Policy = new(
        Analysis.Stages.ToDictionary(s => s.Id, s => s.Name == "申請受理" ? StageMode.Manual : s.SuggestedMode),
        Analysis.Fields.Select(f => (f.Name, Stages: f.Name == "文件齊備" ? [Id("申請受理")] : f.SuggestedStages))
            .Where(f => f.Stages.Count > 0).ToDictionary(f => f.Name, f => (IReadOnlyCollection<string>)f.Stages));

    /// <summary>申請人先給自己的欄位，之後每一關處理時才給那一關的欄位。</summary>
    public static FlowRuntime RunStageByStage(Dictionary<string, string> values, Func<List<string>, string>? pick = null)
    {
        var known = values.Where(v => !Policy.FieldOwners.ContainsKey(v.Key)).ToDictionary();
        var rt = new FlowRuntime(Graph, Policy);
        rt.Start(known);
        while (Waiting(rt) is { Count: > 0 } waiting)
        {
            var id = pick is null ? waiting[0] : pick(waiting);
            foreach (var (field, owners) in Policy.FieldOwners)
                if (owners.Contains(id)) known[field] = values[field];
            rt.Complete(id, known);
        }
        return rt;
    }

    public static List<string> Waiting(FlowRuntime rt) => [.. rt.Nodes.Where(n => n.Value.State == NodeState.Waiting).Select(n => n.Key)];

    /// <summary>主站 flowSimulator.ts 的走法：值一次全給，條件成立就往下。拿來對答案。</summary>
    public static HashSet<string> OriginalSimulator(Dictionary<string, string> values)
    {
        var visited = new HashSet<string>();
        var queue = new Queue<string>([Graph.Start!.Id]);
        while (queue.TryDequeue(out var id))
            if (visited.Add(id))
                foreach (var i in Graph.Outgoing(id).Where(i => Conditions.Evaluate(Graph.Edge(i).Condition, f => values.GetValueOrDefault(f, ""))))
                    queue.Enqueue(Graph.Edge(i).TargetNodeId);
        return visited;
    }
}
