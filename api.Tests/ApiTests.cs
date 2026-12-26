using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace Bpm.Api.Tests;

/// <summary>整個後端跑起來測：真的 SQLite、真的 HTTP、內建的示範表單。</summary>
public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public string Root { get; init; } = Path.Combine(Path.GetTempPath(), "bpm-tests", Guid.NewGuid().ToString("N"));
    public string AuthMode { get; init; } = "DevSwitch";
    /// <summary>關掉之後留著資料，讓另一個設定不同的後端接著用。</summary>
    public bool KeepData { get; init; }
    public Dictionary<string, bool> Features { get; init; } = [];
    public Action<IWebHostBuilder>? Setup { get; init; }

    protected override void ConfigureWebHost(IWebHostBuilder b)
    {
        b.UseSetting("Storage:Root", Root);
        b.UseSetting("Auth:Mode", AuthMode);
        foreach (var (name, on) in Features) b.UseSetting($"Features:{name}", on ? "true" : "false");
        b.UseSetting("FlowApi:BaseUrl", "http://127.0.0.1:9/"); // 主站不通也要能運作
        Setup?.Invoke(b);
    }

    public HttpClient As(string user)
    {
        var c = CreateClient();
        c.DefaultRequestHeaders.Add("X-Dev-User", user);
        return c;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        // 防毒軟體會短暫抓著剛寫完的檔案；兩秒後還刪不掉就是真的有連線沒關
        for (var i = 0; !KeepData && Directory.Exists(Root); i++)
            try { Directory.Delete(Root, true); } catch (IOException) when (i < 20) { Thread.Sleep(100); }
    }
}

public class ApiTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private static readonly Dictionary<string, string> RoleUser = new()
    {
        ["intake"] = "intake", ["procurement"] = "procurement", ["compliance"] = "compliance", ["legal"] = "legal", ["security"] = "security",
        ["finance"] = "finance", ["manager"] = "manager", ["director"] = "director", ["cfo"] = "cfo", ["ceo"] = "ceo", ["board"] = "board", ["audit"] = "audit",
    };

    private static JsonObject Values(Dictionary<string, string>? input = null)
    {
        var v = new JsonObject { ["主旨"] = "測試案件", ["供應商名稱"] = "測試商行", ["出差期間"] = new JsonObject { ["start"] = "2026-12-01", ["end"] = "2026-12-03" }, ["目的地"] = "東京" };
        foreach (var (k, x) in ProcurementFlow.File_.Defaults.Concat(input ?? []))
            v[k.Replace(" ", "")] = k switch { "申請金額" => decimal.Parse(x), "緊急案件" => x == "是", _ => x };
        return v;
    }

    [Fact]
    public async Task Old_records_keep_their_dates_only_when_switching_users_is_on()
    {
        var c = app.As("applicant");
        c.DefaultRequestHeaders.Add("X-Dev-Time", "2018-03-05T09:30:00+01:00");
        var form = (await c.GetFromJsonAsync<JsonArray>("/api/apply"))![0]!["id"]!.GetValue<int>();
        var id = (await (await c.PostAsJsonAsync("/api/cases", new { formId = form, submit = false, values = new { } })).Content.ReadFromJsonAsync<JsonNode>())!["id"];
        Assert.Equal("2018-03-05T08:30:00Z", (await app.As("applicant").GetFromJsonAsync<JsonNode>($"/api/cases/{id}"))!["createdAt"]!.ToString()[..19] + "Z");
    }

    private async Task<int> Submit(JsonObject values, string user = "applicant")
    {
        var res = await app.As(user).PostAsJsonAsync("/api/cases", new { formId = 1, values, submit = true });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<int>();
    }

    private async Task<JsonObject> Get(int id, string user = "designer") => (await app.As(user).GetFromJsonAsync<JsonObject>($"/api/cases/{id}"))!;

    private Task<HttpResponseMessage> Handle(int id, string stage, string user, JsonObject? values = null) =>
        app.As(user).PostAsJsonAsync($"/api/cases/{id}/nodes/{ProcurementFlow.Id(stage)}/complete", new { values = values ?? Values() });

    private static List<string> Stages(JsonObject c, string state) =>
        [.. c["nodes"]!.AsArray().Where(n => n!["state"]!.ToString() == state).Select(n => n!["name"]!.ToString())];

    private async Task<JsonObject> RunTo(int id, JsonObject values, string? stopAt = null)
    {
        for (var i = 0; i < 40; i++)
        {
            var c = await Get(id);
            var next = c["nodes"]!.AsArray().FirstOrDefault(n => n!["state"]!.ToString() == "waiting" && n["name"]!.ToString() != stopAt);
            if (next is null) return c;
            var res = await Handle(id, next["name"]!.ToString(), RoleUser[next["roleId"]!.ToString()], values);
            Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        }
        throw new InvalidOperationException("流程沒有停下來");
    }

    /// <summary>案例 24 漏填必填的申請類型，表單本身就會擋下來，另外測。</summary>
    public static TheoryData<string> Submittable => [.. ProcurementFlow.File_.Cases.Where(c => !c.Name.StartsWith("24 ")).Select(c => c.Name)];

    [Theory, MemberData(nameof(Submittable))]
    public async Task Case_runs_through_the_demo_form_to_the_end(string name)
    {
        var s = ProcurementFlow.File_.Cases.Single(c => c.Name == name);
        var values = Values(s.Input);
        var c = await RunTo(await Submit(values), values);
        Assert.Equal("completed", c["status"]!.ToString());
        Assert.Equal(s.Path.Order(), c["nodes"]!.AsArray().Select(n => n!["name"]!.ToString()).Order());
        var notices = c["events"]!.AsArray().Where(e => e!["type"]!.ToString() == "notice").Select(e => e!["message"]!.ToString()).ToList();
        Assert.All(s.Messages ?? [], m => Assert.Contains(m, notices));
        Assert.Single(c["events"]!.AsArray(), e => e!["type"]!.ToString() == "finished");
        Assert.EndsWith("Z", c["submittedAt"]!.ToJsonString().Trim('"'));
    }

    [Fact]
    public async Task Missing_required_field_is_rejected_with_the_field_name()
    {
        var values = Values();
        values["申請類型"] = null;
        var res = await app.As("applicant").PostAsJsonAsync("/api/cases", new { formId = 1, values, submit = true });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Equal("請選擇", (await res.Content.ReadFromJsonAsync<JsonObject>())!["errors"]!["申請類型"]!.ToString());
    }

    [Fact]
    public async Task Only_the_responsible_role_can_handle_a_stage()
    {
        var id = await Submit(Values());
        Assert.Equal(HttpStatusCode.Forbidden, (await Handle(id, "申請受理", "applicant")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Handle(id, "申請受理", "cfo")).StatusCode); // 還沒經手，連看都看不到
        Assert.Equal(HttpStatusCode.Forbidden, (await Handle(id, "申請受理", "designer")).StatusCode); // 看得到也不能代簽
        Assert.Equal(["申請受理"], Stages(await Get(id), "waiting"));
        Assert.Equal(HttpStatusCode.NoContent, (await Handle(id, "申請受理", "intake")).StatusCode);
    }

    [Fact]
    public async Task Two_people_on_the_same_stage_only_one_wins()
    {
        for (var round = 0; round < 5; round++)
        {
            var id = await Submit(Values());
            await RunTo(id, Values(), "主管簽核");
            var results = await Task.WhenAll(Handle(id, "主管簽核", "manager"), Handle(id, "主管簽核", "manager2"), Handle(id, "主管簽核", "manager"), Handle(id, "主管簽核", "manager2"));
            Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.NoContent));
            Assert.Equal(3, results.Count(r => r.StatusCode == HttpStatusCode.Conflict));
            var events = (await Get(id))["events"]!.AsArray();
            Assert.Single(events, e => e!["type"]!.ToString() == "completed" && e["nodeName"]!.ToString() == "主管簽核");
        }
    }

    [Fact]
    public async Task Parallel_reviewers_submitting_together_both_count_and_join_starts_once()
    {
        for (var round = 0; round < 5; round++)
        {
            var values = Values(ProcurementFlow.File_.Cases.Single(c => c.Name.StartsWith("12 ")).Input);
            var id = await Submit(values);
            foreach (var (stage, user) in new[] { ("申請受理", "intake"), ("供應商查核", "procurement"), ("供應商風險評級", "compliance") })
                Assert.Equal(HttpStatusCode.NoContent, (await Handle(id, stage, user, values)).StatusCode);
            Assert.Equal(3, Stages(await Get(id), "waiting").Count);

            var results = await Task.WhenAll(Handle(id, "採購審查", "procurement", values), Handle(id, "法務審查", "legal", values), Handle(id, "資安審查", "security", values));
            Assert.All(results, r => Assert.Equal(HttpStatusCode.NoContent, r.StatusCode));
            var c = await Get(id);
            Assert.Equal(["預算檢查"], Stages(c, "waiting"));
            Assert.Single(c["events"]!.AsArray(), e => e!["type"]!.ToString() == "autoPassed" && e["nodeName"]!.ToString() == "審查彙整");
        }
    }

    [Fact]
    public async Task Stage_cannot_change_what_the_applicant_filled()
    {
        var id = await Submit(Values());
        var tampered = Values(new() { ["申請金額"] = "1" });
        await Handle(id, "申請受理", "intake", tampered);
        Assert.Equal(30000, (await Get(id))["data"]!["申請金額"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Stuck_case_is_labelled_and_can_be_withdrawn()
    {
        // 表單多一個流程沒處理的類型，送出後會卡在案件分類
        var designer = app.As("designer");
        var form = (await designer.GetFromJsonAsync<JsonObject>("/api/forms/1"))!;
        var created = (await (await designer.PostAsJsonAsync("/api/forms", new { name = "會卡住的表單", schema = form["schema"] })).Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await designer.PostAsync($"/api/forms/{created["id"]}/publish", null)).StatusCode);

        var copy = (JsonObject)form["schema"]!.DeepClone();
        var type = Find(copy["components"]!.AsArray(), "申請類型")!;
        type["options"]!.AsArray().Add(new JsonObject { ["value"] = "其他", ["label"] = "其他" });
        var saved = await designer.PutAsJsonAsync("/api/forms/1", new { name = form["name"], description = form["description"], schema = copy, binding = form["binding"], revision = form["revision"] });
        Assert.True(saved.IsSuccessStatusCode);
        var stale = await designer.PutAsJsonAsync("/api/forms/1", new { name = "舊視窗", schema = copy, binding = form["binding"], revision = form["revision"] });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var before = await Submit(Values()); // 改過但還沒發布：案件仍用舊版本
        Assert.Equal(1, (await Get(before))["formNumber"]!.GetValue<int>());
        Assert.True((await designer.PostAsync("/api/forms/1/publish", null)).IsSuccessStatusCode);

        var values = Values(new() { ["申請類型"] = "其他" });
        var id = await Submit(values);
        await Handle(id, "申請受理", "intake", values);
        var c = await Get(id);
        Assert.Equal(("stuck", 2), (c["status"]!.ToString(), c["formNumber"]!.GetValue<int>()));
        var node = c["nodes"]!.AsArray().Single(n => n!["state"]!.ToString() == "stuck")!;
        Assert.Contains("申請類型 = 其他", node["reason"]!.ToString());

        Assert.Equal(HttpStatusCode.Forbidden, (await app.As("intake").PostAsync($"/api/cases/{id}/withdraw", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await app.As("applicant").PostAsync($"/api/cases/{id}/withdraw", null)).StatusCode);
        Assert.Equal("withdrawn", (await Get(id))["status"]!.ToString());

        // 發布新版之前送出的案件照舊版走完
        Assert.Equal("completed", (await RunTo(before, Values()))["status"]!.ToString());

        static JsonObject? Find(JsonArray list, string key) => list.OfType<JsonObject>()
            .Select(o => o["key"]?.ToString() == key ? o : (o["slots"] as JsonArray)?.OfType<JsonArray>().Select(s => Find(s, key)).FirstOrDefault(x => x is not null)).FirstOrDefault(x => x is not null);
    }

    [Fact]
    public async Task Drafts_are_private_and_become_cases()
    {
        var applicant = app.As("applicant");
        var res = await applicant.PostAsJsonAsync("/api/cases", new { formId = 1, values = new { 主旨 = "寫一半" }, submit = false });
        var id = (await res.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<int>();
        Assert.Equal(HttpStatusCode.NotFound, (await app.As("designer").GetAsync($"/api/cases/{id}")).StatusCode);
        Assert.Equal("draft", (await Get(id, "applicant"))["status"]!.ToString());
        Assert.True((await applicant.PutAsJsonAsync($"/api/cases/{id}/draft", new { values = Values(), submit = true })).IsSuccessStatusCode);
        Assert.Equal("running", (await Get(id, "applicant"))["status"]!.ToString());
        Assert.Equal(HttpStatusCode.Conflict, (await applicant.DeleteAsync($"/api/cases/{id}/draft")).StatusCode);
    }

    [Fact]
    public async Task Todos_and_list_follow_the_role()
    {
        var values = Values();
        values["主旨"] = "找得到_100%";
        var id = await Submit(values);
        Assert.Contains((await app.As("intake").GetFromJsonAsync<JsonArray>("/api/todos"))!, t => t!["caseId"]!.GetValue<int>() == id);
        Assert.Empty((await app.As("applicant").GetFromJsonAsync<JsonArray>("/api/todos"))!);
        var found = (await app.As("applicant").GetFromJsonAsync<JsonObject>($"/api/cases?q={Uri.EscapeDataString("_100%")}&status=running"))!;
        Assert.Equal(1, found["total"]!.GetValue<int>());
        Assert.Equal(["申請受理"], found["items"]![0]!["currentStages"]!.AsArray().Select(x => x!.ToString()));
    }

    private static MultipartFormDataContent Upload(string name, byte[] bytes)
    {
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue("text/html");
        return new() { { part, "file", name } };
    }

    [Fact]
    public async Task Files_are_checked_private_and_downloaded_as_attachments()
    {
        var applicant = app.As("applicant");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await applicant.PostAsync("/api/files", Upload("x.html", "<script>"u8.ToArray()))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await applicant.PostAsync("/api/files", Upload("x.png", "<script>"u8.ToArray()))).StatusCode);
        var res = await applicant.PostAsync("/api/files", Upload("../../報價.pdf", "%PDF-1.7 test"u8.ToArray()));
        var file = (await res.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal("報價.pdf", file["name"]!.ToString());

        var url = $"/api/files/{file["id"]}";
        Assert.Equal(HttpStatusCode.NotFound, (await app.As("intake").GetAsync(url)).StatusCode);
        var stolen = Values();
        stolen["附件"] = new JsonArray(file.DeepClone());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await app.As("manager").PostAsJsonAsync("/api/cases", new { formId = 1, values = stolen, submit = true })).StatusCode);

        await Submit((JsonObject)stolen.DeepClone());
        var download = await app.As("intake").GetAsync(url); // 案件走到收件窗口，就看得到附件
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("application/octet-stream", download.Content.Headers.ContentType!.MediaType);
        Assert.Equal("nosniff", download.Headers.GetValues("X-Content-Type-Options").Single());
    }

    [Fact]
    public async Task Simulation_matches_and_only_designers_can_design()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await app.As("applicant").GetAsync("/api/forms")).StatusCode);
        var s = ProcurementFlow.File_.Cases.Single(c => c.Name.StartsWith("20 "));
        var res = await app.As("designer").PostAsJsonAsync("/api/forms/1/simulate", new { values = Values(s.Input) });
        var sim = (await res.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal(s.Path, sim["steps"]!.AsArray().Select(x => x!["name"]!.ToString()));
        Assert.Equal("completed", sim["status"]!.ToString());
    }

    [Fact]
    public async Task Unreachable_main_site_gives_a_clear_error()
    {
        var designer = app.As("designer");
        var form = (await (await designer.PostAsJsonAsync("/api/forms", new { name = "主站不通" })).Content.ReadFromJsonAsync<JsonObject>())!;
        var link = await designer.PostAsJsonAsync($"/api/forms/{form["id"]}/flow", new { versionId = 999, refresh = true, revision = 1 });
        Assert.Equal(HttpStatusCode.BadGateway, link.StatusCode);
    }

    [Fact]
    public async Task Without_an_explicit_auth_mode_nobody_gets_in()
    {
        await using var locked = new ApiFactory { AuthMode = "None" };
        var c = locked.As("designer");
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/forms")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/cases")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/dev/users")).StatusCode);
        Assert.False((await c.GetFromJsonAsync<JsonElement>("/api/me")).GetProperty("isAuthenticated").GetBoolean());
    }
}
