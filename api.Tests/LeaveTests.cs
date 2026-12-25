using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Bpm.Api.Forms;
using Bpm.Api.Flow;
using Bpm.Api.Identity;
using Bpm.Api.Seed;
using Microsoft.Extensions.Configuration;

namespace Bpm.Api.Tests;

public class LeaveTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private async Task<JsonObject> Get(string user, string url) => (await app.As(user).GetFromJsonAsync<JsonObject>(url))!;

    private async Task<int> FormId() =>
        (await app.As("designer").GetFromJsonAsync<JsonArray>("/api/forms"))!.Single(f => f!["name"]!.ToString() == "請假申請")!["id"]!.GetValue<int>();

    private Task<HttpResponseMessage> Sign(int id, string user, string node, string field, string result) =>
        app.As(user).PostAsJsonAsync($"/api/cases/{id}/nodes/{node}/complete", new { values = new JsonObject { [field] = result } });

    [Fact]
    public void Leave_form_has_no_publish_issue()
    {
        var roles = new RoleDirectory(new ConfigurationBuilder().AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json")).Build());
        var (form, flow) = DemoForm.BuildLeave(roles);
        Assert.Empty(FormChecker.Check(Json.Read<FormSchema>(form.SchemaJson), flow, Json.Read<FlowBinding>(form.BindingJson), roles.Ids).Select(i => i.Message));
    }

    [Theory]
    [InlineData(0.5, "核准", null, "登記請假")]
    [InlineData(3, "核准", null, "登記請假")]
    [InlineData(3.5, "核准", "核准", "登記請假")]
    [InlineData(5, "核准", "駁回", "駁回通知")]
    [InlineData(5, "駁回", null, "駁回通知")]
    public async Task Each_branch_ends_where_it_should(double days, string manager, string? director, string last)
    {
        var values = new JsonObject
        {
            ["假別"] = "特休", ["請假期間"] = new JsonObject { ["start"] = "2027-01-04", ["end"] = "2027-01-08" }, ["請假天數"] = days, ["請假事由"] = "返鄉",
        };
        var res = await app.As("applicant").PostAsJsonAsync("/api/cases", new { formId = await FormId(), values, submit = true });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        var id = (await res.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<int>();

        // 還沒輪到處長，連案件都看不到
        Assert.Equal(HttpStatusCode.NotFound, (await Sign(id, "director", "leave-manager", "主管簽核結果", "核准")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Sign(id, "manager", "leave-manager", "主管簽核結果", manager)).StatusCode);
        if (director is not null) Assert.Equal(HttpStatusCode.NoContent, (await Sign(id, "director", "leave-director", "處長簽核結果", director)).StatusCode);

        var c = await Get("designer", $"/api/cases/{id}");
        var done = c["nodes"]!.AsArray().Where(n => n!["state"]!.ToString() == "done").Select(n => n!["name"]!.ToString()).ToList();
        Assert.Contains(last, done);
        Assert.Contains("結束", done);
        Assert.DoesNotContain(last == "登記請假" ? "駁回通知" : "登記請假", done);
        Assert.Equal(director is not null, done.Contains("處長簽核"));
    }

    [Fact]
    public async Task Built_in_flow_can_be_linked_while_main_site_is_down()
    {
        var designer = app.As("designer");
        var created = (await (await designer.PostAsJsonAsync("/api/forms", new { name = "自己做的請假單" })).Content.ReadFromJsonAsync<JsonObject>())!;
        var detail = await Get("designer", $"/api/forms/{created["id"]}");
        var res = await designer.PostAsJsonAsync($"/api/forms/{created["id"]}/flow", new { versionId = -1, refresh = false, revision = detail["revision"]!.GetValue<int>() });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        Assert.Equal("請假簽核", (await res.Content.ReadFromJsonAsync<JsonObject>())!["flow"]!["flowName"]!.ToString());
    }
}
