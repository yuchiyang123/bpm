using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Bpm.Api.Tests;

/// <summary>在系統裡畫流程：複製內建的來改、套到表單、照新路線簽完。</summary>
public class OwnFlowTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private static async Task<JsonNode> Ok(Task<HttpResponseMessage> call)
    {
        var res = await call;
        var text = await res.Content.ReadAsStringAsync();
        Assert.True(res.IsSuccessStatusCode, text);
        return text.Length > 0 ? JsonNode.Parse(text)! : new JsonObject();
    }

    private static JsonObject If(string field, string op, string value) =>
        new() { ["operator"] = "AND", ["leaves"] = new JsonArray(new JsonObject { ["field"] = field, ["op"] = op, ["value"] = value }), ["groups"] = new JsonArray() };

    private static JsonObject Edge(string from, string to, JsonObject? when = null) => new() { ["sourceNodeId"] = from, ["targetNodeId"] = to, ["condition"] = when };

    private static JsonObject Node(string id, string name, int type) => new() { ["id"] = id, ["stageName"] = name, ["type"] = type, ["positionX"] = 0, ["positionY"] = 0, ["rules"] = new JsonArray() };

    private static JsonObject Simple(string name = "簡單流程") => new()
    {
        ["name"] = name, ["nodes"] = new JsonArray(Node("s", "開始", 0), Node("a", "主管簽核", 1), Node("e", "結束", -1)),
        ["edges"] = new JsonArray(Edge("s", "a"), Edge("a", "e", If("主管簽核結果", "=", "核准")), Edge("a", "e", If("主管簽核結果", "=", "駁回"))),
    };

    [Fact]
    public async Task Copied_leave_flow_with_an_extra_stage_runs_to_the_end()
    {
        var designer = app.As("designer");
        var forms = (await Ok(designer.GetAsync("/api/forms"))).AsArray();
        var formId = forms.First(f => f!["name"]!.ToString() == "請假申請")!["id"]!.GetValue<int>();
        var form = await Ok(designer.GetAsync($"/api/forms/{formId}"));

        // 複製內建流程，在「主管簽核 → 登記請假」中間加人資確認
        var flow = form["flow"]!.DeepClone();
        flow["name"] = "請假簽核（自訂）";
        flow["nodes"]!.AsArray().Add(Node("hr-check", "人資確認", 1));
        var direct = flow["edges"]!.AsArray().First(e => e!["sourceNodeId"]!.ToString() == "leave-manager" && e["targetNodeId"]!.ToString() == "leave-record")!;
        direct["targetNodeId"] = "hr-check";
        flow["edges"]!.AsArray().Add(Edge("hr-check", "leave-record", If("人資確認結果", "=", "核准")));
        flow["edges"]!.AsArray().Add(Edge("hr-check", "leave-reject", If("人資確認結果", "=", "駁回")));
        Assert.Empty((await Ok(designer.PostAsJsonAsync("/api/flows/check", flow))).AsArray());
        var own = await Ok(designer.PostAsJsonAsync("/api/flows/own", flow));
        var id = own["versionId"]!.GetValue<int>();
        Assert.True(id < -1000);

        // 套到表單：原本的關卡設定、請假設定、欄位對應都留著，新的關卡推測出由人資處理
        var linked = await Ok(designer.PostAsJsonAsync($"/api/forms/{formId}/flow", new { versionId = id, refresh = true, revision = form["revision"]!.GetValue<int>() }));
        Assert.Equal("leave-record", linked["binding"]!["leave"]!["approvedNodeId"]!.ToString());
        Assert.Equal("@manager", linked["binding"]!["stages"]!["leave-manager"]!["roleId"]!.ToString());
        Assert.Equal(("manual", "hr"), (linked["binding"]!["stages"]!["hr-check"]!["mode"]!.ToString(), linked["binding"]!["stages"]!["hr-check"]!["roleId"]!.ToString()));
        Assert.Contains((await Ok(designer.GetAsync($"/api/forms/{formId}/check"))).AsArray(), i => i!["code"]!.ToString() == "unmapped");

        var schema = linked["schema"]!.DeepClone();
        schema["components"]!.AsArray().Add(JsonNode.Parse("""{"id":"hr-result","type":"radio","key":"人資確認結果","label":"人資確認結果","width":12,"required":true,"stages":["hr-check"],"options":[{"label":"核准","value":"核准"},{"label":"駁回","value":"駁回"}]}"""));
        var binding = linked["binding"]!.DeepClone();
        binding["fieldMap"]!["人資確認結果"] = "人資確認結果";
        await Ok(designer.PutAsJsonAsync($"/api/forms/{formId}", new { name = "請假申請", description = "", schema, binding, revision = linked["revision"]!.GetValue<int>() }));
        await Ok(designer.PostAsync($"/api/forms/{formId}/publish", null));

        var values = new JsonObject { ["假別"] = new JsonObject { ["id"] = "annual" }, ["請假期間"] = new JsonObject { ["start"] = "2027-03-08", ["end"] = "2027-03-08" }, ["請假事由"] = "測試" };
        var sent = await Ok(app.As("applicant").PostAsJsonAsync("/api/cases", new { formId, values, submit = true }));
        var caseId = sent["id"]!.GetValue<int>();
        await Ok(app.As("manager").PostAsJsonAsync($"/api/cases/{caseId}/nodes/leave-manager/complete", new { values = new JsonObject { ["主管簽核結果"] = "核准" } }));
        var waiting = await Ok(app.As("applicant").GetAsync($"/api/cases/{caseId}"));
        Assert.Equal(("running", "held"), (waiting["status"]!.ToString(), waiting["leaveState"]!.ToString()));
        await Ok(app.As("hr").PostAsJsonAsync($"/api/cases/{caseId}/nodes/hr-check/complete", new { values = new JsonObject { ["人資確認結果"] = "核准" } }));
        var done = await Ok(app.As("applicant").GetAsync($"/api/cases/{caseId}"));
        Assert.Equal(("completed", "approved"), (done["status"]!.ToString(), done["leaveState"]!.ToString()));

        // 有表單在用就不能刪；再改流程，表單在重新讀取之前還是舊的
        Assert.Equal(HttpStatusCode.Conflict, (await designer.DeleteAsync($"/api/flows/own/{id}")).StatusCode);
        flow["revision"] = 1;
        flow["name"] = "改過的名字";
        Assert.Equal("第 2 版", (await Ok(designer.PutAsJsonAsync($"/api/flows/own/{id}", flow)))["flowVersion"]!.ToString());
        Assert.Equal("第 1 版", (await Ok(designer.GetAsync($"/api/forms/{formId}")))["flow"]!["flowVersion"]!.ToString());
    }

    [Fact]
    public async Task Stale_edits_other_people_and_broken_flows_are_refused()
    {
        var designer = app.As("designer");
        Assert.Equal(HttpStatusCode.Forbidden, (await app.As("hr").PostAsJsonAsync("/api/flows/own", Simple())).StatusCode);
        var id = (await Ok(designer.PostAsJsonAsync("/api/flows/own", Simple())))["versionId"]!.GetValue<int>();
        var edit = Simple("第一個人改的");
        edit["revision"] = 1;
        await Ok(designer.PutAsJsonAsync($"/api/flows/own/{id}", edit));
        Assert.Equal(HttpStatusCode.Conflict, (await designer.PutAsJsonAsync($"/api/flows/own/{id}", edit)).StatusCode);

        // 主站不通時，清單仍列得出自己的和內建的
        var list = await Ok(designer.GetAsync("/api/flows"));
        Assert.True(list["stale"]!.GetValue<bool>());
        Assert.Contains(list["items"]!.AsArray(), f => f!["flowName"]!.ToString() == "第一個人改的");
        Assert.Contains(list["items"]!.AsArray(), f => f!["flowName"]!.ToString() == "請假簽核");

        async Task Refused(Action<JsonObject> spoil)
        {
            var bad = Simple();
            spoil(bad);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await designer.PostAsJsonAsync("/api/flows/own", bad)).StatusCode);
        }
        await Refused(f => f["name"] = " ");
        await Refused(f => f["nodes"] = new JsonArray());
        await Refused(f => f["edges"]!.AsArray().Add(Edge("a", "nowhere")));
        await Refused(f => f["nodes"]!.AsArray().Add(Node("a", "重複", 1)));
        await Refused(f => f["edges"]!.AsArray().Add(Edge("s", "a", If("x", "like", "y"))));

        await Ok(designer.DeleteAsync($"/api/flows/own/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, (await designer.GetAsync($"/api/flows/own/{id}")).StatusCode);
    }

    [Fact]
    public async Task Check_points_out_what_is_wrong_with_the_drawing()
    {
        async Task<List<string>> Codes(Action<JsonObject> change)
        {
            var flow = Simple();
            change(flow);
            return [.. (await Ok(app.As("designer").PostAsJsonAsync("/api/flows/check", flow))).AsArray().Select(i => i!["code"]!.ToString())];
        }
        Assert.Empty(await Codes(_ => { }));
        Assert.Contains("no-exit", await Codes(f => f["nodes"]!.AsArray().Add(Node("b", "沒接線", 1))));
        Assert.Contains("unreachable", await Codes(f => f["nodes"]!.AsArray().Add(Node("b", "沒接線", 1))));
        Assert.Contains("not-a-number", await Codes(f => f["edges"]!.AsArray().Add(Edge("s", "e", If("天數", ">", "很多")))));
        Assert.Contains("no-field", await Codes(f => f["edges"]!.AsArray().Add(Edge("s", "e", If("", "=", "1")))));
        Assert.Contains("always-taken", await Codes(f => f["edges"]!.AsArray().Add(Edge("a", "e"))));
        Assert.Contains("same-name", await Codes(f => { f["nodes"]!.AsArray().Add(Node("b", "主管簽核", 1)); f["edges"]!.AsArray().Add(Edge("b", "e")); }));
    }
}
