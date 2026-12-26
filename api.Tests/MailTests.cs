using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Bpm.Api.Mail;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Bpm.Api.Tests;

/// <summary>哪些事會寄信、寄給誰、寫什麼；寄不出去時怎麼辦。</summary>
public class MailTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private static async Task<JsonObject> Ok(HttpResponseMessage r) { var text = await r.Content.ReadAsStringAsync(); Assert.True(r.IsSuccessStatusCode, text); return text.Length == 0 ? [] : JsonNode.Parse(text)!.AsObject(); }
    private Task<HttpResponseMessage> Post(string user, string url, object body) => app.As(user).PostAsJsonAsync($"/api/cases/{url}", body);
    private async Task Sign(string user, int id, string stage, object? values = null) => await Ok(await Post(user, $"{id}/nodes/{stage}/complete", new { values = values ?? new { } }));

    private static object Stage(string id, int type, params object[] rules) => new { id, stageName = id, type, positionX = 0, positionY = 0, rules };
    private static object Line(string from, string to) => new { sourceNodeId = from, targetNodeId = to };
    private static object Tell(string message, object? to = null, object? condition = null) => new { sort = 0, condition, action = new { type = 1, targetUser = 0, message, to } };
    private static object When(string field, string value) => new { @operator = "AND", leaves = new[] { new { field, op = "=", value } } };

    /// <summary>開始 → 初審 → 通知（自動）→ 結束。</summary>
    private async Task<int> Form(object first, object[] rules, object? secretReaders = null)
    {
        var d = app.As("designer");
        var own = await Ok(await d.PostAsJsonAsync("/api/flows/own", new
        {
            name = "通知", nodes = new[] { Stage("開始", 0), Stage("初審", 1), Stage("通知", 1, rules), Stage("結束", -1) },
            edges = new[] { Line("開始", "初審"), Line("初審", "通知"), Line("通知", "結束") },
        }));
        var form = await Ok(await d.PostAsJsonAsync("/api/forms", new { name = "通知" }));
        var linked = await Ok(await d.PostAsJsonAsync($"/api/forms/{form["id"]}/flow", new { versionId = own["versionId"]!.GetValue<int>(), refresh = false, revision = form["revision"]!.GetValue<int>() }));
        var components = new object[]
        {
            new { id = "t", type = "text", key = "主旨", label = "主旨", width = 12, required = true },
            new { id = "s", type = "text", key = "密", label = "密", width = 12, stages = new[] { "初審" }, readers = secretReaders },
            new { id = "e", type = "employee", key = "同事", label = "同事", width = 12 },
        };
        var binding = new { fieldMap = new Dictionary<string, string> { ["密"] = "密" }, stages = new Dictionary<string, object> { ["初審"] = first, ["通知"] = new { mode = "auto" } } };
        await Ok(await d.PutAsJsonAsync($"/api/forms/{form["id"]}", new { name = "通知", schema = new { components, titleKey = "主旨" }, binding, revision = linked["revision"]!.GetValue<int>() }));
        await Ok(await d.PostAsync($"/api/forms/{form["id"]}/publish", null));
        return form["id"]!.GetValue<int>();
    }

    private async Task<int> Case(int form, object? values = null) => (await Ok(await app.As("applicant").PostAsJsonAsync("/api/cases", new { formId = form, values = values ?? new { 主旨 = "買螢幕" }, submit = true })))["id"]!.GetValue<int>();

    /// <summary>這個案件的信，舊的在前面；都寄完了才回來。</summary>
    private static async Task<List<JsonNode>> Mails(ApiFactory host, int id, Func<List<JsonNode>, bool>? until = null)
    {
        for (var i = 0; ; i++)
        {
            var page = (await host.As("designer").GetFromJsonAsync<JsonObject>("/api/mails"))!;
            var list = page["items"]!.AsArray().Select(m => m!).Where(m => m["caseId"]?.GetValue<int>() == id).Reverse().ToList();
            if (until?.Invoke(list) ?? list.All(m => m["state"]!.ToString() != "waiting")) return list;
            Assert.True(i < 100, "信一直沒寄完：" + string.Join(" ", list.Select(m => m.ToJsonString())));
            await Task.Delay(200);
        }
    }
    private static string Line(JsonNode m) => $"{m["toName"]}|{m["subject"]}";
    private static object Role(string id) => new { mode = "manual", roleId = id };

    [Fact]
    public async Task Handlers_are_told_when_it_reaches_them_and_the_applicant_when_it_ends()
    {
        var id = await Case(await Form(Role("manager"), [Tell("總務會跟你聯絡")]));
        var first = await Mails(app, id);
        Assert.Equal(["葉佳穎|請處理：買螢幕（初審）", "許文柏|請處理：買螢幕（初審）"], first.Select(Line).Order(StringComparer.Ordinal));
        Assert.All(first, m => Assert.Equal("simulated", m["state"]!.ToString()));
        Assert.Contains(first, m => m["address"]!.ToString() == "manager@example.com");
        Assert.Contains("「初審」等你處理。", first[0]["body"]!.ToString());
        Assert.Contains($"BPM-{id:00000}", first[0]["body"]!.ToString());

        await Sign("manager", id, "初審");
        var last = Assert.Single((await Mails(app, id)).Skip(2)); // 通知和結案同時發生，合成一封
        Assert.Equal("周以安|已結案：買螢幕", Line(last));
        Assert.Contains("總務會跟你聯絡", last["body"]!.ToString());
        Assert.Contains("最後經過「通知」", last["body"]!.ToString());
    }

    [Fact]
    public async Task Notices_go_to_whoever_the_flow_names()
    {
        var form = await Form(Role("intake"), [Tell("給倉管", new { roleId = "warehouse" }), Tell("給指定的人", new { roleId = "@person", personId = "A012", personName = "沈柏勳" }),
            Tell("給表單選的", new { roleId = "@field", fieldKey = "同事" }), Tell("給主管", new { roleId = "@manager" }), Tell("沒這個角色", new { roleId = "nobody" })]);
        var id = await Case(form, new { 主旨 = "多人", 同事 = new { id = "A023" } });
        await Sign("intake", id, "初審");
        var mails = (await Mails(app, id)).Skip(1).ToList();
        string Of(string text) => mails.Single(m => m["body"]!.ToString().Contains(text))["toName"]!.ToString();
        Assert.Equal("江柏宇", Of("給倉管"));
        Assert.Equal("沈柏勳", Of("給指定的人"));
        Assert.Equal("魏子軒", Of("給表單選的"));
        Assert.NotEqual("周以安", Of("給主管"));
        var unknown = mails.Single(m => m["body"]!.ToString().Contains("沒這個角色"));
        Assert.Equal("noAddress", unknown["state"]!.ToString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await app.As("designer").PostAsync($"/api/mails/{unknown["id"]}/retry", null)).StatusCode);
        Assert.Equal("周以安|已結案：多人", Line(mails.Single(m => m["toName"]!.ToString() == "周以安")));
    }

    [Fact]
    public async Task Co_signers_new_handlers_and_returned_applicants_are_told_why()
    {
        var id = await Case(await Form(Role("intake"), []));
        await Ok(await Post("intake", $"{id}/nodes/初審/signers", new { people = new[] { "A012" }, reason = "看一下條款" }));
        var ask = (await Mails(app, id))[^1];
        Assert.Equal("沈柏勳|請加簽：買螢幕（初審）", Line(ask));
        Assert.Contains("看一下條款", ask["body"]!.ToString());

        var signer = (await app.As("legal").GetFromJsonAsync<JsonObject>($"/api/cases/{id}"))!["nodes"]!.AsArray().SelectMany(n => n!["signers"]!.AsArray()).Single()!["id"];
        await Ok(await Post("legal", $"{id}/signers/{signer}/answer", new { agree = false, comment = "少了附約" }));
        var answer = (await Mails(app, id))[^1];
        Assert.Equal("江宜庭|加簽有回覆了：買螢幕", Line(answer));
        Assert.Contains("不同意。少了附約", answer["body"]!.ToString());

        await Ok(await Post("intake", $"{id}/nodes/初審/transfer", new { personId = "A012", reason = "交給法務" }));
        var moved = (await Mails(app, id))[^1];
        Assert.Equal("沈柏勳|請處理：買螢幕（初審）", Line(moved));
        Assert.Contains("交給法務", moved["body"]!.ToString());

        await Ok(await Post("legal", $"{id}/nodes/初審/return", new { reason = "金額寫錯" }));
        var back = (await Mails(app, id))[^1];
        Assert.Equal("周以安|請修改後重新送出：買螢幕", Line(back));
        Assert.Contains("金額寫錯", back["body"]!.ToString());
    }

    [Fact]
    public async Task A_notice_that_depends_on_a_restricted_field_never_reaches_the_applicant_or_the_log()
    {
        var form = await Form(Role("intake"), [Tell("洩漏了", null, When("密", "是")), Tell("給倉管看", new { roleId = "warehouse" }, When("密", "是"))], new { applicant = false, stages = new[] { "初審" }, roles = Array.Empty<string>() });
        var id = await Case(form);
        await Sign("intake", id, "初審", new { 密 = "是" });
        var mails = (await Mails(app, id)).Skip(1).ToList();
        Assert.Equal(["周以安|已結案：買螢幕", "江柏宇|通知：買螢幕"], mails.Select(Line).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("洩漏了", mails.Single(m => m["toName"]!.ToString() == "周以安")["body"]!.ToString());
        Assert.Null(mails.Single(m => m["toName"]!.ToString() == "江柏宇")["body"]);
    }

    [Fact]
    public async Task Drafts_and_old_imports_send_nothing_and_only_designers_see_the_log()
    {
        var form = await Form(Role("intake"), []);
        var draft = (await Ok(await app.As("applicant").PostAsJsonAsync("/api/cases", new { formId = form, values = new { 主旨 = "草稿" }, submit = false })))["id"]!.GetValue<int>();
        var past = app.As("applicant");
        past.DefaultRequestHeaders.Add("X-Dev-Time", "2020-01-01T00:00:00Z");
        var old = (await Ok(await past.PostAsJsonAsync("/api/cases", new { formId = form, values = new { 主旨 = "以前的" }, submit = true })))["id"]!.GetValue<int>();
        Assert.Empty(await Mails(app, draft));
        Assert.Empty(await Mails(app, old));
        foreach (var u in new[] { "applicant", "hr", "manager" }) Assert.Equal(HttpStatusCode.Forbidden, (await app.As(u).GetAsync("/api/mails")).StatusCode);
    }

    private sealed class Flaky : IMailSender
    {
        public bool Broken = true;
        public List<string> Got { get; } = [];
        public Task SendAsync(string address, string name, string subject, string body, CancellationToken ct)
        {
            if (Broken) throw new InvalidOperationException("連不上寄信伺服器");
            lock (Got) Got.Add($"{address}|{subject}|{body}");
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task A_broken_mail_server_does_not_stop_the_case_and_retry_sends_it()
    {
        var sender = new Flaky();
        using var host = new ApiFactory { Setup = b => b.UseSetting("Mail:SiteUrl", "https://bpm.example.com/").ConfigureTestServices(s => s.AddSingleton<IMailSender>(sender)) };
        var d = host.As("designer");
        await Ok(await d.PostAsync("/api/mails/test", null) is { StatusCode: HttpStatusCode.NoContent } r ? r : throw new InvalidOperationException());
        JsonNode? mail = null;
        for (var i = 0; mail?["error"] is null && i < 100; i++, await Task.Delay(200)) mail = (await d.GetFromJsonAsync<JsonObject>("/api/mails"))!["items"]![0];
        Assert.Equal("waiting", mail!["state"]!.ToString()); // 等一下會自己再試
        Assert.Contains("連不上寄信伺服器", mail["error"]!.ToString());
        Assert.NotNull(mail["nextTry"]);
        Assert.Equal(HttpStatusCode.Conflict, (await d.PostAsync($"/api/mails/{mail["id"]}/retry", null)).StatusCode);

        sender.Broken = false;
        var forms = (await host.As("applicant").GetFromJsonAsync<JsonArray>("/api/apply"))!;
        var leave = forms.First(f => f!["name"]!.ToString() == "請假申請")!["id"]!.GetValue<int>();
        var sent = await host.As("applicant").PostAsJsonAsync("/api/cases", new { formId = leave, submit = true, values = new { 假別 = new { id = "personal" }, 請假期間 = new { start = "2027-03-02", startTime = "09:00", end = "2027-03-02", endTime = "18:00" }, 請假事由 = "家裡有事" } });
        var id = (await Ok(sent))["id"]!.GetValue<int>();
        await Mails(host, id, list => list.Count > 0 && list.All(m => m["state"]!.ToString() == "sent"));
        Assert.Contains(sender.Got, x => x.Contains($"https://bpm.example.com/cases/{id}"));
    }

    [Fact]
    public void Smtp_needs_a_host_and_unknown_modes_are_refused()
    {
        foreach (var mode in new[] { "Smtp", "Carrier" })
        {
            using var host = new ApiFactory { Setup = b => b.UseSetting("Mail:Mode", mode) };
            Assert.ThrowsAny<Exception>(() => host.CreateClient());
        }
    }
}
