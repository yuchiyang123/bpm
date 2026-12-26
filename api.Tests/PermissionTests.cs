using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;

namespace Bpm.Api.Tests;

/// <summary>誰能申請、誰看得到案件、誰看得到某個欄位的內容。重點是看不到的內容不能出現在任何回應裡。</summary>
public class PermissionTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private const string Secret = "這個人不可靠";

    private static JsonObject Field(string key, string type, string[]? stages = null, object? readers = null, object? props = null, object? options = null, object? visibleWhen = null) => Obj(new
    { id = $"c-{key}", type, key, label = key, width = 12, stages, readers, props, options, visibleWhen });
    private static JsonObject Obj(object o) => JsonNode.Parse(Json.Write(o))!.AsObject();
    private static readonly object[] YesNo = [new { value = "核准", label = "核准" }, new { value = "駁回", label = "駁回" }];
    private static readonly object Hidden = new { applicant = false, stages = Array.Empty<string>(), roles = new[] { "director" } };
    private static object When(string field, string op, string value) => new { @operator = "AND", leaves = new[] { new { field, op, value } }, groups = Array.Empty<object>() };

    private async Task<JsonObject> Ok(HttpResponseMessage r) { var text = await r.Content.ReadAsStringAsync(); Assert.True(r.IsSuccessStatusCode, text); return text.Length == 0 ? [] : JsonNode.Parse(text)!.AsObject(); }

    /// <summary>主管簽核（填內部評語和風險分數）→ 分數高的先經過加強審查 → 回到申請人確認 → 結束。</summary>
    private async Task<(int Id, JsonObject Form)> Form(object? access = null, JsonObject[]? extra = null, string? titleKey = null, bool publish = true, object? secret = null)
    {
        var d = app.As("designer");
        object N(string id, string name, int type) => new { id, stageName = name, type, positionX = 0, positionY = 0, rules = id == "extra" ? new[] { new { sort = 0, condition = When("風險分數", ">=", "500077"), action = new { type = 1, targetUser = 0, message = "高風險通知" } } } : [] };
        object E(string a, string b, object? condition = null) => new { sourceNodeId = a, targetNodeId = b, condition };
        var flow = await Ok(await d.PostAsJsonAsync("/api/flows/own", new
        {
            name = "權限測試", nodes = new[] { N("s", "開始", 0), N("boss", "主管簽核", 1), N("extra", "加強審查", 1), N("back", "申請人確認", 1), N("e", "結束", -1) },
            edges = new[] { E("s", "boss"), E("boss", "extra", When("風險分數", ">=", "500077")), E("boss", "back", When("風險分數", "=", "1")), E("extra", "back"), E("back", "e") },
        }));
        var form = await Ok(await d.PostAsJsonAsync("/api/forms", new { name = $"權限{Guid.NewGuid():N}" }));
        var id = form["id"]!.GetValue<int>();
        var linked = await Ok(await d.PostAsJsonAsync($"/api/forms/{id}/flow", new { versionId = flow["versionId"]!.GetValue<int>(), refresh = false, revision = form["revision"]!.GetValue<int>() }));
        JsonObject[] fields =
        [
            Field("事由", "text"), Field("內部評語", "text", ["boss"], secret ?? Hidden), Field("風險分數", "number", ["boss"], secret ?? Hidden), Field("內部附件", "file", ["boss"], secret ?? Hidden),
            Field("給申請人的話", "text", ["boss"]), Field("高風險說明", "text", ["back"], visibleWhen: When("風險分數", ">=", "500077")), Field("確認", "radio", ["back"], options: YesNo), .. extra ?? [],
        ];
        object Stage(string mode, string? roleId = null) => new { mode, roleId };
        await Ok(await d.PutAsJsonAsync($"/api/forms/{id}", new
        {
            name = $"權限{id}", schema = new { titleKey, components = fields }, revision = linked["revision"]!.GetValue<int>(), access,
            binding = new { fieldMap = new Dictionary<string, string> { ["風險分數"] = "風險分數" }, stages = new Dictionary<string, object> { ["boss"] = Stage("manual", "manager"), ["extra"] = Stage("auto"), ["back"] = Stage("manual", "@applicant") } },
        }));
        if (publish) await Ok(await d.PostAsync($"/api/forms/{id}/publish", null));
        return (id, linked);
    }

    private async Task<int> Submit(int form, string user = "applicant") =>
        (await Ok(await app.As(user).PostAsJsonAsync("/api/cases", new { formId = form, values = new { 事由 = "買桌子" }, submit = true })))["id"]!.GetValue<int>();

    private Task<HttpResponseMessage> Complete(int id, string node, string user, object values) => app.As(user).PostAsJsonAsync($"/api/cases/{id}/nodes/{node}/complete", new { values });

    private async Task<string> Upload(string user)
    {
        using var body = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes("%PDF-1.4 test")) { Headers = { ContentType = new MediaTypeHeaderValue("application/pdf") } }, "file", "secret.pdf" } };
        return (await Ok(await app.As(user).PostAsync("/api/files", body)))["id"]!.ToString();
    }

    [Fact]
    public async Task Applicant_never_receives_what_the_manager_wrote_even_when_the_case_comes_back()
    {
        var (form, _) = await Form();
        var id = await Submit(form);
        var file = await Upload("manager");
        await Ok(await Complete(id, "boss", "manager", new { 內部評語 = Secret, 風險分數 = 734142, 給申請人的話 = "請補資料", 內部附件 = new[] { new { id = file, name = "secret.pdf", size = 13 } } }));

        // 回到申請人手上：他能處理，但整個回應裡沒有評語、分數、附件、條件和通知
        var text = await app.As("applicant").GetStringAsync($"/api/cases/{id}");
        foreach (var leak in new[] { Secret, "內部評語", "風險分數", "734142", "500077", "高風險通知", "secret.pdf", file, "readers" }) Assert.DoesNotContain(leak, text);
        Assert.Contains("請補資料", text);
        Assert.Contains("高風險說明", text); // 條件成立的欄位照樣要填，但不說為什麼
        var c = JsonNode.Parse(text)!;
        Assert.True(c["nodes"]!.AsArray().Single(n => n!["nodeId"]!.ToString() == "back")!["canHandle"]!.GetValue<bool>());
        Assert.Equal(HttpStatusCode.NotFound, (await app.As("applicant").GetAsync($"/api/files/{file}")).StatusCode);
        Assert.DoesNotContain("風險", await (await app.As("applicant").PostAsJsonAsync("/api/calc", new { caseId = id, nodeId = "back", values = new { } })).Content.ReadAsStringAsync());

        // 填的人、流程管理員：填的人看得到；流程管理員看得到案件，但不在名單上就看不到內容
        Assert.Contains(Secret, await app.As("manager").GetStringAsync($"/api/cases/{id}"));
        Assert.Equal(HttpStatusCode.OK, (await app.As("manager").GetAsync($"/api/files/{file}")).StatusCode);
        Assert.DoesNotContain(Secret, await app.As("designer").GetStringAsync($"/api/cases/{id}"));
        Assert.Equal(HttpStatusCode.NotFound, (await app.As("designer").GetAsync($"/api/files/{file}")).StatusCode);

        // 只有申請人能處理自己的那一關
        Assert.Equal(HttpStatusCode.Forbidden, (await Complete(id, "back", "manager", new { 確認 = "核准" })).StatusCode);
        Assert.Contains((await app.As("applicant").GetFromJsonAsync<JsonArray>("/api/todos"))!, t => t!["caseId"]!.GetValue<int>() == id);
        await Ok(await Complete(id, "back", "applicant", new { 確認 = "核准", 高風險說明 = "已補", 內部評語 = "偷改" }));
        Assert.Contains(Secret, await app.As("manager").GetStringAsync($"/api/cases/{id}"));
        Assert.Equal("completed", JsonNode.Parse(await app.As("applicant").GetStringAsync($"/api/cases/{id}"))!["status"]!.ToString());
    }

    [Fact]
    public async Task Stuck_reason_does_not_tell_the_hidden_value()
    {
        var (form, _) = await Form();
        var id = await Submit(form);
        await Ok(await Complete(id, "boss", "manager", new { 內部評語 = Secret })); // 沒填分數，兩條路都不成立
        var mine = await app.As("applicant").GetStringAsync($"/api/cases/{id}");
        Assert.Equal("stuck", JsonNode.Parse(mine)!["status"]!.ToString());
        Assert.DoesNotContain("風險分數", mine);
        Assert.Contains("風險分數", await app.As("manager").GetStringAsync($"/api/cases/{id}"));
    }

    [Fact]
    public async Task Role_readers_see_it_but_not_when_they_are_the_applicant()
    {
        var watch = new { roles = new[] { "director" }, departments = Array.Empty<string>(), people = Array.Empty<object>() };
        var (form, _) = await Form(new { watch });
        async Task<string> Seen(string applicant)
        {
            var id = await Submit(form, applicant);
            await Ok(await Complete(id, "boss", "manager", new { 內部評語 = Secret, 風險分數 = 1 }));
            return await app.As("director").GetStringAsync($"/api/cases/{id}");
        }
        Assert.Contains(Secret, await Seen("applicant"));
        Assert.DoesNotContain(Secret, await Seen("director")); // 同一個處長，自己是申請人就看不到
    }

    [Fact]
    public async Task Only_the_chosen_people_can_find_open_and_submit_the_form()
    {
        object Who(string[]? roles = null, string[]? departments = null, object[]? people = null) => new { apply = new { roles = roles ?? [], departments = departments ?? [], people = people ?? [] } };
        async Task<bool> Can(int form, string user)
        {
            var listed = (await app.As(user).GetFromJsonAsync<JsonArray>("/api/apply"))!.Any(f => f!["id"]!.GetValue<int>() == form);
            HttpStatusCode[] codes = [(await app.As(user).GetAsync($"/api/apply/{form}")).StatusCode, (await app.As(user).PostAsJsonAsync("/api/calc", new { formId = form, values = new { } })).StatusCode,
                (await app.As(user).PostAsJsonAsync("/api/cases", new { formId = form, values = new { 事由 = "x" }, submit = true })).StatusCode];
            Assert.All(codes, x => Assert.Equal(listed ? HttpStatusCode.OK : HttpStatusCode.NotFound, x));
            return listed;
        }
        var byDepartment = (await Form(Who(departments: ["業務部"]))).Id;
        Assert.True(await Can(byDepartment, "applicant"));
        Assert.False(await Can(byDepartment, "legal"));
        var byPerson = (await Form(Who(people: [new { id = "A012", name = "沈柏勳" }]))).Id;
        Assert.True(await Can(byPerson, "legal"));
        Assert.False(await Can(byPerson, "applicant"));
        var byRole = (await Form(Who(roles: ["finance"]))).Id;
        Assert.True(await Can(byRole, "finance"));
        Assert.False(await Can(byRole, "designer"));
        Assert.False(await Can((await Form(Who())).Id, "applicant")); // 一個都沒選就是沒有人
    }

    [Fact]
    public async Task Draft_cannot_be_sent_after_the_permission_is_taken_away()
    {
        var (form, _) = await Form();
        var draft = (await Ok(await app.As("applicant").PostAsJsonAsync("/api/cases", new { formId = form, values = new { 事由 = "先存" }, submit = false })))["id"]!.GetValue<int>();
        var f = (await app.As("designer").GetFromJsonAsync<JsonObject>($"/api/forms/{form}"))!;
        f["access"] = Obj(new { apply = new { roles = new[] { "legal" }, departments = Array.Empty<string>(), people = Array.Empty<object>() } });
        await Ok(await app.As("designer").PutAsJsonAsync($"/api/forms/{form}", f));
        Assert.Equal(HttpStatusCode.Forbidden, (await app.As("applicant").PutAsJsonAsync($"/api/cases/{draft}/draft", new { values = new { 事由 = "送" }, submit = true })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await app.As("applicant").GetAsync($"/api/cases/{draft}")).StatusCode);
    }

    [Fact]
    public async Task Watchers_can_look_but_not_sign_and_others_see_nothing()
    {
        var (form, _) = await Form(new { watch = new { roles = new[] { "audit" }, departments = Array.Empty<string>(), people = Array.Empty<object>() } });
        var id = await Submit(form);
        Assert.Equal(HttpStatusCode.OK, (await app.As("audit").GetAsync($"/api/cases/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Complete(id, "boss", "audit", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.As("legal").GetAsync($"/api/cases/{id}")).StatusCode);
    }

    /// <summary>查得到的管道要一致：清單、搜尋、件數、單據分類、內容、流程圖和附件。</summary>
    private async Task<bool> Finds(string user, int form, int id)
    {
        var c = app.As(user);
        var opened = (await c.GetAsync($"/api/cases/{id}")).StatusCode;
        Assert.Contains(opened, new[] { HttpStatusCode.OK, HttpStatusCode.NotFound });
        var seen = opened == HttpStatusCode.OK;
        foreach (var url in new[] { $"/api/cases?form={form}", $"/api/cases?q=BPM-{id:00000}" })
        {
            var page = (await c.GetFromJsonAsync<JsonObject>(url))!;
            Assert.Equal(seen, page["items"]!.AsArray().Any(x => x!["id"]!.GetValue<int>() == id));
            Assert.Equal(seen, page["total"]!.GetValue<int>() > 0);
            Assert.Equal(seen, page["forms"]!.AsArray().Any(x => x!["id"]!.GetValue<int>() == form));
        }
        return seen;
    }
    private static object Group(string[]? roles = null, string[]? departments = null) => new { roles = roles ?? [], departments = departments ?? [], people = Array.Empty<object>() };

    [Fact]
    public async Task Lookup_can_be_limited_to_the_same_department()
    {
        // 申請人在業務部；江宜庭也是，簡立群在採購部
        var (form, _) = await Form(new { watchDepartment = Group(departments: ["業務部", "採購部"]) });
        var id = await Submit(form);
        Assert.True(await Finds("intake", form, id));
        Assert.False(await Finds("procurement", form, id));
        Assert.False(await Finds("legal", form, id));
        Assert.Equal(HttpStatusCode.Forbidden, (await Complete(id, "boss", "intake", new { })).StatusCode);
        // 草稿誰都不能查
        var draft = (await Ok(await app.As("applicant").PostAsJsonAsync("/api/cases", new { formId = form, values = new { 事由 = "先存" }, submit = false })))["id"]!.GetValue<int>();
        Assert.Equal(HttpStatusCode.NotFound, (await app.As("intake").GetAsync($"/api/cases/{draft}")).StatusCode);
    }

    [Fact]
    public async Task Managers_can_look_up_everyone_below_them_when_the_form_allows_it()
    {
        var (form, _) = await Form(new { watchTeam = true });
        var id = await Submit(form);
        Assert.True(await Finds("director", form, id)); // 主管的主管
        Assert.True(await Finds("ceo", form, id));
        Assert.False(await Finds("cfo", form, id));
        Assert.False(await Finds("intake", form, id)); // 同事
        var (plain, _) = await Form();
        Assert.False(await Finds("director", plain, await Submit(plain)));
    }

    [Fact]
    public async Task Handlers_lose_sight_of_the_case_after_their_part_when_the_form_says_so()
    {
        var (form, _) = await Form(new { handlersOnlyWhileWaiting = true });
        var id = await Submit(form);
        Assert.True(await Finds("manager", form, id));
        await Ok(await app.As("manager").PostAsJsonAsync($"/api/cases/{id}/nodes/boss/signers", new { people = new[] { "A012" }, reason = "看一下" }));
        Assert.True(await Finds("legal", form, id));
        var signer = (await app.As("legal").GetFromJsonAsync<JsonObject>($"/api/cases/{id}"))!["nodes"]!.AsArray().SelectMany(n => n!["signers"]!.AsArray()).Single()!["id"]!;
        await Ok(await app.As("legal").PostAsJsonAsync($"/api/cases/{id}/signers/{signer}/answer", new { agree = true }));
        Assert.False(await Finds("legal", form, id));
        var file = await Upload("manager");
        await Ok(await Complete(id, "boss", "manager", new { 內部評語 = "x", 風險分數 = 1, 給申請人的話 = "好", 內部附件 = new[] { new { id = file } } }));
        Assert.False(await Finds("manager", form, id));
        Assert.True(await Finds("applicant", form, id));
        Assert.True(await Finds("designer", form, id));

        // 沒有設的表單，經手過的人還是查得到
        var (plain, _) = await Form();
        var other = await Submit(plain);
        await Ok(await Complete(other, "boss", "manager", new { 風險分數 = 1 }));
        Assert.True(await Finds("manager", plain, other));

        // 撤回之後就不算輪到他了
        var gone = await Submit(form);
        await Ok(await app.As("applicant").PostAsync($"/api/cases/{gone}/withdraw", null));
        Assert.Equal(HttpStatusCode.NotFound, (await app.As("manager").GetAsync($"/api/cases/{gone}")).StatusCode);
    }

    [Fact]
    public async Task Checker_points_out_settings_that_leak()
    {
        var hide = new { applicant = false, stages = new[] { "不存在" }, roles = Array.Empty<string>() };
        var (form, _) = await Form(titleKey: "事由", publish: false, secret: hide, extra: [Field("分數加倍", "number", ["back"], props: new { calc = new { kind = "formula", expr = "風險分數 * 2" } })]);
        var codes = (await app.As("designer").GetFromJsonAsync<JsonArray>($"/api/forms/{form}/check"))!.Select(i => i!["code"]!.ToString()).ToHashSet();
        Assert.Superset(new HashSet<string> { "bad-readers", "calc-leak", "show-leak" }, codes);
        var (title, _) = await Form(titleKey: "祕密標題", publish: false, extra: [Field("祕密標題", "text", readers: Hidden)]);
        Assert.Contains((await app.As("designer").GetFromJsonAsync<JsonArray>($"/api/forms/{title}/check"))!, i => i!["code"]!.ToString() == "title-leak"); // 標題會出現在列表上
    }

    [Fact]
    public async Task Only_designers_read_the_department_list_and_import_flows()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await app.As("applicant").GetAsync("/api/departments")).StatusCode);
        Assert.Contains("業務部", await app.As("designer").GetStringAsync("/api/departments"));
        using var body = new MultipartFormDataContent { { new StringContent("<x/>"), "file", "a.bpmn" } };
        Assert.Equal(HttpStatusCode.Forbidden, (await app.As("applicant").PostAsync("/api/flows/bpmn", body)).StatusCode);
    }

    [Theory]
    [InlineData("POST", "/api/cases", """{"formId":1,"submit":true}""")]
    [InlineData("POST", "/api/calc", """{"formId":1}""")]
    [InlineData("POST", "/api/cases", """{"formId":1,"values":{"事由":"0001-01-01"},"submit":false}""", true)]
    [InlineData("POST", "/api/forms", """{"name":"x","schema":{"components":null}}""")]
    [InlineData("POST", "/api/forms", """{"name":"x","schema":{"components":[null]}}""")]
    public async Task Incomplete_requests_get_a_message_instead_of_a_crash(string method, string url, string body, bool fine = false)
    {
        var res = await app.As("designer").SendAsync(new(new(method), url) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        var text = await res.Content.ReadAsStringAsync();
        Assert.True((int)res.StatusCode is >= 400 and < 500 || fine && res.IsSuccessStatusCode, $"{res.StatusCode} {text}");
        if (!res.IsSuccessStatusCode) Assert.NotEmpty(JsonNode.Parse(text)!["message"]!.ToString());
    }
}
