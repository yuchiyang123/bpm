using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Bpm.Api.Tests;

/// <summary>指定某個人、表單裡選人、轉給別人、加簽、退回：誰能做、誰看得到、做完案件停在哪裡。</summary>
public class HandOverTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private static async Task<JsonObject> Ok(HttpResponseMessage r) { var text = await r.Content.ReadAsStringAsync(); Assert.True(r.IsSuccessStatusCode, text); return text.Length == 0 ? [] : JsonNode.Parse(text)!.AsObject(); }
    private static async Task Is(HttpStatusCode code, Task<HttpResponseMessage> call) { var r = await call; Assert.True(code == r.StatusCode, $"{r.StatusCode} {await r.Content.ReadAsStringAsync()}"); }
    private async Task<JsonObject> Get(string user, int id) => (await app.As(user).GetFromJsonAsync<JsonObject>($"/api/cases/{id}"))!;
    private Task<HttpResponseMessage> Post(string user, string url, object body) => app.As(user).PostAsJsonAsync($"/api/cases/{url}", body);
    private Task<HttpResponseMessage> Sign(string user, int id, string stage, object? values = null) => Post(user, $"{id}/nodes/{stage}/complete", new { values = values ?? new { } });
    private static string States(JsonObject c) => string.Join(" ", c["nodes"]!.AsArray().Select(n => $"{n!["nodeId"]}:{n["state"]}"));
    private static JsonNode Node(JsonObject c, string id) => c["nodes"]!.AsArray().Single(n => n!["nodeId"]!.ToString() == id)!;
    private async Task<List<string>> Todos(string user, int id) => [.. (await app.As(user).GetFromJsonAsync<JsonArray>("/api/todos"))!.Where(t => t!["caseId"]!.GetValue<int>() == id).Select(t => $"{t!["kind"]}:{t["nodeId"]}")];
    private static List<string> Events(JsonObject c, string type) => [.. c["events"]!.AsArray().Where(e => e!["type"]!.ToString() == type).Select(e => $"{e!["actorName"]}/{e["roleName"]}/{e["message"]}")];

    private static object Stage(string id, int type) => new { id, stageName = id, type, positionX = 0, positionY = 0, rules = Array.Empty<object>() };
    private static object Line(string from, string to) => new { sourceNodeId = from, targetNodeId = to };
    private static object Role(string id) => new { mode = "manual", roleId = id };

    /// <summary>開始 → 初審（收件）→ 複核（財務）和會辦（法務）同時 → 歸檔（採購）→ 結束。</summary>
    private async Task<(int Id, HttpResponseMessage Published)> Form(object? review = null, object? picker = null, bool leave = false)
    {
        var d = app.As("designer");
        var own = await Ok(await d.PostAsJsonAsync("/api/flows/own", new
        {
            name = "交接", nodes = new[] { Stage("開始", 0), Stage("初審", 1), Stage("複核", 1), Stage("會辦", 1), Stage("歸檔", 1), Stage("結束", -1) },
            edges = new[] { Line("開始", "初審"), Line("初審", "複核"), Line("初審", "會辦"), Line("複核", "歸檔"), Line("會辦", "歸檔"), Line("歸檔", "結束") },
        }));
        var form = await Ok(await d.PostAsJsonAsync("/api/forms", new { name = "交接" }));
        var linked = await Ok(await d.PostAsJsonAsync($"/api/forms/{form["id"]}/flow", new { versionId = own["versionId"]!.GetValue<int>(), refresh = false, revision = form["revision"]!.GetValue<int>() }));
        var components = new List<object> { new { id = "note", type = "text", key = "備註", label = "備註", width = 12, required = true }, new { id = "op", type = "text", key = "意見", label = "意見", width = 12, required = true, stages = new[] { "初審" } } };
        if (picker is not null) components.Add(picker);
        if (leave) components.AddRange([new { id = "t", type = "leavetype", key = "假別", label = "假別", width = 12, required = true }, new { id = "p", type = "period", key = "期間", label = "期間", width = 12, required = true }]);
        var binding = new
        {
            fieldMap = new { },
            stages = new Dictionary<string, object> { ["初審"] = Role("intake"), ["複核"] = review ?? Role("finance"), ["會辦"] = Role("legal"), ["歸檔"] = Role("procurement") },
            leave = leave ? new { action = "request", typeKey = "假別", periodKey = "期間", approvedNodeId = "初審" } : null,
        };
        await Ok(await d.PutAsJsonAsync($"/api/forms/{form["id"]}", new { name = "交接", schema = new { components }, binding, revision = linked["revision"]!.GetValue<int>() }));
        return (form["id"]!.GetValue<int>(), await d.PostAsync($"/api/forms/{form["id"]}/publish", null));
    }

    private async Task<int> Published(object? review = null, object? picker = null, bool leave = false) { var (id, r) = await Form(review, picker, leave); await Ok(r); return id; }
    private Task<HttpResponseMessage> Send(int form, object? values = null, string user = "applicant") => app.As(user).PostAsJsonAsync("/api/cases", new { formId = form, values = values ?? new { 備註 = "第一次" }, submit = true });
    private async Task<int> Case(int form, object? values = null, string user = "applicant") => (await Ok(await Send(form, values, user)))["id"]!.GetValue<int>();
    private async Task<int> AtReview() { var id = await Case(await Published()); await Ok(await Sign("intake", id, "初審", new { 意見 = "收" })); return id; }

    // ── 指定的人、表單裡選的人 ──

    private static object Person(string id, string name) => new { mode = "manual", roleId = "@person", personId = id, personName = name };
    private static object Picker(object? stages = null, bool required = true) => new { id = "who", type = "employee", key = "審核人", label = "審核人", width = 12, required, stages };
    private static readonly object ByField = new { mode = "manual", roleId = "@field", fieldKey = "審核人" };

    [Fact]
    public async Task Only_the_named_person_can_handle_the_stage()
    {
        var id = await Case(await Published(Person("A026", "梁庭瑜")));
        await Ok(await Sign("intake", id, "初審", new { 意見 = "收" }));
        var c = await Get("audit", id);
        Assert.Equal(("梁庭瑜", "true"), (Node(c, "複核")["roleName"]!.ToString(), Node(c, "複核")["canHandle"]!.ToJsonString()));
        Assert.Equal("梁庭瑜", c["stageRoles"]!["複核"]!.ToString());
        Assert.Equal(["handle:複核"], await Todos("audit", id));
        Assert.Empty(await Todos("finance", id));
        await Is(HttpStatusCode.NotFound, Sign("finance", id, "複核"));
        await Is(HttpStatusCode.Forbidden, Sign("legal", id, "複核"));
        await Ok(await Sign("audit", id, "複核"));
    }

    [Fact]
    public async Task A_named_person_never_signs_their_own_case()
    {
        var id = await Case(await Published(Person("A026", "梁庭瑜")), user: "audit");
        await Ok(await Sign("intake", id, "初審", new { 意見 = "收" }));
        Assert.Equal("陸承恩", Node(await Get("ceo", id), "複核")["roleName"]!.ToString()); // 改送直屬主管
        await Is(HttpStatusCode.Forbidden, Sign("audit", id, "複核"));
        await Ok(await Sign("ceo", id, "複核"));
    }

    [Fact]
    public async Task The_person_picked_on_the_form_handles_the_stage()
    {
        var form = await Published(ByField, Picker());
        await Is(HttpStatusCode.UnprocessableEntity, Send(form, new { 備註 = "x", 審核人 = new { id = "A020" } })); // 選自己
        var id = await Case(form, new { 備註 = "x", 審核人 = new { id = "A025" } });
        await Ok(await Sign("intake", id, "初審", new { 意見 = "收" }));
        Assert.Equal(["handle:複核"], await Todos("board", id));
        await Is(HttpStatusCode.NotFound, Sign("finance", id, "複核"));
        await Ok(await Sign("board", id, "複核"));
    }

    [Fact]
    public async Task A_stage_can_pick_who_comes_next_and_an_empty_choice_goes_to_the_manager()
    {
        var form = await Published(ByField, Picker(new[] { "初審" }, required: false));
        var first = await Case(form);
        await Is(HttpStatusCode.UnprocessableEntity, Sign("intake", first, "初審", new { 意見 = "收", 審核人 = new { id = "A020" } })); // 不能選申請人
        await Ok(await Sign("intake", first, "初審", new { 意見 = "收", 審核人 = new { id = "A025" } }));
        Assert.Equal(["handle:複核"], await Todos("board", first));
        var second = await Case(form);
        await Ok(await Sign("intake", second, "初審", new { 意見 = "收" }));
        Assert.Equal(["handle:複核"], await Todos("manager", second));
    }

    [Fact]
    public async Task Forms_that_do_not_say_who_cannot_be_published()
    {
        async Task Blocked(object review, object? picker = null) => Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Form(review, picker)).Published.StatusCode);
        await Blocked(new { mode = "manual", roleId = "@person" });
        await Blocked(Person("nobody", "沒有這個人"));
        await Blocked(new { mode = "manual", roleId = "@field" });
        await Blocked(ByField); // 表單沒有這個欄位
        await Blocked(ByField, Picker(new[] { "複核" })); // 自己這關才填
        await Blocked(ByField, Picker(new[] { "歸檔" })); // 後面才填
    }

    // ── 送出前先看會怎麼走 ──

    [Fact]
    public async Task The_route_is_shown_with_names_before_sending()
    {
        var form = await Published(ByField, Picker());
        async Task<JsonObject> Route(object values, string user = "applicant") => await Ok(await app.As(user).PostAsJsonAsync("/api/route", new { formId = form, values }));
        var r = await Route(new { 審核人 = new { id = "A025" } });
        Assert.Equal(["開始", "初審", "複核", "會辦", "歸檔", "結束"], r["nodes"]!.AsArray().Select(n => n!.ToString()));
        Assert.Null(r["until"]);
        Assert.Equal("范書瑋", r["handlers"]!["複核"]!["label"]!.ToString());
        Assert.Equal("表單裡選的人", (await Route(new { }))["handlers"]!["複核"]!["label"]!.ToString()); // 還沒選
        Assert.StartsWith("邱振宇", (await Route(new { }, "legal"))["handlers"]!["會辦"]!["label"]!.ToString()); // 自己的角色改送主管
        // 內建的請假：天數決定要不要多送一層主管
        var apply = (await app.As("applicant").GetFromJsonAsync<JsonArray>("/api/apply"))!.First(f => f!["name"]!.ToString().Contains("請假"))!["id"]!.GetValue<int>();
        var leave = await Ok(await app.As("applicant").PostAsJsonAsync("/api/route", new { formId = apply, values = new { } }));
        Assert.Contains(leave["handlers"]!.AsObject(), h => h.Value!["label"]!.ToString().StartsWith("許文柏"));
        // 由角色處理的，寫得出是哪些人
        Assert.Equal("江宜庭（收件窗口）", r["handlers"]!["初審"]!["label"]!.ToString());
        Assert.Equal("業務部", r["people"]!["intake"]!["department"]!.ToString());
        Assert.Empty(r["next"]!.AsArray());
    }

    // ── 轉給別人 ──

    [Fact]
    public async Task Transferring_moves_the_stage_to_the_other_person_only()
    {
        var id = await AtReview();
        await Is(HttpStatusCode.Forbidden, Post("legal", $"{id}/nodes/複核/transfer", new { personId = "A026", reason = "x" }));
        await Is(HttpStatusCode.UnprocessableEntity, Post("finance", $"{id}/nodes/複核/transfer", new { personId = "A026", reason = " " }));
        await Is(HttpStatusCode.UnprocessableEntity, Post("finance", $"{id}/nodes/複核/transfer", new { personId = "A020", reason = "給申請人" }));
        await Is(HttpStatusCode.UnprocessableEntity, Post("finance", $"{id}/nodes/複核/transfer", new { personId = "A024", reason = "給自己" }));
        await Ok(await Post("finance", $"{id}/nodes/複核/transfer", new { personId = "A026", reason = "我出差" }));

        Assert.Empty(await Todos("finance", id));
        Assert.Equal(["handle:複核"], await Todos("audit", id));
        var c = await Get("finance", id); // 轉出去的人還看得到
        Assert.Equal(["蘇曼如/梁庭瑜/我出差"], Events(c, "transferred"));
        await Is(HttpStatusCode.Forbidden, Sign("finance", id, "複核"));
        await Ok(await Sign("legal", id, "會辦")); // 別的分支往前走，不會把轉過的蓋回去
        await Ok(await Sign("audit", id, "複核"));
        Assert.Equal("done", Node(await Get("audit", id), "複核")["state"]!.ToString());
    }

    [Fact]
    public async Task The_flow_admin_can_move_a_stage_but_not_in_their_own_case()
    {
        var id = await AtReview();
        await Is(HttpStatusCode.Forbidden, Sign("designer", id, "複核"));
        await Ok(await Post("designer", $"{id}/nodes/複核/transfer", new { personId = "A026", reason = "負責人離職" }));
        Assert.Equal(["handle:複核"], await Todos("audit", id));
        var own = await Case(await Published(), user: "designer");
        await Is(HttpStatusCode.Forbidden, Post("designer", $"{own}/nodes/初審/transfer", new { personId = "A026", reason = "x" }));
    }

    // ── 加簽 ──

    [Fact]
    public async Task The_stage_waits_for_every_added_signer_and_then_returns_to_the_handler()
    {
        var id = await AtReview();
        await Is(HttpStatusCode.UnprocessableEntity, Post("finance", $"{id}/nodes/複核/signers", new { people = new[] { "A020" }, reason = "申請人" }));
        await Is(HttpStatusCode.UnprocessableEntity, Post("finance", $"{id}/nodes/複核/signers", new { people = Array.Empty<string>(), reason = "沒選" }));
        await Is(HttpStatusCode.NotFound, Sign("audit", id, "複核")); // 還沒被請來之前看不到
        await Ok(await Post("finance", $"{id}/nodes/複核/signers", new { people = new[] { "A026", "A003" }, reason = "金額合理嗎" }));
        await Is(HttpStatusCode.UnprocessableEntity, Post("finance", $"{id}/nodes/複核/signers", new { people = new[] { "A026" }, reason = "重複" }));

        Assert.Empty(await Todos("finance", id));
        Assert.Equal(["sign:複核"], await Todos("audit", id));
        await Is(HttpStatusCode.Conflict, Sign("finance", id, "複核"));
        await Is(HttpStatusCode.Forbidden, Sign("audit", id, "複核")); // 加簽的人只能給意見，不能替他完成
        await Is(HttpStatusCode.Conflict, Post("finance", $"{id}/nodes/複核/transfer", new { personId = "A025", reason = "x" }));

        var signers = Node(await Get("finance", id), "複核")["signers"]!.AsArray();
        var (audit, cfo) = (signers[0]!["id"]!.GetValue<int>(), signers[1]!["id"]!.GetValue<int>());
        await Is(HttpStatusCode.Forbidden, Post("finance", $"{id}/signers/{audit}/answer", new { agree = true }));
        await Is(HttpStatusCode.UnprocessableEntity, Post("audit", $"{id}/signers/{audit}/answer", new { agree = false })); // 不同意要寫原因
        await Ok(await Post("audit", $"{id}/signers/{audit}/answer", new { agree = false, comment = "太貴" }));
        await Is(HttpStatusCode.Conflict, Post("audit", $"{id}/signers/{audit}/answer", new { agree = true }));
        Assert.Empty(await Todos("finance", id));
        await Ok(await Post("cfo", $"{id}/signers/{cfo}/answer", new { agree = true }));

        Assert.Equal(["handle:複核"], await Todos("finance", id));
        var c = await Get("audit", id); // 回覆過還看得到
        Assert.Equal(["梁庭瑜//太貴"], Events(c, "signerObjected"));
        Assert.Equal(["高雅琪//"], Events(c, "signerAgreed"));
        await Ok(await Sign("finance", id, "複核")); // 意見給負責的人參考，由他決定
    }

    [Fact]
    public async Task The_handler_can_cancel_an_added_signer()
    {
        var id = await AtReview();
        await Ok(await Post("finance", $"{id}/nodes/複核/signers", new { people = new[] { "A026" }, reason = "看一下" }));
        var signer = Node(await Get("finance", id), "複核")["signers"]![0]!["id"]!.GetValue<int>();
        await Is(HttpStatusCode.Forbidden, app.As("audit").DeleteAsync($"/api/cases/{id}/signers/{signer}"));
        await Ok(await app.As("finance").DeleteAsync($"/api/cases/{id}/signers/{signer}"));
        Assert.Equal(HttpStatusCode.NotFound, (await app.As("audit").GetAsync($"/api/cases/{id}")).StatusCode); // 取消後就看不到了
        await Ok(await Sign("finance", id, "複核"));
    }

    // ── 退回 ──

    [Fact]
    public async Task Returning_to_an_earlier_stage_restarts_everything_after_it()
    {
        var id = await AtReview();
        await Ok(await Post("legal", $"{id}/nodes/會辦/signers", new { people = new[] { "A026" }, reason = "看一下" }));
        Assert.Equal(["初審"], Node(await Get("finance", id), "複核")["returnTo"]!.AsArray().Select(x => x!["name"]!.ToString()));
        await Is(HttpStatusCode.UnprocessableEntity, Post("finance", $"{id}/nodes/複核/return", new { to = "會辦", reason = "x" })); // 同時進行的，不是前面
        await Is(HttpStatusCode.UnprocessableEntity, Post("finance", $"{id}/nodes/複核/return", new { to = "初審", reason = "" }));
        await Ok(await Post("finance", $"{id}/nodes/複核/return", new { to = "初審", reason = "資料不齊" }));

        var c = await Get("finance", id);
        Assert.Equal("開始:done 初審:waiting", States(c));
        Assert.Equal(["蘇曼如/初審/資料不齊"], Events(c, "returned"));
        Assert.Empty(await Todos("legal", id));
        Assert.Empty(await Todos("audit", id)); // 另一個分支的加簽也不用回了
        await Is(HttpStatusCode.Conflict, Sign("finance", id, "複核"));

        await Ok(await Sign("intake", id, "初審", new { 意見 = "補齊了" }));
        await Ok(await Sign("finance", id, "複核"));
        await Ok(await Sign("legal", id, "會辦"));
        await Ok(await Post("procurement", $"{id}/nodes/歸檔/return", new { to = "複核", reason = "金額要再看" })); // 只有複核重來，會辦簽過的還算數
        Assert.Equal("開始:done 初審:done 會辦:done 複核:waiting 歸檔:joining", States(await Get("finance", id)));
        await Ok(await Sign("finance", id, "複核"));
        await Ok(await Sign("procurement", id, "歸檔"));
        Assert.Equal("completed", (await Get("applicant", id))["status"]!.ToString());
    }

    [Fact]
    public async Task Returning_to_the_applicant_lets_them_change_it_and_send_it_again()
    {
        var id = await AtReview();
        await Ok(await Post("finance", $"{id}/nodes/複核/return", new { reason = "備註寫清楚" }));
        var c = await Get("applicant", id);
        Assert.Equal(("returned", ""), (c["status"]!.ToString(), States(c)));
        Assert.Equal(["revise:"], await Todos("applicant", id));
        Assert.Empty(await Todos("legal", id));
        await Get("finance", id); // 退回的人還看得到
        await Is(HttpStatusCode.Conflict, Sign("legal", id, "會辦"));
        await Is(HttpStatusCode.NotFound, app.As("finance").PutAsJsonAsync($"/api/cases/{id}/draft", new { values = new { 備註 = "別人改" }, submit = true }));
        await Is(HttpStatusCode.Conflict, app.As("applicant").DeleteAsync($"/api/cases/{id}/draft"));

        await Ok(await app.As("applicant").PutAsJsonAsync($"/api/cases/{id}/draft", new { values = new { 備註 = "先存著" }, submit = false }));
        Assert.Equal("returned", (await Get("applicant", id))["status"]!.ToString());
        await Ok(await app.As("applicant").PutAsJsonAsync($"/api/cases/{id}/draft", new { values = new { 備註 = "第二次" }, submit = true }));
        c = await Get("applicant", id);
        Assert.Equal(("running", "開始:done 初審:waiting", "第二次"), (c["status"]!.ToString(), States(c), c["data"]!["備註"]!.ToString()));
        Assert.Null(c["data"]!["意見"]); // 上一輪簽核的人填的要重填
        Assert.Single(Events(c, "resubmitted"));
        await Ok(await Sign("intake", id, "初審", new { 意見 = "收" }));
        await Ok(await Sign("finance", id, "複核"));
    }

    [Fact]
    public async Task A_returned_case_can_be_withdrawn_and_strangers_cannot_return_it()
    {
        var id = await AtReview();
        await Is(HttpStatusCode.Forbidden, Post("applicant", $"{id}/nodes/複核/return", new { reason = "x" }));
        await Is(HttpStatusCode.Forbidden, Post("designer", $"{id}/nodes/複核/return", new { reason = "x" }));
        await Ok(await Post("finance", $"{id}/nodes/複核/return", new { reason = "不用了" }));
        await Ok(await Post("applicant", $"{id}/withdraw", new { }));
        Assert.Equal("withdrawn", (await Get("applicant", id))["status"]!.ToString());
    }

    [Fact]
    public async Task Leave_days_are_released_on_return_and_held_again_when_resent()
    {
        var values = new { 備註 = "x", 假別 = new { id = "personal" }, 期間 = new { start = "2027-09-06", end = "2027-09-06" } };
        var id = await Case(await Published(leave: true), values);
        await Ok(await Sign("intake", id, "初審", new { 意見 = "准" }));
        Assert.Equal("approved", (await Get("applicant", id))["leaveState"]!.ToString());
        await Ok(await Post("finance", $"{id}/nodes/複核/return", new { reason = "日期錯了" }));
        Assert.Null((await Get("applicant", id))["leaveState"]);
        await Ok(await app.As("applicant").PutAsJsonAsync($"/api/cases/{id}/draft", new { values, submit = true })); // 同一天再送，不會說和自己重疊
        Assert.Equal("held", (await Get("applicant", id))["leaveState"]!.ToString());
    }

    [Fact]
    public async Task When_people_act_at_the_same_time_only_one_of_them_wins()
    {
        var id = await AtReview();
        var r = await Task.WhenAll(Sign("finance", id, "複核"), Post("finance", $"{id}/nodes/複核/return", new { to = "初審", reason = "x" }), Post("finance", $"{id}/nodes/複核/transfer", new { personId = "A026", reason = "x" }));
        Assert.Equal(1, r.Count(x => x.IsSuccessStatusCode));
        Assert.All(r.Where(x => !x.IsSuccessStatusCode), x => Assert.True(x.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.Forbidden, x.StatusCode.ToString()));
    }
}
