using Bpm.Api.Flow;
using static Bpm.Api.Tests.ProcurementFlow;

namespace Bpm.Api.Tests;

public class FlowRuntimeTests
{
    public static TheoryData<string> Scenarios => [.. File_.Cases.Select(c => c.Name)];

    [Fact]
    public void Fixture_has_all_24_cases() => Assert.Equal(24, File_.Cases.Count);

    [Theory, MemberData(nameof(Scenarios))]
    public void Stage_by_stage_run_visits_the_expected_nodes(string name)
    {
        var s = File_.Cases.Single(c => c.Name == name);
        var rt = RunStageByStage(Values(s));

        Assert.Equal(s.Path.Order(), rt.Nodes.Keys.Select(Name).Order());
        Assert.Equal(s.Path.Contains("結束") ? FlowStatus.Completed : FlowStatus.Stuck, rt.Status);
        var messages = rt.Events.Where(e => e.Type == FlowEventType.Rule).Select(e => e.Message).ToList();
        Assert.All(s.Messages ?? [], m => Assert.Contains(m, messages));
        // 每一關最多啟動一次，規則也不會重複觸發
        Assert.All(rt.Events.Where(e => e.Type == FlowEventType.Entered).GroupBy(e => e.NodeId), g => Assert.Single(g));
        Assert.All(rt.Events.Where(e => e.Type == FlowEventType.Rule).GroupBy(e => (e.NodeId, e.Message)), g => Assert.Single(g));
    }

    [Fact]
    public void Random_inputs_match_the_original_simulator_whatever_order_stages_are_handled_in()
    {
        var random = new Random(20261225);
        var domain = Analysis.Fields.ToDictionary(f => f.Name, f => f.Numeric
            ? ["1", "9999", "10000", "49999", "50000", "500000", "999999", "1000000", "5000000", "20000000"]
            : f.SuggestedOptions.ToArray());
        for (var i = 0; i < 5000; i++)
        {
            var values = domain.ToDictionary(d => d.Key, d => d.Value[random.Next(d.Value.Length)]);
            var rt = RunStageByStage(values, w => w[random.Next(w.Count)]);
            // 主站的模擬器值一次全給，會讀到沒啟動的關卡才會填的值（例如沒送法務卻「法務退回」）；真實案件不會有
            foreach (var (field, owners) in Policy.FieldOwners)
                if (!owners.Any(rt.Nodes.ContainsKey)) values[field] = "";
            Assert.Equal(OriginalSimulator(values).Select(Name).Order(), rt.Nodes.Keys.Select(Name).Order());
        }
    }

    private static readonly Dictionary<string, string> ThreeWay = Values(File_.Cases.Single(c => c.Name.StartsWith("12 ")));

    private static (FlowRuntime Rt, Dictionary<string, string> Known) UntilReviews()
    {
        var known = new Dictionary<string, string>(ThreeWay);
        foreach (var f in Policy.FieldOwners.Keys) known.Remove(f);
        var rt = new FlowRuntime(Graph, Policy);
        rt.Start(known);
        while (!rt.Nodes.ContainsKey(Id("採購審查"))) Handle(rt, known, Name(Waiting(rt)[0]));
        return (rt, known);
    }

    private static void Handle(FlowRuntime rt, Dictionary<string, string> known, string stage)
    {
        foreach (var (f, owners) in Policy.FieldOwners.Where(o => o.Value.Contains(Id(stage)))) known[f] = ThreeWay[f];
        rt.Complete(Id(stage), known);
    }

    [Theory]
    [InlineData("採購審查", "法務審查", "資安審查")]
    [InlineData("資安審查", "採購審查", "法務審查")]
    [InlineData("法務審查", "資安審查", "採購審查")]
    public void Join_waits_for_every_branch_and_starts_once(params string[] order)
    {
        var (rt, known) = UntilReviews();
        Assert.Equal(order.Order(), Waiting(rt).Select(Name).Order());

        Handle(rt, known, order[0]);
        Handle(rt, known, order[1]);
        Assert.Equal(NodeState.Joining, rt.Nodes[Id("審查彙整")].State);
        Assert.False(rt.Nodes.ContainsKey(Id("預算檢查")));

        Handle(rt, known, order[2]);
        Assert.Equal(NodeState.Done, rt.Nodes[Id("審查彙整")].State);
        Assert.Single(rt.Events, e => e.Type == FlowEventType.Entered && e.NodeId == Id("審查彙整"));
        Assert.Equal(["預算檢查"], Waiting(rt).Select(Name));
    }

    [Fact]
    public void Completing_a_stage_twice_is_rejected()
    {
        var (rt, known) = UntilReviews();
        Handle(rt, known, "採購審查");
        Assert.Throws<InvalidOperationException>(() => Handle(rt, known, "採購審查"));
    }

    [Fact]
    public void Stuck_flow_says_which_stage_and_why()
    {
        var rt = RunStageByStage(Values(File_.Cases.Single(c => c.Name.StartsWith("24 "))));
        Assert.Equal(FlowStatus.Stuck, rt.Status);
        Assert.Contains("案件分類", rt.StuckReason);
        Assert.Contains("申請類型 = （空白）", rt.StuckReason);
    }

    // ── 小流程：範例沒有涵蓋到的形狀 ─────────────────────────────

    private static ConditionGroup When(string field, string value) => new("AND", [new(field, "=", value)], null);

    /// <summary>「S&gt;A」是無條件的連線，「S&gt;A?x=1」有條件。S 是開始，E 是結束。</summary>
    private static FlowRuntime Mini(string edges, string manual = "", params (string Field, string Stage)[] owners)
    {
        var parsed = edges.Split(' ').Select(e =>
        {
            var (link, cond) = e.Split('?') is [var l, var c] ? (l, c.Split('=')) : (e, null);
            var ends = link.Split('>');
            return new FlowEdge(ends[0], ends[1], cond is null ? null : When(cond[0], cond[1]));
        }).ToList();
        var nodes = parsed.SelectMany(e => new[] { e.SourceNodeId, e.TargetNodeId }).Distinct()
            .Select(id => new FlowNode(id, id, id == "S" ? 0 : id == "E" ? -1 : 1, 0, 0, [])).ToList();
        return new(new(new(1, 1, null, null, nodes, parsed)), new(manual.ToDictionary(c => c.ToString(), _ => StageMode.Manual),
            owners.GroupBy(o => o.Field).ToDictionary(g => g.Key, g => (IReadOnlyCollection<string>)[.. g.Select(o => o.Stage)])));
    }

    private static Dictionary<string, string> Data(params (string, string)[] v) => v.ToDictionary(x => x.Item1, x => x.Item2);

    [Fact]
    public void End_waits_for_a_longer_parallel_branch()
    {
        var rt = Mini("S>A S>B A>E B>C C>E", "BC");
        rt.Start(Data());
        Assert.Equal((NodeState.Joining, FlowStatus.Running), (rt.Nodes["E"].State, rt.Status));
        rt.Complete("B", Data());
        Assert.Equal(NodeState.Joining, rt.Nodes["E"].State);
        rt.Complete("C", Data());
        Assert.Equal(FlowStatus.Completed, rt.Status);
    }

    [Fact]
    public void Join_does_not_wait_for_a_branch_already_known_not_to_come()
    {
        // B 只有在申請人填 x=1 時才會走到 J；x=2 已經定案，J 不用等 B
        var rt = Mini("S>A S>B A>J B>J?x=1 B>K?x=2 J>K K>E", "ABJ");
        rt.Start(Data(("x", "2")));
        rt.Complete("A", Data(("x", "2")));
        Assert.Equal(NodeState.Waiting, rt.Nodes["J"].State);
    }

    [Fact]
    public void Join_waits_while_the_deciding_field_is_still_unfilled()
    {
        var rt = Mini("S>A S>B A>J B>J?x=1 B>K?x=2 J>K K>E", "ABJ", ("x", "B"));
        rt.Start(Data());
        rt.Complete("A", Data());
        Assert.Equal(NodeState.Joining, rt.Nodes["J"].State);
        rt.Complete("B", Data(("x", "2")));
        Assert.Equal(NodeState.Waiting, rt.Nodes["J"].State);
        Assert.Equal(NodeState.Joining, rt.Nodes["K"].State);
    }

    [Fact]
    public void Stuck_branch_holds_the_join_until_it_is_refilled()
    {
        var rt = Mini("S>A S>B A>J B>J?x=1 J>E", "AB", ("x", "B"));
        rt.Start(Data());
        rt.Complete("B", Data(("x", "9")));
        Assert.Equal(FlowStatus.Running, rt.Status); // A 還在處理
        rt.Complete("A", Data(("x", "9")));
        Assert.Equal((FlowStatus.Stuck, NodeState.Joining), (rt.Status, rt.Nodes["J"].State));

        rt.Reopen("B");
        rt.Complete("B", Data(("x", "1")));
        Assert.Equal(FlowStatus.Completed, rt.Status);
    }

    [Fact]
    public void Returned_stages_run_again()
    {
        var rt = Mini("S>A A>B B>A?x=1 B>E?x=2", "AB");
        rt.Start(Data());
        for (var round = 0; round < 3; round++)
        {
            rt.Complete("A", Data());
            rt.Complete("B", Data(("x", "1")));
            Assert.Equal((FlowStatus.Running, NodeState.Waiting), (rt.Status, rt.Nodes["A"].State));
            Assert.False(rt.Nodes.ContainsKey("B"));
        }
        rt.Complete("A", Data());
        rt.Complete("B", Data(("x", "2")));
        Assert.Equal(FlowStatus.Completed, rt.Status);
    }

    [Fact]
    public void A_loop_nobody_handles_is_reported_not_endless()
    {
        var rt = Mini("S>A A>B B>A?x=1 B>E?x=2");
        rt.Start(Data(("x", "1")));
        Assert.Equal(FlowStatus.Stuck, rt.Status);
        Assert.Contains("會一直繞下去", rt.StuckReason);
    }

    /// <summary>A 之後法務 L、財務 F 同時審，都過了才到 J；財務退回時由 R 補正再回到 A。</summary>
    [Theory, InlineData(true), InlineData(false)]
    public void A_return_from_one_branch_keeps_the_join_waiting_and_redoes_what_was_signed(bool legalSignedFirst)
    {
        var rt = Mini("S>A A>L A>F L>J F>J?x=2 F>R?x=1 R>A J>E", "ALFRJ", ("x", "F"));
        rt.Start(Data());
        rt.Complete("A", Data());
        if (legalSignedFirst) rt.Complete("L", Data());
        rt.Complete("F", Data(("x", "1")));
        if (!legalSignedFirst) rt.Complete("L", Data());
        Assert.Equal(["R"], rt.Nodes.Where(n => n.Value.State == NodeState.Waiting).Select(n => n.Key)); // 匯合點不能只有法務過就走

        rt.Complete("R", Data(("x", "1")));
        rt.Complete("A", Data(("x", "1")));
        Assert.Equal(["F", "L"], rt.Nodes.Where(n => n.Value.State == NodeState.Waiting).Select(n => n.Key).Order()); // 法務也要重看
        rt.Complete("L", Data(("x", "1")));
        rt.Complete("F", Data(("x", "2")));
        Assert.Equal(NodeState.Waiting, rt.Nodes["J"].State);
        rt.Complete("J", Data(("x", "2")));
        Assert.Equal(FlowStatus.Completed, rt.Status);
    }

    [Fact]
    public void A_return_leaves_the_branch_that_is_still_waiting_alone()
    {
        var rt = Mini("S>A A>L A>F L>J F>J?x=2 F>A?x=1 J>E", "ALFJ", ("x", "F"));
        rt.Start(Data());
        rt.Complete("A", Data());
        rt.Complete("F", Data(("x", "1")));
        Assert.Equal(["A", "L"], rt.Nodes.Where(n => n.Value.State == NodeState.Waiting).Select(n => n.Key).Order());
        rt.Complete("L", Data(("x", "1")));
        Assert.NotEqual(NodeState.Waiting, rt.Nodes["J"].State);
        rt.Complete("A", Data(("x", "1")));
        rt.Complete("F", Data(("x", "2")));
        if (rt.Nodes["L"].State == NodeState.Waiting) rt.Complete("L", Data(("x", "2")));
        rt.Complete("J", Data(("x", "2")));
        Assert.Equal(FlowStatus.Completed, rt.Status);
    }

    [Theory]
    [InlineData("", 0)] [InlineData(" 12 ", 12)] [InlineData("1e3", 1000)] [InlineData("0x10", 16)] [InlineData("-1.5", -1.5)]
    [InlineData("1,000", double.NaN)] [InlineData("abc", double.NaN)]
    public void Numbers_convert_like_javascript(string text, double expected) => Assert.Equal(expected, Conditions.ToNumber(text));
}
