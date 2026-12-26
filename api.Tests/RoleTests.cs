using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;

namespace Bpm.Api.Tests;

/// <summary>在畫面上設定誰有哪些角色。每個測試用自己的後端，才不會影響別人。</summary>
public class RoleTests
{
    private static Task<HttpResponseMessage> Put(ApiFactory app, string role, string[]? add = null, string[]? remove = null, string by = "designer") =>
        app.As(by).PutAsJsonAsync($"/api/role-members/{role}", new { add, remove });
    private static async Task<JsonNode> Get(ApiFactory app, string user, string url) => (await app.As(user).GetFromJsonAsync<JsonNode>(url))!;
    private static async Task<List<string>> RolesOf(ApiFactory app, string user) => [.. (await Get(app, user, "/api/me"))["roles"]!.AsArray().Select(r => r!.ToString())];
    private static async Task Ok(HttpResponseMessage r) => Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
    private static async Task<List<string>> Members(ApiFactory app, string role) =>
        [.. (await Get(app, "designer", "/api/role-members"))["roles"]!.AsArray().Single(r => r!["id"]!.ToString() == role)!["people"]!.AsArray().Select(p => p!["userId"]!.ToString())];
    private static async Task<HttpResponseMessage> Edit(ApiFactory app, string id, string by, Action<JsonObject> change)
    {
        var e = (await Get(app, "designer", $"/api/company/employees?q={id}"))["items"]!.AsArray().Single(x => x!["id"]!.ToString() == id)!.DeepClone().AsObject();
        change(e);
        return await app.As(by).PutAsJsonAsync($"/api/company/employees/{id}", e);
    }

    [Fact]
    public async Task Granting_and_removing_a_role_works_at_once_and_is_recorded()
    {
        await using var app = new ApiFactory();
        Assert.Empty(await RolesOf(app, "applicant"));
        await Ok(await Put(app, "legal", add: ["A020"]));
        Assert.Equal(["legal"], await RolesOf(app, "applicant"));
        Assert.Equal(["legal", "applicant"], await Members(app, "legal"));
        await Ok(await Put(app, "legal", add: ["A020"])); // 重複加不會多一筆
        await Ok(await Put(app, "legal", remove: ["applicant"]));
        Assert.Empty(await RolesOf(app, "applicant"));
        var log = (await Get(app, "designer", "/api/role-members"))["changes"]!.AsArray();
        Assert.Equal(["False 周以安 戴明哲", "True 周以安 戴明哲"], log.Select(c => $"{c!["added"]!.GetValue<bool>()} {c["name"]} {c["byName"]}"));
    }

    [Fact]
    public async Task New_holder_can_sign_what_was_already_waiting_and_the_old_one_cannot()
    {
        await using var app = new ApiFactory();
        var form = (await Get(app, "applicant", "/api/apply")).AsArray().Single(f => f!["id"]!.GetValue<int>() == 1)!["id"]!.GetValue<int>();
        var values = new JsonObject { ["主旨"] = "測試", ["供應商名稱"] = "測試商行", ["出差期間"] = new JsonObject { ["start"] = "2026-12-01", ["end"] = "2026-12-03" }, ["目的地"] = "東京" };
        foreach (var (k, x) in ProcurementFlow.File_.Defaults) values[k.Replace(" ", "")] = k switch { "申請金額" => decimal.Parse(x), "緊急案件" => x == "是", _ => x };
        var sent = await app.As("applicant").PostAsJsonAsync("/api/cases", new { formId = form, values, submit = true });
        await Ok(sent);
        var id = (await sent.Content.ReadFromJsonAsync<JsonNode>())!["id"]!.GetValue<int>();
        var node = (await Get(app, "designer", $"/api/cases/{id}"))["nodes"]!.AsArray().First(n => n!["state"]!.ToString() == "waiting")!;
        var role = node["roleId"]!.ToString();
        var old = await Members(app, role);

        Assert.Equal(HttpStatusCode.NotFound, (await app.As("audit").GetAsync($"/api/cases/{id}")).StatusCode);
        await Ok(await Put(app, role, remove: [.. old]));
        Assert.Equal(1, (await Get(app, "designer", "/api/role-members"))["roles"]!.AsArray().Single(r => r!["id"]!.ToString() == role)!["waiting"]!.GetValue<int>());
        await Ok(await Put(app, role, add: ["A026"]));
        foreach (var u in old) Assert.Empty((await Get(app, u, "/api/todos")).AsArray());
        Assert.NotEmpty((await Get(app, "audit", "/api/todos")).AsArray());
        var url = $"/api/cases/{id}/nodes/{node["id"] ?? node["nodeId"]}/complete";
        Assert.False((await app.As(old[0]).PostAsJsonAsync(url, new { values })).IsSuccessStatusCode);
        await Ok(await app.As("audit").PostAsJsonAsync(url, new { values }));
    }

    [Fact]
    public async Task Only_designers_can_see_or_set_roles()
    {
        await using var app = new ApiFactory();
        foreach (var u in new[] { "hr", "manager", "applicant" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await app.As(u).GetAsync("/api/role-members")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await Put(app, "designer", add: ["A014"], by: u)).StatusCode);
        }
        Assert.Equal(["hr"], await RolesOf(app, "hr"));
        Assert.Equal(HttpStatusCode.NotFound, (await Put(app, "nothing", add: ["A014"])).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Put(app, "legal", add: ["沒這個人"])).StatusCode);
    }

    [Fact]
    public async Task Last_designer_stays_even_when_two_remove_each_other_together()
    {
        await using var app = new ApiFactory();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Put(app, "designer", remove: ["designer"])).StatusCode);
        Assert.Equal(["designer"], await RolesOf(app, "designer"));
        await Ok(await Put(app, "designer", add: ["A014"]));
        var both = await Task.WhenAll(Put(app, "designer", remove: ["hr"]), Put(app, "designer", remove: ["designer"], by: "hr"));
        Assert.Contains(both, r => r.IsSuccessStatusCode);
        var left = new List<string>();
        foreach (var u in new[] { "designer", "hr" }) if ((await RolesOf(app, u)).Contains("designer")) left.Add(u);
        Assert.Single(left);
    }

    [Fact]
    public async Task Hr_cannot_take_a_role_by_changing_the_login_account()
    {
        await using var app = new ApiFactory();
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Edit(app, "A015", "hr", e => e["userId"] = "friend")).StatusCode);
        var file = new MultipartFormDataContent { { new StringContent("員工編號,姓名,登入帳號\nA015,戴明哲,friend\n"), "file", "a.csv" } };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await app.As("hr").PostAsync("/api/import/employees?commit=true", file)).StatusCode);
        Assert.Equal(["designer"], await Members(app, "designer"));
        // 沒有角色的人照樣能改；流程管理員改的時候角色跟著走
        await Ok(await Edit(app, "A020", "hr", e => e["userId"] = "applicant9"));
        await Ok(await Edit(app, "A012", "designer", e => e["userId"] = "legal9"));
        Assert.Equal(["legal9"], await Members(app, "legal"));
        Assert.Equal(["legal"], await RolesOf(app, "legal9"));
    }

    [Fact]
    public async Task People_who_left_lose_their_roles()
    {
        await using var app = new ApiFactory();
        await Ok(await Edit(app, "A012", "hr", e => e["active"] = false));
        Assert.Empty(await RolesOf(app, "legal"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Put(app, "audit", add: ["A012"])).StatusCode);
    }

    [Fact]
    public async Task Settings_survive_a_restart_and_config_admins_always_get_in()
    {
        var root = Path.Combine(Path.GetTempPath(), "bpm-tests", Guid.NewGuid().ToString("N"));
        await using (var first = new ApiFactory { Root = root, KeepData = true })
        {
            await Ok(await Put(first, "legal", remove: ["legal"]));
            await Ok(await Put(first, "designer", add: ["A014"], remove: ["designer"]));
        }
        await using var again = new ApiFactory { Root = root, Setup = b => b.UseSetting("Auth:Admins:0", "audit") };
        Assert.Empty(await RolesOf(again, "legal"));
        Assert.Empty(await RolesOf(again, "designer"));
        Assert.Contains("designer", await RolesOf(again, "audit"));
        Assert.Contains("designer", await RolesOf(again, "hr"));
    }
}
