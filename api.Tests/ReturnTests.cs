using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Bpm.Api.Tests;

/// <summary>退回重做、很多人同時搶、以及清單和單一案件的權限要一致。</summary>
public class ReturnTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private static JsonObject Json(object o) => System.Text.Json.JsonSerializer.SerializeToNode(o)!.AsObject();
    private static async Task<JsonObject> Ok(HttpResponseMessage r) { var text = await r.Content.ReadAsStringAsync(); Assert.True(r.IsSuccessStatusCode, text); return text.Length == 0 ? [] : JsonNode.Parse(text)!.AsObject(); }
    private async Task<JsonObject> Get(string user, string url) => (await app.As(user).GetFromJsonAsync<JsonObject>(url))!;

    private static object When(string value) => new { @operator = "AND", leaves = new[] { new { field = "結果", op = "=", value } }, groups = Array.Empty<object>() };
    private static object Node(string id, int type) => new { id, stageName = id, type, positionX = 0, positionY = 0, rules = Array.Empty<object>() };
    private static object Radio(string key, string stage, params string[] options) => new { id = key, type = "radio", key, label = key, width = 12, required = true, options = options.Select(o => new { value = o, label = o }), stages = new[] { stage } };

    /// <summary>開始 → 初審（收件）→ 登記（自動）→ 複核（財務）；複核退回給申請人補件，再從初審走一次。</summary>
    private async Task<int> Form(bool leave = false)
    {
        var d = app.As("designer");
        var flow = new
        {
            name = "退回重做", nodes = new[] { Node("開始", 0), Node("初審", 1), Node("登記", 1), Node("複核", 1), Node("補件", 1), Node("結束", -1), Node("不同意", 1) },
            edges = new object[]
            {
                new { sourceNodeId = "開始", targetNodeId = "初審" }, new { sourceNodeId = "初審", targetNodeId = "登記" }, new { sourceNodeId = "登記", targetNodeId = "複核" },
                new { sourceNodeId = "複核", targetNodeId = "結束", condition = When("核准") }, new { sourceNodeId = "複核", targetNodeId = "補件", condition = When("退回") },
                new { sourceNodeId = "複核", targetNodeId = "不同意", condition = When("駁回") }, new { sourceNodeId = "不同意", targetNodeId = "結束" },
                new { sourceNodeId = "補件", targetNodeId = "初審" },
            },
        };
        var own = await Ok(await d.PostAsJsonAsync("/api/flows/own", flow));
        var form = await Ok(await d.PostAsJsonAsync("/api/forms", new { name = "退回重做" }));
        var linked = await Ok(await d.PostAsJsonAsync($"/api/forms/{form["id"]}/flow", new { versionId = own["versionId"]!.GetValue<int>(), refresh = false, revision = form["revision"]!.GetValue<int>() }));
        var components = new List<object> { new { id = "note", type = "text", key = "備註", label = "備註", width = 12 }, Radio("結果", "複核", "核准", "退回", "駁回"), Radio("收件", "初審", "齊全", "缺件") };
        if (leave) components.AddRange([new { id = "t", type = "leavetype", key = "假別", label = "假別", width = 12, required = true }, new { id = "p", type = "period", key = "期間", label = "期間", width = 12, required = true }]);
        object binding = new
        {
            fieldMap = new Dictionary<string, string> { ["結果"] = "結果" },
            stages = new Dictionary<string, object>
            {
                ["初審"] = new { mode = "manual", roleId = "intake" }, ["複核"] = new { mode = "manual", roleId = "finance" }, ["補件"] = new { mode = "manual", roleId = "@applicant" },
                ["登記"] = new { mode = "auto" }, ["不同意"] = new { mode = "auto" },
            },
            leave = leave ? new { action = "request", typeKey = "假別", periodKey = "期間", approvedNodeId = "登記" } : null,
        };
        await Ok(await d.PutAsJsonAsync($"/api/forms/{form["id"]}", new { name = "退回重做", schema = new { components }, binding, revision = linked["revision"]!.GetValue<int>() }));
        await Ok(await d.PostAsync($"/api/forms/{form["id"]}/publish", null));
        return form["id"]!.GetValue<int>();
    }

    private async Task<int> Submit(int formId, JsonObject? values = null, string user = "applicant") =>
        (await Ok(await app.As(user).PostAsJsonAsync("/api/cases", new { formId, values = values ?? [], submit = true })))["id"]!.GetValue<int>();

    private Task<HttpResponseMessage> Handle(int id, string stage, string user, object? values = null) =>
        app.As(user).PostAsJsonAsync($"/api/cases/{id}/nodes/{stage}/complete", new { values = values ?? new { } });

    private async Task Sign(int id, string stage, string user, object? values = null) => Assert.Equal(HttpStatusCode.NoContent, (await Handle(id, stage, user, values)).StatusCode);
    private static string States(JsonObject c) => string.Join(" ", c["nodes"]!.AsArray().Select(n => $"{n!["nodeId"]}:{n["state"]}"));

    [Fact]
    public async Task Returned_case_goes_through_every_stage_again()
    {
        var id = await Submit(await Form());
        await Sign(id, "初審", "intake", new { 收件 = "齊全" });
        await Sign(id, "複核", "finance", new { 結果 = "退回" });
        Assert.EndsWith("補件:waiting", States(await Get("applicant", $"/api/cases/{id}")));
        await Sign(id, "補件", "applicant");

        var again = await Get("finance", $"/api/cases/{id}"); // 退回的人在重走到之前也還看得到
        Assert.Equal(("running", "開始:done 初審:waiting"), (again["status"]!.ToString(), States(again)));
        Assert.Null(again["nodes"]!.AsArray().Last()!["completedBy"]);
        Assert.Contains((await app.As("intake").GetFromJsonAsync<JsonArray>("/api/todos"))!, t => t!["caseId"]!.GetValue<int>() == id);
        Assert.Equal(HttpStatusCode.Conflict, (await Handle(id, "複核", "finance", new { 結果 = "核准" })).StatusCode); // 還沒重新輪到，不能先簽

        await Sign(id, "初審", "intake", new { 收件 = "齊全" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Handle(id, "複核", "finance")).StatusCode); // 上一輪的決定不算數，要重填
        await Sign(id, "複核", "finance", new { 結果 = "核准" });
        var done = await Get("applicant", $"/api/cases/{id}");
        Assert.Equal("completed", done["status"]!.ToString());
        Assert.Equal(["退回", "核准"], done["events"]!.AsArray().Where(e => e!["type"]!.ToString() == "completed" && e["nodeId"]!.ToString() == "複核").Select(e => e!["data"]!["結果"]!.ToString())); // 兩輪都留著
    }

    [Fact]
    public async Task Leave_approved_before_the_return_is_only_held_until_approved_again()
    {
        var form = await Form(leave: true);
        async Task<string> State(int id) => (await Get("applicant", $"/api/cases/{id}"))["leaveState"]!.ToString();
        var id = await Submit(form, Json(new { 假別 = new { id = "personal" }, 期間 = new { start = "2027-08-02", end = "2027-08-02" } }));
        await Sign(id, "初審", "intake", new { 收件 = "齊全" });
        Assert.Equal("approved", await State(id));
        await Sign(id, "複核", "finance", new { 結果 = "退回" });
        await Sign(id, "補件", "applicant");
        Assert.Equal("held", await State(id));
        await Sign(id, "初審", "intake", new { 收件 = "齊全" });
        Assert.Equal("approved", await State(id));
    }

    [Fact]
    public async Task Simulating_a_return_stops_instead_of_going_round_forever()
    {
        var form = await Form();
        var r = await Ok(await app.As("designer").PostAsJsonAsync($"/api/forms/{form}/simulate", new { values = new { 結果 = "退回", 收件 = "齊全" } }));
        Assert.Equal("stuck", r["status"]!.ToString());
        Assert.Contains("會一直退回到「初審」", r["stuckReason"]!.ToString());
    }

    [Fact]
    public async Task Fifty_people_signing_at_once_leaves_one_signature()
    {
        var id = await Submit(await Form());
        var results = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Handle(id, "初審", "intake", new { 收件 = "齊全" })));
        Assert.Equal((1, 49), (results.Count(r => r.StatusCode == HttpStatusCode.NoContent), results.Count(r => r.StatusCode == HttpStatusCode.Conflict)));
        Assert.Single((await Get("designer", $"/api/cases/{id}"))["events"]!.AsArray(), e => e!["type"]!.ToString() == "completed");
    }

    [Fact]
    public async Task The_list_shows_exactly_the_cases_each_person_can_open()
    {
        var form = await Form();
        var ids = new List<int> { await Submit(form), await Submit(form, user: "legal"), await Submit(form), await Submit(form, user: "finance") };
        await Sign(ids[1], "初審", "intake", new { 收件 = "齊全" });
        await Sign(ids[2], "初審", "intake", new { 收件 = "齊全" });
        await Sign(ids[2], "複核", "finance", new { 結果 = "退回" });
        await Sign(ids[2], "補件", "applicant");
        ids.Add((await Ok(await app.As("applicant").PostAsJsonAsync("/api/cases", new { formId = form, values = new { }, submit = false })))["id"]!.GetValue<int>());

        foreach (var u in (await app.As("designer").GetFromJsonAsync<JsonArray>("/api/dev/users"))!.Select(u => u!["id"]!.ToString()))
        {
            var list = await Get(u, $"/api/cases?form={form}");
            var listed = list["items"]!.AsArray().Select(c => c!["id"]!.GetValue<int>()).Order().ToList();
            var opened = new List<int>();
            foreach (var id in ids) if ((await app.As(u).GetAsync($"/api/cases/{id}")).IsSuccessStatusCode) opened.Add(id);
            Assert.Equal(opened.Order(), listed);
            Assert.Equal(listed.Count, list["total"]!.GetValue<int>());
            Assert.Equal(listed.Count, list["counts"]!.AsObject().Sum(c => c.Value!.GetValue<int>()));
        }
    }

    [Fact]
    public async Task Test_switch_can_play_an_imported_employee_without_any_role()
    {
        await Ok(await app.As("hr").PostAsync("/api/import/employees?commit=true", new MultipartFormDataContent { { new StringContent("員工編號,姓名,登入帳號,部門\nX77,演員,actor77,劇場\n"), "file", "a.csv" } }));
        Assert.Equal("actor77", (await app.As("designer").GetFromJsonAsync<JsonArray>("/api/dev/users?q=劇場"))!.Single()!["id"]!.ToString());
        var me = await Get("actor77", "/api/me");
        Assert.True(me["isAuthenticated"]!.GetValue<bool>());
        Assert.Empty(me["roles"]!.AsArray());
        Assert.False((await Get("X77", "/api/me"))["isAuthenticated"]!.GetValue<bool>());
    }

    [Theory, InlineData(null, true), InlineData("複核", false)]
    public void Checker_warns_when_nobody_decides_again_inside_a_loop(string? owner, bool warned)
    {
        Bpm.Api.Flow.FlowNode N(string id, int type) => new(id, id, type, 0, 0, []);
        Bpm.Api.Flow.ConditionGroup C(string v) => new("AND", [new("結果", "=", v)], []);
        var flow = new Bpm.Api.Flow.FlowSnapshot(0, 0, null, null, [N("開始", 0), N("複核", 1), N("結束", -1)], [new("開始", "複核", null), new("複核", "結束", C("好")), new("複核", "複核", C("再一次"))]);
        var schema = new Bpm.Api.Forms.FormSchema { Components = [new() { Id = "r", Type = "radio", Key = "結果", Label = "結果", Options = [new("好", "好"), new("再一次", "再一次")], Stages = owner is null ? null : [owner] }] };
        var binding = new Bpm.Api.Forms.FlowBinding { FieldMap = { ["結果"] = "結果" }, Stages = { ["複核"] = new() { Mode = Bpm.Api.Flow.StageMode.Manual, RoleId = "intake" } } };
        Assert.Equal(warned, Bpm.Api.Forms.FormChecker.Check(schema, flow, binding, new HashSet<string> { "intake" }).Any(i => i.Code == "endless"));
        Assert.Equal(["複核"], Bpm.Api.Flow.FlowAnalyzer.Analyze(flow).Fields.Single().SuggestedStages); // 建議由繞回來的那一關決定
    }
}
