using System.Text;
using Bpm.Api.Flow;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Microsoft.Extensions.Configuration;

namespace Bpm.Api.Tests;

/// <summary>匯入別的軟體畫的流程。</summary>
public class BpmnTests
{
    private static readonly RoleDirectory Roles = new(new ConfigurationBuilder().AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json")).Build());
    private static BpmnImport Read(string body, string name = "請購.bpmn") => BpmnReader.Read(Encoding.UTF8.GetBytes(body), name, Roles);
    private static string Doc(string process) => $"""<bpmn:definitions xmlns:bpmn="http://www.omg.org/spec/BPMN/20100524/MODEL"><bpmn:process id="p">{process}</bpmn:process></bpmn:definitions>""";
    private static string Flow(string id, string from, string to, string name = "", string expression = "") =>
        $"""<bpmn:sequenceFlow id="{id}" sourceRef="{from}" targetRef="{to}" name="{name}">{(expression == "" ? "" : $"<bpmn:conditionExpression><![CDATA[{expression}]]></bpmn:conditionExpression>")}</bpmn:sequenceFlow>""";
    private static List<string> Edges(BpmnImport r)
    {
        var names = r.Flow.Nodes!.ToDictionary(n => n.Id, n => n.StageName);
        return [.. r.Flow.Edges!.Select(e => $"{names[e.SourceNodeId]}→{names[e.TargetNodeId]}：{Conditions.Describe(e.Condition)}")];
    }

    [Fact]
    public void Gateways_become_conditions_and_lanes_become_roles()
    {
        var r = Read(Doc($"""
            <bpmn:laneSet id="l"><bpmn:lane id="l1" name="財務部"><bpmn:flowNodeRef>pay</bpmn:flowNodeRef></bpmn:lane></bpmn:laneSet>
            <bpmn:startEvent id="start"/><bpmn:userTask id="sign" name="主管簽核"/><bpmn:exclusiveGateway id="g" name="同意嗎" default="f4"/>
            <bpmn:userTask id="pay" name="Pay"/><bpmn:serviceTask id="mail" name="寄信"/><bpmn:endEvent id="end"/>
            {Flow("f1", "start", "sign")}{Flow("f2", "sign", "g")}{Flow("f3", "g", "pay", "同意")}{Flow("f4", "g", "mail")}{Flow("f5", "pay", "end")}{Flow("f6", "mail", "end")}
            """));
        Assert.Equal(["主管簽核→Pay：主管簽核結果 = 同意", "主管簽核→寄信：主管簽核結果 ≠ 同意", "開始→主管簽核：無條件", "Pay→結束：無條件", "寄信→結束：無條件"], Edges(r).Order(StringComparer.Ordinal).OrderBy(x => x[0] == '主' ? 0 : x[0] == '開' ? 1 : x[0] == 'P' ? 2 : 3));
        Assert.Equal(("manager", "finance"), (r.Stages["sign"].RoleId, r.Stages["pay"].RoleId));
        Assert.Equal(StageMode.Auto, r.Stages["mail"].Mode);
        Assert.Equal("請購", r.Flow.Name);
        Assert.DoesNotContain(FormChecker.CheckFlow(OwnFlows.Guard(r.Flow)), i => i.Level == IssueLevel.Error);
    }

    [Fact]
    public void Expressions_are_read_and_the_default_branch_is_their_opposite()
    {
        var r = Read(Doc($$"""
            <bpmn:startEvent id="s"/><bpmn:exclusiveGateway id="g" default="d"/><bpmn:task id="a" name="A"/><bpmn:task id="b" name="B"/>
            {{Flow("1", "s", "g")}}{{Flow("2", "g", "a", "很多", "${amount > 1000}")}}{{Flow("d", "g", "b", "其他")}}
            """));
        Assert.Contains("開始→A：amount > 1000", Edges(r));
        Assert.Contains("開始→B：amount ≤ 1000", Edges(r));
    }

    [Fact]
    public void Going_back_ends_the_case_and_boundary_events_are_dropped_with_a_note()
    {
        var r = Read(Doc($"""
            <bpmn:startEvent id="s"/><bpmn:userTask id="fill" name="填寫"/><bpmn:userTask id="check" name="審核"/><bpmn:exclusiveGateway id="g"/>
            <bpmn:boundaryEvent id="late" name="逾時" attachedToRef="check"/><bpmn:userTask id="chase" name="催辦"/>
            {Flow("1", "s", "fill")}{Flow("2", "fill", "check")}{Flow("3", "check", "g")}{Flow("4", "g", "fill", "退回")}{Flow("5", "g", "e", "通過")}{Flow("6", "late", "chase")}<bpmn:endEvent id="e"/>
            """));
        Assert.DoesNotContain(r.Flow.Nodes!, n => n.StageName is "催辦" or "逾時");
        Assert.DoesNotContain(r.Flow.Edges!, e => e.TargetNodeId == "fill" && e.SourceNodeId == "check");
        Assert.Contains(r.Notes, n => n.Contains("退回「填寫」重做"));
        Assert.Contains(r.Notes, n => n.Contains("「逾時」"));
        Assert.DoesNotContain(FormChecker.CheckFlow(OwnFlows.Guard(r.Flow)), i => i.Level == IssueLevel.Error || i.Code == "loop");
    }

    [Theory]
    [InlineData("不是 XML")]
    [InlineData("<html/>")]
    [InlineData("""<!DOCTYPE a [<!ENTITY x SYSTEM "file:///c:/windows/win.ini">]><definitions>&x;</definitions>""")]
    [InlineData("""<definitions><process id="p"/></definitions>""")]
    public void Broken_or_dangerous_files_are_refused(string text) => Assert.Equal(422, Assert.Throws<AppException>(() => Read(text)).Status);
}
