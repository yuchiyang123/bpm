using System.Text.Json.Nodes;
using Bpm.Api.Data;
using Bpm.Api.Flow;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Bpm.Api.Seed;
using Microsoft.Extensions.Configuration;

namespace Bpm.Api.Tests;

public class FormTests
{
    private static readonly RoleDirectory Roles = new(new ConfigurationBuilder().AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json")).Build());

    private static (FormSchema Schema, FlowBinding Binding, FlowSnapshot Flow) Demo()
    {
        var (form, flow) = DemoForm.Build(Roles);
        return (Json.Read<FormSchema>(form.SchemaJson), Json.Read<FlowBinding>(form.BindingJson), flow);
    }

    private static List<Issue> Check((FormSchema Schema, FlowBinding Binding, FlowSnapshot Flow) d) => FormChecker.Check(d.Schema, d.Flow, d.Binding, Roles.Ids);

    private static FormSchema Schema(params FormComponent[] c) => new() { Components = [.. c] };
    private static FormComponent C(string type, string key, Action<FormComponent>? set = null)
    {
        var c = new FormComponent { Id = key, Key = key, Type = type, Label = key };
        set?.Invoke(c);
        return c;
    }
    private static FormResult Apply(FormSchema s, string json, string? node = null) => FormValues.Apply(s, [], JsonNode.Parse(json)!.AsObject(), node, _ => null);

    [Fact]
    public void Demo_form_can_be_published_without_any_issue() => Assert.Empty(Check(Demo()).Select(i => i.Message));

    [Fact]
    public void Analysis_guesses_who_fills_each_field()
    {
        var fields = ProcurementFlow.Analysis.Fields.ToDictionary(f => f.Name, f => f.SuggestedStages.Select(ProcurementFlow.Name).ToHashSet());
        Assert.Equal(22, fields.Count);
        Assert.Empty(fields["申請金額"]);
        Assert.Empty(fields["申請類型"]);
        Assert.Equal(["採購審查"], fields["採購審查結果"]);
        Assert.Equal(["供應商 KYC"], fields["KYC 結果"]);
        Assert.Equal(["付款執行"], fields["付款結果"]);
        Assert.True(fields["簽核結果"].SetEquals(["主管簽核", "處長簽核", "財務長簽核", "總經理簽核"]));
        var amount = ProcurementFlow.Analysis.Fields.Single(f => f.Name == "申請金額");
        Assert.True(amount.Numeric);
        Assert.Equal("10000", amount.Values[0]);
    }

    [Theory]
    [InlineData("unmapped")] [InlineData("option-mismatch")] [InlineData("no-role")] [InlineData("no-exit")] [InlineData("skipped-fields")]
    [InlineData("duplicate-key")] [InlineData("missing-component")] [InlineData("used-before-filled")]
    public void Checker_blocks_publishing(string code)
    {
        var d = Demo();
        var amount = d.Schema.All().Single(c => c.Key == "申請金額");
        switch (code)
        {
            case "unmapped": d.Binding.FieldMap.Remove("申請金額"); break;
            case "option-mismatch": d.Schema.All().Single(c => c.Key == "簽核結果").Options = [new("同意", "同意"), new("駁回", "駁回")]; break;
            case "no-role": d.Binding.Stages[ProcurementFlow.Id("主管簽核")].RoleId = null; break;
            case "no-exit": d.Flow = d.Flow with { Edges = [.. d.Flow.Edges.Where(e => e.SourceNodeId != ProcurementFlow.Id("匯率避險"))] }; break;
            case "skipped-fields": d.Binding.Stages[ProcurementFlow.Id("主管簽核")].Mode = StageMode.Auto; break;
            case "duplicate-key": amount.Key = "主旨"; break;
            case "missing-component": amount.Key = "金額"; break;
            case "used-before-filled": amount.Stages = [ProcurementFlow.Id("付款執行")]; break;
        }
        Assert.Contains(Check(d), i => i.Code == code && i.Level == IssueLevel.Error);
    }

    [Fact]
    public void Checker_warns_with_an_example_when_a_stage_can_get_stuck()
    {
        var d = Demo();
        d.Schema.All().Single(c => c.Key == "申請類型").Options!.Add(new("其他", "其他"));
        var issue = Assert.Single(Check(d), i => i.Code == "may-stick");
        Assert.Contains("申請類型 = 其他", issue.Message);
    }

    [Fact]
    public void Only_fields_owned_by_the_current_stage_are_accepted()
    {
        var s = Schema(C("text", "a"), C("text", "b", c => c.Stages = ["n1"]));
        var first = Apply(s, """{"a":"1","b":"偷填"}""");
        Assert.Null(first.Data["b"]);
        var second = FormValues.Apply(s, first.Data, JsonNode.Parse("""{"a":"竄改","b":"2"}""")!.AsObject(), "n1", _ => null);
        Assert.Equal(("1", "2"), (second.Data["a"]!.ToString(), second.Data["b"]!.ToString()));
        Assert.Equal(["b"], second.Submitted.Select(x => x.Key));
    }

    [Fact]
    public void Hidden_fields_are_cleared_and_not_required_even_through_a_chain()
    {
        var s = Schema(
            C("radio", "a", c => c.Options = [new("x", "x"), new("y", "y")]),
            C("text", "b", c => { c.Required = true; c.VisibleWhen = new("AND", [new("a", "=", "x")], null); }),
            C("text", "c", c => { c.Required = true; c.VisibleWhen = new("AND", [new("b", "=", "go")], null); }));
        Assert.Equal(["c"], Apply(s, """{"a":"x","b":"go"}""").Errors.Keys);
        var r = Apply(s, """{"a":"y","b":"go","c":"z"}""");
        Assert.Empty(r.Errors);
        Assert.Null(r.Data["b"]);
        Assert.Null(r.Data["c"]);
    }

    [Theory]
    [InlineData("text", """{"minLength":3}""", "\"ab\"", false)]
    [InlineData("text", """{"format":"email"}""", "\"a@b.tw\"", true)]
    [InlineData("text", """{"format":"custom","pattern":"[A-Z]{2}\\d+"}""", "\"AB12x\"", false)]
    [InlineData("text", """{"format":"custom","pattern":"(a+)+$"}""", "\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa!\"", false)]
    [InlineData("number", """{"min":1,"max":5}""", "5", true)]
    [InlineData("number", """{"min":1,"max":5}""", "5.5", false)]
    [InlineData("number", "{}", "\"abc\"", false)]
    [InlineData("date", """{"minDate":"2026-01-01"}""", "\"2025-12-31\"", false)]
    [InlineData("date", "{}", "\"2026-02-30\"", false)]
    [InlineData("time", "{}", "\"25:00\"", false)]
    [InlineData("daterange", "{}", """{"start":"2026-02-02","end":"2026-02-01"}""", false)]
    [InlineData("daterange", "{}", """{"start":"2026-02-01","end":"2026-02-02"}""", true)]
    [InlineData("select", "{}", "\"沒有\"", false)]
    [InlineData("checkboxgroup", """{"minItems":2}""", "[\"甲\"]", false)]
    [InlineData("checkboxgroup", """{"minItems":2}""", "[\"甲\",\"乙\"]", true)]
    [InlineData("file", "{}", """[{"id":"6f9619ff-8b86-d011-b42d-00c04fc964ff","name":"x"}]""", false)]
    public void Validates(string type, string rules, string value, bool ok)
    {
        var s = Schema(C(type, "f", c => { c.Rules = Json.Read<FormRules>(rules); c.Options = [new("甲", "甲"), new("乙", "乙")]; }));
        Assert.Equal(ok, Apply(s, $$"""{"f":{{value}}}""").Errors.Count == 0);
    }

    [Fact]
    public void Table_total_is_computed_by_the_server()
    {
        var s = Schema(
            C("table", "items", c => c.Columns = [new() { Key = "price", Label = "金額", Type = "currency", Sum = true }]),
            C("currency", "total", c => c.Props = new() { SumFrom = "items.price" }));
        var r = Apply(s, """{"items":[{"price":100.5},{"price":"200"},{"price":null}],"total":1}""");
        Assert.Empty(r.Errors);
        Assert.Equal(300.5m, r.Data["total"]!.GetValue<decimal>());
        Assert.Equal("300.5", FormValues.ToFlowText(s.Components[1], r.Data["total"]));
    }

    [Fact]
    public void Switch_becomes_yes_or_no_for_the_flow() =>
        Assert.Equal(("是", "否"), (FormValues.ToFlowText(C("switch", "x"), JsonValue.Create(true)), FormValues.ToFlowText(C("switch", "x"), JsonValue.Create(false))));
}
