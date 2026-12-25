using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Bpm.Api.Flow;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Bpm.Api.Seed;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace Bpm.Api.Tests;

/// <summary>請假：自動算天數、額度、直屬主管、代理人、銷假。每個測試用自己的員工，互不影響。</summary>
public class LeaveTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private const string Ok = "核准", No = "駁回";

    private async Task<JsonObject> Get(string user, string url) => (await app.As(user).GetFromJsonAsync<JsonObject>(url))!;

    private async Task<int> FormId(string name) =>
        (await app.As("designer").GetFromJsonAsync<JsonArray>("/api/forms"))!.Single(f => f!["name"]!.ToString() == name)!["id"]!.GetValue<int>();

    private static JsonObject Leave(string start, string end, string type = "annual", string? from = null, string? to = null) => new()
    {
        ["假別"] = new JsonObject { ["id"] = type }, ["請假期間"] = new JsonObject { ["start"] = start, ["startTime"] = from, ["end"] = end, ["endTime"] = to }, ["請假事由"] = "測試",
        ["請假天數"] = 0.1, // 竄改天數沒有用，後端會重算
    };

    private async Task<HttpResponseMessage> Send(string user, JsonObject values, string form = "請假申請") =>
        await app.As(user).PostAsJsonAsync("/api/cases", new { formId = await FormId(form), values, submit = true });

    private async Task<int> Submit(string user, JsonObject values, string form = "請假申請")
    {
        var res = await Send(user, values, form);
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<int>();
    }

    private async Task<JsonObject> Errors(string user, JsonObject values, string form = "請假申請")
    {
        var res = await Send(user, values, form);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        return (await res.Content.ReadFromJsonAsync<JsonObject>())!["errors"]?.AsObject() ?? [];
    }

    private async Task<HttpStatusCode> Sign(int id, string user, string result, string node = "leave-manager", string field = "主管簽核結果") =>
        (await app.As(user).PostAsJsonAsync($"/api/cases/{id}/nodes/{node}/complete", new { values = new JsonObject { [field] = result } })).StatusCode;

    private async Task<decimal> Left(string user, string type = "annual") =>
        (await Get(user, "/api/leave/mine"))["types"]!.AsArray().Single(t => t!["id"]!.ToString() == type)!["leftDays"]!.GetValue<decimal>();

    /// <summary>1/1 到職，特休期間就剛好是每年 1/1 到 12/31，測試不受今天幾號影響。</summary>
    private async Task Hired(string id, string date)
    {
        var e = (await app.As("hr").GetFromJsonAsync<JsonObject>($"/api/company/employees?q={id}"))!["items"]!.AsArray().Single(x => x!["id"]!.ToString() == id)!.AsObject();
        e["hireDate"] = date;
        Assert.Equal(HttpStatusCode.NoContent, (await app.As("hr").PutAsJsonAsync($"/api/company/employees/{id}", e)).StatusCode);
    }

    private static string NextYear(string monthDay) => $"{DateTime.UtcNow.AddHours(8).Year + 1}-{monthDay}";

    /// <summary>從某天開始找連續 n 天都要上班的日期。</summary>
    private async Task<(string Start, string End)> Workdays(string employee, int n, int month)
    {
        var y = DateTime.UtcNow.AddHours(8).Year;
        var days = (await app.As("hr").GetFromJsonAsync<JsonArray>($"/api/company/roster?employeeId={employee}&year={y}&month={month}"))!;
        for (var i = 0; i + n <= days.Count; i++)
            if (days.Skip(i).Take(n).All(d => d!["kind"]!.ToString() == "work")) return (days[i]!["date"]!.ToString(), days[i + n - 1]!["date"]!.ToString());
        throw new InvalidOperationException("這個月沒有連續的工作日");
    }

    [Fact]
    public void Built_in_forms_have_no_publish_issue()
    {
        var roles = new RoleDirectory(new ConfigurationBuilder().AddJsonFile(Path.Combine(AppContext.BaseDirectory, "appsettings.json")).Build());
        foreach (var (form, flow) in new[] { DemoForm.BuildLeave(roles), DemoForm.BuildCancel(roles) })
            Assert.Empty(FormChecker.Check(Json.Read<FormSchema>(form.SchemaJson), flow, Json.Read<FlowBinding>(form.BindingJson), roles.Ids).Select(i => i.Message));
    }

    [Theory]
    [InlineData("A020", "applicant", 3, 3, Ok, null, "登記請假")]
    [InlineData("A022", "procurement", 4, 4, Ok, Ok, "登記請假")]
    [InlineData("A021", "intake", 5, 5, Ok, No, "駁回通知")]
    [InlineData("A024", "finance", 5, 6, No, null, "駁回通知")]
    public async Task Days_are_calculated_and_pick_the_branch(string employee, string user, int days, int month, string first, string? second, string last)
    {
        await Hired(employee, "2020-01-01");
        var (start, end) = await Workdays(employee, days, month);
        var before = await Left(user);
        var id = await Submit(user, Leave(start, end));
        var c = await Get("designer", $"/api/cases/{id}");
        Assert.Equal(days, c["data"]!["請假天數"]!.GetValue<decimal>());
        Assert.Equal(before - days, await Left(user)); // 送出就先保留

        var boss = (first: c["nodes"]!.AsArray().Single(n => n!["state"]!.ToString() == "waiting")!["assigneeId"]!.ToString(), 0).first;
        Assert.Equal(HttpStatusCode.NoContent, await Sign(id, boss, first));
        if (second is not null)
        {
            var upper = (await Get("designer", $"/api/cases/{id}"))["nodes"]!.AsArray().Single(n => n!["nodeId"]!.ToString() == "leave-director")!["assigneeId"]!.ToString();
            Assert.Equal("director", upper);
            Assert.Equal(HttpStatusCode.NoContent, await Sign(id, upper, second, "leave-director", "處長簽核結果"));
        }
        c = await Get("designer", $"/api/cases/{id}");
        Assert.Equal(("completed", last), (c["status"]!.ToString(), c["outcome"]!.ToString()));
        var approved = last == "登記請假";
        Assert.Equal(approved ? "approved" : "cancelled", c["leaveState"]!.ToString());
        Assert.Equal(approved ? before - days : before, await Left(user)); // 駁回就退還
    }

    [Fact]
    public async Task Only_the_applicants_own_manager_can_sign()
    {
        var id = await Submit("compliance", Leave(NextYear("06-01"), NextYear("06-01"), "personal"));
        Assert.Equal(HttpStatusCode.NotFound, await Sign(id, "manager", Ok)); // 同樣是主管角色，但不是他的主管
        Assert.Equal(HttpStatusCode.Forbidden, await Sign(id, "compliance", Ok));
        Assert.DoesNotContain(await Todos("manager"), t => t!["caseId"]!.GetValue<int>() == id);
        Assert.Contains(await Todos("director"), t => t!["caseId"]!.GetValue<int>() == id);
        Assert.Equal(HttpStatusCode.NoContent, await Sign(id, "director", Ok));
    }

    private async Task<JsonArray> Todos(string user) => (await app.As(user).GetFromJsonAsync<JsonArray>("/api/todos"))!;

    [Fact]
    public async Task Someone_without_a_manager_is_told_before_submitting()
    {
        var res = await Send("ceo", Leave(NextYear("06-01"), NextYear("06-01"), "personal"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Contains("直屬主管", await res.Content.ReadAsStringAsync());
        Assert.Empty((await Get("ceo", "/api/cases?mine=true"))["items"]!.AsArray()); // 沒有留下半張案件
    }

    [Fact]
    public async Task Refuses_overdraft_overlap_missing_proof_and_days_off()
    {
        // 滿一年 7 天：兩週超過
        await Hired("A026", $"{DateTime.UtcNow.AddHours(8).Year}-01-01");
        Assert.Contains("額度不夠", (await Errors("audit", Leave(NextYear("03-02"), NextYear("03-20"))))["假別"]!.ToString());
        Assert.Contains("附證明", (await Errors("audit", Leave(NextYear("06-01"), NextYear("06-01"), "sick")))["證明文件"]!.ToString());
        Assert.Contains("不需要請假", (await Errors("audit", Leave("2027-01-09", "2027-01-10", "personal")))["請假期間"]!.ToString());
        Assert.True((await Errors("audit", Leave(NextYear("06-01"), NextYear("06-01"), "maternity"))).ContainsKey("假別")); // 沒啟用的假別

        await Submit("audit", Leave("2027-07-01", "2027-07-01", "personal", "09:00", "12:00"));
        Assert.Contains("重疊", (await Errors("audit", Leave("2027-06-30", "2027-07-02", "personal")))["請假期間"]!.ToString());
        var afternoon = await Submit("audit", Leave("2027-07-01", "2027-07-01", "personal", "13:00", "15:00"));
        Assert.Equal(0.25m, (await Get("audit", $"/api/cases/{afternoon}"))["data"]!["請假天數"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Two_submissions_at_once_cannot_spend_the_same_quota()
    {
        await Hired("A012", "2026-01-01");
        // 法務滿一年有 7 天，同時送兩張各 4 天、日期不同的假
        var (a, b) = (Leave("2027-04-12", "2027-04-15"), Leave("2027-04-19", "2027-04-22"));
        var results = await Task.WhenAll(Send("legal", a), Send("legal", b));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity], results.Select(r => r.StatusCode).Order());
    }

    [Fact]
    public async Task Withdrawing_and_cancelling_give_the_quota_back()
    {
        await Hired("A025", "2020-01-01");
        var before = await Left("board");
        var first = await Submit("board", Leave(NextYear("06-01"), NextYear("06-01")));
        Assert.True((await app.As("board").PostAsync($"/api/cases/{first}/withdraw", null)).IsSuccessStatusCode);
        Assert.Equal("cancelled", (await Get("board", $"/api/cases/{first}"))["leaveState"]!.ToString());

        var y = DateTime.UtcNow.AddHours(8).Year;
        var (start, end) = await Workdays("A025", 2, 5);
        var id = await Submit("board", Leave(start, end));
        Assert.Equal(HttpStatusCode.NoContent, await Sign(id, "ceo", Ok));
        Assert.Equal(before - 2, await Left("board"));

        var record = (await Get("board", "/api/leave/mine"))["records"]!.AsArray().Single()!["id"]!.ToString();
        var values = new JsonObject { ["要取消的假"] = new JsonObject { ["id"] = record }, ["銷假原因"] = "行程取消" };
        Assert.True((await Errors("hr", (JsonObject)values.DeepClone(), "銷假申請")).ContainsKey("要取消的假")); // 別人的假不能銷

        var rejected = await Submit("board", (JsonObject)values.DeepClone(), "銷假申請");
        Assert.True((await Errors("board", (JsonObject)values.DeepClone(), "銷假申請")).ContainsKey("要取消的假")); // 已經在辦了
        Assert.Equal(HttpStatusCode.NoContent, await Sign(rejected, "ceo", No, "cancel-manager"));
        Assert.Equal(before - 2, await Left("board"));

        var again = await Submit("board", values, "銷假申請");
        Assert.Equal(HttpStatusCode.NoContent, await Sign(again, "ceo", Ok, "cancel-manager"));
        Assert.Equal(before, await Left("board"));
    }

    [Fact]
    public async Task Live_calculation_lists_the_days_taken_out()
    {
        var res = await app.As("applicant").PostAsJsonAsync("/api/calc", new { formId = await FormId("請假申請"), values = Leave("2027-02-03", "2027-02-11") });
        var r = (await res.Content.ReadFromJsonAsync<JsonObject>())!;
        Assert.Equal(2, r["values"]!["請假天數"]!.GetValue<decimal>()); // 2/3 和 2/11，中間是春節
        Assert.Equal(("業務部", "許文柏"), (r["values"]!["部門"]!.ToString(), r["values"]!["直屬主管"]!.ToString()));
        var parts = r["parts"]!["請假天數"]!.AsArray();
        Assert.Contains(parts, p => p!["name"]!.ToString() == "農曆除夕" && p["minutes"]!.GetValue<int>() == 0);
        Assert.Contains("，這次用 2 天", r["notes"]!["假別"]!.ToString());
    }

    [Fact]
    public async Task Draft_form_calculates_formula_condition_lookup_and_balance()
    {
        await Hired("A015", $"{DateTime.UtcNow.AddHours(8).Year - 1}-01-01"); // 滿一年，7 天
        var designer = app.As("designer");
        var created = (await (await designer.PostAsJsonAsync("/api/forms", new { name = "計算測試" })).Content.ReadFromJsonAsync<JsonObject>())!;
        static JsonObject C(string type, string key, JsonObject? calc = null, JsonArray? columns = null) =>
            new() { ["id"] = key, ["type"] = type, ["key"] = key, ["label"] = key, ["width"] = 12, ["props"] = new JsonObject { ["calc"] = calc }, ["columns"] = columns };
        JsonNode Case(string op, string value, string result) => new JsonObject
        {
            ["when"] = new JsonObject { ["operator"] = "AND", ["leaves"] = new JsonArray(new JsonObject { ["field"] = "總額", ["op"] = op, ["value"] = value }), ["groups"] = new JsonArray() }, ["value"] = result,
        };
        var schema = new JsonObject
        {
            ["components"] = new JsonArray(
                C("text", "級別", new() { ["kind"] = "when", ["cases"] = new JsonArray(Case(">", "1000", "高"), Case(">", "100", "中")), ["else"] = "低" }), // 排在它用到的欄位前面也要算得到
                C("currency", "總額", new() { ["kind"] = "formula", ["expr"] = "SUM(明細.金額) * 倍數" }),
                C("number", "倍數"), C("leavetype", "假別"), C("employee", "對象"),
                C("number", "剩餘", new() { ["kind"] = "balance", ["typeKey"] = "假別" }),
                C("text", "對象部門", new() { ["kind"] = "lookup", ["of"] = "對象", ["field"] = "department" }),
                C("table", "明細", null, new JsonArray(new JsonObject { ["key"] = "金額", ["label"] = "金額", ["type"] = "currency" }))),
        };
        var saved = await designer.PutAsJsonAsync($"/api/forms/{created["id"]}", new { name = "計算測試", description = "", schema, binding = new { fieldMap = new { }, stages = new { } }, revision = created["revision"]!.GetValue<int>() });
        Assert.True(saved.IsSuccessStatusCode, await saved.Content.ReadAsStringAsync());
        var values = new JsonObject
        {
            ["倍數"] = 3, ["明細"] = new JsonArray(new JsonObject { ["金額"] = 100 }, new JsonObject { ["金額"] = 250.5 }), ["假別"] = new JsonObject { ["id"] = "annual" }, ["對象"] = new JsonObject { ["id"] = "A024" },
        };
        var body = new { draftId = created["id"]!.GetValue<int>(), values };
        var res = await designer.PostAsJsonAsync("/api/calc", body);
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        var r = (await res.Content.ReadFromJsonAsync<JsonObject>())!["values"]!;
        Assert.Equal(1051.5m, r["總額"]!.GetValue<decimal>());
        Assert.Equal(("高", "財務處", 7m), (r["級別"]!.ToString(), r["對象部門"]!.ToString(), r["剩餘"]!.GetValue<decimal>()));
        Assert.Equal(HttpStatusCode.Forbidden, (await app.As("applicant").PostAsJsonAsync("/api/calc", body)).StatusCode); // 設計中的表單別人不能算
    }

    [Fact]
    public async Task Built_in_flow_can_be_linked_while_main_site_is_down()
    {
        var designer = app.As("designer");
        var created = (await (await designer.PostAsJsonAsync("/api/forms", new { name = "自己做的請假單" })).Content.ReadFromJsonAsync<JsonObject>())!;
        var res = await designer.PostAsJsonAsync($"/api/forms/{created["id"]}/flow", new { versionId = -1, refresh = false, revision = created["revision"]!.GetValue<int>() });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        Assert.Equal("請假簽核", (await res.Content.ReadFromJsonAsync<JsonObject>())!["flow"]!["flowName"]!.ToString());
    }
}

/// <summary>會改到組織的測試，各自用新的資料庫。</summary>
public class OrganizationTests : IDisposable
{
    private readonly ApiFactory _app = new();
    public void Dispose() => _app.Dispose();

    private async Task<int> Form(string name) => (await _app.As("designer").GetFromJsonAsync<JsonArray>("/api/forms"))!.Single(f => f!["name"]!.ToString() == name)!["id"]!.GetValue<int>();

    private async Task<int> Leave(string user, DateOnly start, DateOnly end)
    {
        var values = new JsonObject { ["假別"] = new JsonObject { ["id"] = "personal" }, ["請假期間"] = new JsonObject { ["start"] = $"{start:yyyy-MM-dd}", ["end"] = $"{end:yyyy-MM-dd}" }, ["請假事由"] = "測試" };
        var res = await _app.As(user).PostAsJsonAsync("/api/cases", new { formId = await Form("請假申請"), values, submit = true });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<int>();
    }

    private Task<HttpResponseMessage> Sign(int id, string user) =>
        _app.As(user).PostAsJsonAsync($"/api/cases/{id}/nodes/leave-manager/complete", new { values = new JsonObject { ["主管簽核結果"] = "核准" } });

    private async Task<HttpResponseMessage> Edit(string id, Action<JsonObject> change)
    {
        var e = (await _app.As("hr").GetFromJsonAsync<JsonObject>($"/api/company/employees?q={id}"))!["items"]!.AsArray().Single()!.DeepClone().AsObject();
        change(e);
        return await _app.As("hr").PutAsJsonAsync($"/api/company/employees/{id}", e);
    }

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));

    [Fact]
    public async Task Delegate_signs_only_while_delegated_and_the_record_says_so()
    {
        var id = await Leave("applicant", new(2027, 6, 1), new(2027, 6, 1));
        Assert.Equal(HttpStatusCode.NotFound, (await Sign(id, "manager2")).StatusCode);
        Assert.True((await Edit("A010", e => { e["delegateFrom"] = $"{Today.AddDays(-1):yyyy-MM-dd}"; e["delegateTo"] = $"{Today.AddDays(1):yyyy-MM-dd}"; })).IsSuccessStatusCode);
        var todo = (await _app.As("manager2").GetFromJsonAsync<JsonArray>("/api/todos"))!.Single(t => t!["caseId"]!.GetValue<int>() == id)!;
        Assert.Equal("代理許文柏", todo["roleName"]!.ToString());
        Assert.Equal(HttpStatusCode.NoContent, (await Sign(id, "manager2")).StatusCode);

        await Edit("A010", e => { e["delegateFrom"] = null; e["delegateTo"] = null; });
        var c = (await _app.As("manager2").GetFromJsonAsync<JsonObject>($"/api/cases/{id}"))!; // 代理結束後，自己簽過的還看得到
        Assert.Contains(c["events"]!.AsArray(), e => e!["actorName"]?.ToString() == "葉佳穎（代理許文柏）");
    }

    [Fact]
    public async Task Delegate_cannot_sign_their_own_leave()
    {
        await Edit("A010", e => { e["delegateId"] = "A020"; e["delegateFrom"] = $"{Today:yyyy-MM-dd}"; });
        var id = await Leave("applicant", new(2027, 6, 1), new(2027, 6, 1));
        Assert.Equal(HttpStatusCode.Forbidden, (await Sign(id, "applicant")).StatusCode);
    }

    [Fact]
    public async Task Changing_the_manager_moves_waiting_cases()
    {
        var id = await Leave("applicant", new(2027, 6, 1), new(2027, 6, 1));
        Assert.True((await Edit("A020", e => e["managerId"] = "A011")).IsSuccessStatusCode);
        Assert.NotEqual(HttpStatusCode.NoContent, (await Sign(id, "manager")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Sign(id, "manager2")).StatusCode);
    }

    [Fact]
    public async Task Managers_cannot_form_a_loop_and_only_hr_can_edit()
    {
        var res = await Edit("A001", e => e["managerId"] = "A020");
        Assert.Contains("繞成一圈", await res.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await _app.As("manager").GetAsync("/api/company/employees")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _app.As("manager").PostAsync("/api/import/employees", new MultipartFormDataContent { { new StringContent("x"), "file", "a.csv" } })).StatusCode);
    }

    [Fact]
    public async Task Changing_the_calendar_leaves_submitted_cases_alone()
    {
        var id = await Leave("applicant", new(2027, 6, 1), new(2027, 6, 2));
        Assert.True((await _app.As("hr").PutAsJsonAsync("/api/company/calendar", new { date = "2027-06-02", isWorkday = false, name = "公司旅遊" })).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Sign(id, "manager")).StatusCode);
        Assert.Equal(2, (await _app.As("applicant").GetFromJsonAsync<JsonObject>($"/api/cases/{id}"))!["data"]!["請假天數"]!.GetValue<decimal>());
        var other = await Leave("intake", new(2027, 6, 1), new(2027, 6, 2));
        Assert.Equal(1, (await _app.As("intake").GetFromJsonAsync<JsonObject>($"/api/cases/{other}"))!["data"]!["請假天數"]!.GetValue<decimal>());
    }
}

public class ImportTests : IDisposable
{
    private readonly ApiFactory _app = new();
    public void Dispose() => _app.Dispose();

    private async Task<JsonObject> Import(string kind, byte[] bytes, bool commit = false, object? mapping = null, string name = "a.csv", HttpStatusCode expect = HttpStatusCode.OK)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", name } };
        if (mapping is not null) form.Add(new StringContent(Json.Write(mapping)), "mapping");
        var res = await _app.As("hr").PostAsync($"/api/import/{kind}?commit={(commit ? "true" : "false")}", form);
        Assert.True(expect == res.StatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonObject>())!;
    }

    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

    private const string Messy = """
        測試股份有限公司,,,,,
        員工名冊,,製表日：115/1/1,,,
        工 號,員工姓名,所屬單位,直屬主管（姓名）,到職日期,緊急聯絡電話
        Ｂ００１,林  大明,研發部,,103/5/6,02-1234
        B002,"陳, 小華",研發部,B001 林 大明,2020.7.1,
        B003,黃小美,研發部,林 大明,1090801,0912
        """;

    [Fact]
    public async Task Messy_file_is_cleaned_previewed_then_committed()
    {
        var p = await Import("employees", Utf8(Messy));
        Assert.Equal((3, 3, 0, 3), (p["headerRow"]!.GetValue<int>(), p["added"]!.GetValue<int>(), p["errorCount"]!.GetValue<int>(), p["total"]!.GetValue<int>()));
        Assert.Equal("工 號", p["mapping"]!["columns"]!["id"]!.ToString());
        Assert.Empty((await _app.As("hr").GetFromJsonAsync<JsonObject>("/api/company/employees?q=B00"))!["items"]!.AsArray()); // 預覽沒有寫入

        var mapping = new { columns = p["mapping"]!["columns"], custom = new[] { "緊急聯絡電話" } };
        await Import("employees", Utf8(Messy), commit: true, mapping);
        var people = (await _app.As("hr").GetFromJsonAsync<JsonObject>("/api/company/employees?q=B00"))!["items"]!.AsArray();
        Assert.Equal(["林 大明", "陳, 小華", "黃小美"], people.Select(e => e!["name"]!.ToString()));
        Assert.Equal([null, "B001", "B001"], people.Select(e => e!["managerId"]?.ToString()));
        Assert.Equal(["2014-05-06", "2020-07-01", "2020-08-01"], people.Select(e => e!["hireDate"]!.ToString()));
        Assert.Equal("02-1234", people[0]!["custom"]!["緊急聯絡電話"]!.ToString());

        var again = await Import("employees", Utf8(Messy)); // 記得上次的對應，內容沒變就不動
        Assert.True(again["remembered"]!.GetValue<bool>());
        Assert.Equal((0, 0, 3), (again["added"]!.GetValue<int>(), again["updated"]!.GetValue<int>(), again["same"]!.GetValue<int>()));
        Assert.Equal("緊急聯絡電話", again["mapping"]!["custom"]!.AsArray().Single()!.ToString());
    }

    [Fact]
    public async Task Any_error_stops_the_whole_batch_and_says_where()
    {
        var csv = Utf8("員工編號,姓名,主管,到職日,狀態\nC001,正常人,,2024/1/1,在職\nC002,,,2024/1/1,在職\nC003,日期錯,找不到的人,2024/13/1,在職\nC001,重複,,,在職\nC005,狀態錯,,,不知道\n");
        var p = await Import("employees", csv);
        var errors = p["errors"]!.AsArray().Select(e => $"{e!["row"]}|{e["column"]}").ToList();
        Assert.Equal(new[] { "3|姓名", "4|到職日", "4|主管", "5|員工編號", "6|在職狀態" }.Order(), errors.Select(e => e.Replace("直屬主管", "主管")).Order());
        await Import("employees", csv, commit: true, expect: HttpStatusCode.UnprocessableEntity);
        Assert.Empty((await _app.As("hr").GetFromJsonAsync<JsonObject>("/api/company/employees?q=C00"))!["items"]!.AsArray());
    }

    [Fact]
    public async Task Reads_big5_grants_and_does_not_double_them()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var csv = Encoding.GetEncoding(950).GetBytes("工號,假別,可休天數,生效日,到期日\nA020,補休,3天,2027/1/1,2027/12/31\n");
        Assert.Equal(1, (await Import("grants", csv, commit: true))["added"]!.GetValue<int>());
        Assert.Equal(1, (await Import("grants", csv))["same"]!.GetValue<int>());
        var grants = (await _app.As("hr").GetFromJsonAsync<JsonObject>("/api/company/grants?employeeId=A020"))!["grants"]!.AsArray();
        Assert.Equal(3, grants.Single(g => g!["note"]!.ToString() == "匯入")!["days"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Government_calendar_and_roster_import()
    {
        var csv = Utf8("\uFEFF西元日期,星期,是否放假,備註\r\n20280101,六,2,開國紀念日\r\n20280102,日,2,\r\n20280103,一,0,\r\n20280108,六,0,補行上班\r\n");
        var r = await Import("calendar", csv, commit: true);
        Assert.Equal((2, 2), (r["added"]!.GetValue<int>(), r["same"]!.GetValue<int>()));
        var days = (await _app.As("hr").GetFromJsonAsync<JsonArray>("/api/company/calendar?year=2028"))!;
        Assert.Equal([false, true], days.Select(d => d!["isWorkday"]!.GetValue<bool>()));

        await Import("roster", Utf8("姓名,日期,班別\n周以安,2028/1/8,休\n周以安,2028/1/9,大夜班\n"), commit: true);
        var month = (await _app.As("hr").GetFromJsonAsync<JsonArray>("/api/company/roster?employeeId=A020&year=2028&month=1"))!;
        Assert.Equal(("off", "N"), (month[7]!["kind"]!.ToString(), month[8]!["shiftId"]!.ToString()));
    }

    [Fact]
    public async Task Reads_a_real_excel_file()
    {
        var p = await Import("employees", MakeXlsx(), name: "名冊.xlsx");
        Assert.Equal((1, 0), (p["added"]!.GetValue<int>(), p["errorCount"]!.GetValue<int>()));
        Assert.Equal(["E001", "王 小明", "2024-01-05"], p["preview"]![0]!["cells"]!.AsArray().Select(x => x!.ToString()));
    }

    /// <summary>最小的 xlsx：文字用 inlineStr，到職日是套了日期格式的數字。</summary>
    private static byte[] MakeXlsx()
    {
        using var m = new MemoryStream();
        using (var zip = new System.IO.Compression.ZipArchive(m, System.IO.Compression.ZipArchiveMode.Create))
        {
            void Add(string name, string xml) { using var w = new StreamWriter(zip.CreateEntry(name).Open()); w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + xml); }
            const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", ct = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
            Add("[Content_Types].xml", $"<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"{ct}sheet.main+xml\"/><Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"{ct}worksheet+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"{ct}styles+xml\"/></Types>");
            Add("_rels/.rels", $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"{rel}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Add("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"r1\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"r2\" Type=\"{rel}/styles\" Target=\"styles.xml\"/></Relationships>");
            Add("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{rel}\"><sheets><sheet name=\"A\" sheetId=\"1\" r:id=\"r1\"/></sheets></workbook>");
            Add("xl/styles.xml", $"<styleSheet xmlns=\"{main}\"><fonts count=\"1\"><font/></fonts><fills count=\"1\"><fill/></fills><borders count=\"1\"><border/></borders><cellXfs count=\"2\"><xf numFmtId=\"0\"/><xf numFmtId=\"14\" applyNumberFormat=\"1\"/></cellXfs></styleSheet>");
            static string T(string at, string v) => $"<c r=\"{at}\" t=\"inlineStr\"><is><t>{v}</t></is></c>";
            Add("xl/worksheets/sheet1.xml", $"<worksheet xmlns=\"{main}\"><sheetData><row r=\"1\">{T("A1", "工號")}{T("B1", "姓名")}{T("C1", "到職日")}</row><row r=\"2\">{T("A2", "E001")}{T("B2", "王　小明")}<c r=\"C2\" s=\"1\"><v>45296</v></c></row></sheetData></worksheet>");
        }
        return m.ToArray();
    }

    private static int N(JsonObject r, string key) => r[key]!.GetValue<int>();
    private async Task<JsonObject> Person(string id) => (await _app.As("hr").GetFromJsonAsync<JsonObject>($"/api/company/employees?q={id}"))!["items"]!.AsArray().Single(e => e!["id"]!.ToString() == id)!.AsObject();

    // 以下的欄位和排法照網路上公開的真實範本，人名是假的

    [Fact]
    public async Task International_hris_export_with_split_names_manager_mail_and_remarks()
    {
        var csv = Utf8("""
            Build Your Employee Data File,,,,,,
            Employee ID,First Name,Last Name,Work Email,Manager Email,Job Title,Date of Joining,End Date,Employee Status
            1235,Emma,Akin,emma@example.com,adam@example.com,VP,11/14/2011,,On Leave
            1234,Adam,Rose,adam@example.com,,CEO,4/2/2013,,Active
            1236,小美,黃,mei@example.com,Adam Rose,Designer,3/4/2020,1/31/2021,Active
            ,,,,,,,,
            Instructions,,,,,,,,
            """);
        var p = await Import("employees", csv, commit: true);
        Assert.Equal((3, 0), (N(p, "added"), N(p, "errorCount")));
        Assert.Contains(p["notes"]!.AsArray(), n => n!.ToString().Contains("月/日/年"));
        Assert.Contains(p["notes"]!.AsArray(), n => n!.ToString().Contains("說明或合計"));
        var emma = await Person("1235");
        Assert.Equal(("Emma Akin", "1234", "2011-11-14", "VP"), (emma["name"]!.ToString(), emma["managerId"]!.ToString(), emma["hireDate"]!.ToString(), emma["title"]!.ToString()));
        var gone = await Person("1236");
        Assert.Equal(("黃小美", "1234", false), (gone["name"]!.ToString(), gone["managerId"]!.ToString(), gone["active"]!.GetValue<bool>()));
    }

    [Fact]
    public async Task Ambiguous_dates_are_asked_not_guessed()
    {
        var csv = Utf8("工號,姓名,到職日\nD1,甲,03/04/2020\n");
        var p = await Import("employees", csv);
        Assert.True(p["askDateOrder"]!.GetValue<bool>());
        Assert.Equal(1, N(p, "errorCount"));
        await Import("employees", csv, commit: true, new { dateOrder = "dayFirst" });
        Assert.Equal("2020-04-03", (await Person("D1"))["hireDate"]!.ToString());
    }

    [Fact]
    public async Task Bad_rows_can_be_skipped_and_unknown_managers_left_blank()
    {
        var csv = Utf8("工號,姓名,主管,到職日\nS1,甲,老闆,2024/1/1\nS2,乙,S3,2024/1/1\nS3,丙,,2024/13/1\nS4,丁,,2024/1/1\n");
        var p = await Import("employees", csv);
        Assert.Equal((2, 1), (N(p, "errorCount"), N(p, "missingRefs")));
        await Import("employees", csv, commit: true, expect: HttpStatusCode.UnprocessableEntity);

        var some = await Import("employees", csv, commit: true, new { skipBad = true, blankRefs = true });
        // S3 日期錯被略過；乙的主管就是 S3，所以先留空
        Assert.Equal((3, 1), (N(some, "added"), N(some, "skipped")));
        Assert.Null((await Person("S1"))["managerId"]);
        Assert.Null((await Person("S2"))["managerId"]);
        // 要不要略過不會記住，下次還是從嚴
        Assert.True(N(await Import("employees", csv), "errorCount") > 0);
    }

    [Fact]
    public async Task Same_problem_is_listed_once_with_a_count()
    {
        var p = await Import("employees", Utf8("工號,姓名,主管\n" + string.Concat(Enumerable.Range(1, 60).Select(i => $"M{i},人{i},外部老闆\n"))));
        Assert.Equal((60, 60), (N(p, "errorCount"), N(p["errors"]!.AsArray().Single()!.AsObject(), "count")));
    }

    [Fact]
    public async Task Monthly_grid_roster_with_the_companys_own_codes()
    {
        var csv = Utf8("""
            ,2027.9月班表,,,,,,,,
            工號,姓名,1,2,3,4,5,6,7,8
            ,,三,四,五,六,日,一,二,三
            A020,周以安,1,2,X,1,全,,1,常0900-1800
            A021,江宜庭,1,1,1,休,例,1,1,1
            """);
        var p = await Import("roster", csv);
        var unknown = p["unknown"]!.AsArray().Single()!;
        Assert.Equal("shift", unknown["field"]!.ToString());
        Assert.Equal(["1", "2", "全"], unknown["values"]!.AsArray().Select(v => v!["value"]!.ToString()).Order(StringComparer.Ordinal));

        var values = new { shift = new Dictionary<string, string> { ["1"] = "D", ["2"] = "N", ["全"] = "skip" } };
        var done = await Import("roster", csv, commit: true, new { values });
        Assert.Equal((0, 14), (N(done, "errorCount"), N(done, "added")));
        Assert.Contains(done["unknown"]![0]!["values"]!.AsArray(), v => v!["value"]!.ToString() == "1" && v["to"]!.ToString() == "D"); // 選錯了還能改
        var month = (await _app.As("hr").GetFromJsonAsync<JsonArray>("/api/company/roster?employeeId=A020&year=2027&month=9"))!;
        Assert.Equal(["D", "N", null, "D"], month.Take(4).Select(d => d!["shiftId"]?.ToString()));
        Assert.Equal([true, true, true, true, false, false, true, true], month.Take(8).Select(d => d!["scheduled"]!.GetValue<bool>()));
        Assert.Equal(0, N(await Import("roster", csv), "errorCount")); // 代號記住了
    }

    [Fact]
    public async Task Roster_without_a_month_asks_and_crosses_months()
    {
        var csv = Utf8("工號,26,27,28,29,30,31,1,2\nA020,D,D,D,D,D,D,休,D\n");
        Assert.True((await Import("roster", csv))["askMonth"]!.GetValue<bool>());
        await Import("roster", csv, commit: true, new { month = "2027-08" });
        var month = (await _app.As("hr").GetFromJsonAsync<JsonArray>("/api/company/roster?employeeId=A020&year=2027&month=9"))!;
        Assert.Equal((true, "off", "D"), (month[0]!["scheduled"]!.GetValue<bool>(), month[0]!["kind"]!.ToString(), month[1]!["shiftId"]!.ToString()));
    }

    [Theory]
    [InlineData("工號,假別,剩餘時數\nA020,補休,24", 3)]
    [InlineData("工號,假別,剩餘天數\nA020,補休,24小時", 3)]
    [InlineData("工號,假別,剩餘天數\nA020,補休,3天4小時", 3.5)]
    [InlineData("工號,假別,剩餘天數\nA020,補休,3", 3)]
    public async Task Hours_are_not_read_as_days(string csv, decimal days)
    {
        await Import("grants", Utf8(csv), commit: true);
        var grants = (await _app.As("hr").GetFromJsonAsync<JsonObject>("/api/company/grants?employeeId=A020"))!["grants"]!.AsArray();
        Assert.Equal(days, grants.Single(g => g!["note"]!.ToString() == "匯入")!["days"]!.GetValue<decimal>());
    }

    [Fact]
    public async Task Leading_zero_lost_in_excel_still_finds_the_person()
    {
        await Import("employees", Utf8("工號,姓名\n0012,零一二\n"), commit: true);
        Assert.Equal(0, N(await Import("roster", Utf8("工號,日期,班別\n12,2027/9/1,D\n")), "errorCount"));
        Assert.Contains((await Import("employees", Utf8("工號,姓名\n12,零一二\n")))["notes"]!.AsArray(), n => n!.ToString().Contains("0012"));
    }

    [Fact]
    public async Task Broken_files_are_refused()
    {
        await Import("employees", [0x50, 0x4B, 1, 2, 3], name: "a.xlsx", expect: HttpStatusCode.UnprocessableEntity);
        await Import("employees", Utf8("a"), name: "a.exe", expect: HttpStatusCode.UnprocessableEntity);
        await Import("employees", Utf8("員工編號,姓名\n"), expect: HttpStatusCode.UnprocessableEntity);
        await Import("nothing", Utf8("a\nb"), expect: HttpStatusCode.NotFound);
    }
}

public class FeatureTests
{
    [Fact]
    public async Task Without_the_leave_feature_old_cases_finish_but_new_ones_are_refused()
    {
        using var app = new ApiFactory { KeepData = true };
        var forms = (await app.As("designer").GetFromJsonAsync<JsonArray>("/api/forms"))!;
        var formId = forms.Single(f => f!["name"]!.ToString() == "請假申請")!["id"]!.GetValue<int>();
        var body = new { formId, submit = true, values = new JsonObject { ["假別"] = new JsonObject { ["id"] = "personal" }, ["請假期間"] = new JsonObject { ["start"] = "2027-06-01", ["end"] = "2027-06-01" }, ["請假事由"] = "測試" } };
        var id = (await (await app.As("applicant").PostAsJsonAsync("/api/cases", body)).Content.ReadFromJsonAsync<JsonObject>())!["id"]!.GetValue<int>();
        app.Dispose();

        using var off = new ApiFactory { Root = app.Root, Features = { ["leave"] = false } };
        var refused = await off.As("applicant").PostAsJsonAsync("/api/cases", body);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Contains("請假額度", await refused.Content.ReadAsStringAsync());
        Assert.Contains((await off.As("designer").GetFromJsonAsync<JsonArray>($"/api/forms/{formId}/check"))!, i => i!["code"]!.ToString() == "no-feature");
        Assert.Equal(HttpStatusCode.Forbidden, (await off.As("applicant").GetAsync("/api/leave/mine")).StatusCode);
        var sign = await off.As("manager").PostAsJsonAsync($"/api/cases/{id}/nodes/leave-manager/complete", new { values = new JsonObject { ["主管簽核結果"] = "核准" } });
        Assert.Equal(HttpStatusCode.NoContent, sign.StatusCode);
        Assert.Equal("approved", (await off.As("applicant").GetFromJsonAsync<JsonObject>($"/api/cases/{id}"))!["leaveState"]!.ToString());
    }

    [Fact]
    public void Features_need_the_ones_they_build_on()
    {
        Company.Features With(params string[] on) => new(new ConfigurationBuilder().AddInMemoryCollection(on.Select(k => KeyValuePair.Create($"Features:{k}", (string?)"true"))).Build());
        Assert.Empty(With("leave", "calendar").On);
        Assert.Equal(["calc", "calendar", "leave"], With("leave", "calendar", "calc").On.Order());
    }
}
