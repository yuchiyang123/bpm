using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Bpm.Api.Company;
using Bpm.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bpm.Api.Tests;

/// <summary>歷程記錄：每一筆是誰做的、加簽的附件誰看得到、個人資料和在線狀態。</summary>
public class HistoryTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private static async Task<JsonObject> Ok(HttpResponseMessage r) { var text = await r.Content.ReadAsStringAsync(); Assert.True(r.IsSuccessStatusCode, text); return text.Length == 0 ? [] : JsonNode.Parse(text)!.AsObject(); }
    private async Task<string> Upload(string user, string name = "說明.txt", byte[]? bytes = null)
    {
        var part = new ByteArrayContent(bytes ?? "內容"u8.ToArray());
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return (await Ok(await app.As(user).PostAsync("/api/files", new MultipartFormDataContent { { part, "file", name } })))["id"]!.ToString();
    }
    private async Task<HttpStatusCode> Download(string user, string id) => (await app.As(user).GetAsync($"/api/files/{id}")).StatusCode;
    private async Task<JsonObject> Case(string user, int id) => (await app.As(user).GetFromJsonAsync<JsonObject>($"/api/cases/{id}"))!;
    private static JsonNode Event(JsonObject c, string type) => c["events"]!.AsArray().Last(e => e!["type"]!.ToString() == type)!;
    private static int Signer(JsonObject c) => c["nodes"]!.AsArray().SelectMany(n => n!["signers"]!.AsArray()).Last()!["id"]!.GetValue<int>();

    /// <summary>開始 → 初審（收件）→ 結束，已經送出。</summary>
    private async Task<int> Sent()
    {
        var d = app.As("designer");
        object Stage(string id, int type) => new { id, stageName = id, type, positionX = 0, positionY = 0, rules = Array.Empty<object>() };
        var own = await Ok(await d.PostAsJsonAsync("/api/flows/own", new { name = "歷程", nodes = new[] { Stage("開始", 0), Stage("初審", 1), Stage("結束", -1) }, edges = new[] { new { sourceNodeId = "開始", targetNodeId = "初審" }, new { sourceNodeId = "初審", targetNodeId = "結束" } } }));
        var form = await Ok(await d.PostAsJsonAsync("/api/forms", new { name = "歷程" }));
        var linked = await Ok(await d.PostAsJsonAsync($"/api/forms/{form["id"]}/flow", new { versionId = own["versionId"]!.GetValue<int>(), refresh = false, revision = form["revision"]!.GetValue<int>() }));
        await Ok(await d.PutAsJsonAsync($"/api/forms/{form["id"]}", new
        {
            name = "歷程", schema = new { components = new object[] { new { id = "note", type = "text", key = "備註", label = "備註", width = 12 } } },
            binding = new { fieldMap = new { }, stages = new Dictionary<string, object> { ["初審"] = new { mode = "manual", roleId = "intake" } } }, revision = linked["revision"]!.GetValue<int>(),
        }));
        await Ok(await d.PostAsync($"/api/forms/{form["id"]}/publish", null));
        return (await Ok(await app.As("applicant").PostAsJsonAsync("/api/cases", new { formId = form["id"]!.GetValue<int>(), values = new { 備註 = "x" }, submit = true })))["id"]!.GetValue<int>();
    }

    [Fact]
    public async Task Co_sign_files_show_in_the_history_and_only_to_people_on_the_case()
    {
        var id = await Sent();
        var asked = await Upload("intake", "報價.txt");
        Assert.Equal(HttpStatusCode.NotFound, await Download("legal", asked));
        await Ok(await app.As("intake").PostAsJsonAsync($"/api/cases/{id}/nodes/初審/signers", new { people = new[] { "A012" }, reason = "幫我看", files = new[] { asked } }));
        Assert.Equal(HttpStatusCode.OK, await Download("legal", asked));
        Assert.Equal(HttpStatusCode.OK, await Download("applicant", asked));
        Assert.Equal(HttpStatusCode.NotFound, await Download("finance", asked));

        var seen = await Case("legal", id);
        Assert.Equal("報價.txt", seen["nodes"]!.AsArray().SelectMany(n => n!["signers"]!.AsArray()).Single()!["askFiles"]![0]!["name"]!.ToString());
        var answer = await Upload("legal", "意見.txt");
        await Ok(await app.As("legal").PostAsJsonAsync($"/api/cases/{id}/signers/{Signer(seen)}/answer", new { agree = true, files = new[] { answer } }));
        var c = await Case("applicant", id);
        Assert.Equal("報價.txt", Event(c, "signerAsked")["files"]![0]!["name"]!.ToString());
        Assert.Equal("意見.txt", Event(c, "signerAgreed")["files"]![0]!["name"]!.ToString());
        Assert.Equal(HttpStatusCode.OK, await Download("intake", answer));
    }

    [Fact]
    public async Task Only_my_own_unused_files_can_be_attached()
    {
        var id = await Sent();
        async Task<HttpResponseMessage> Ask(params string[] files) => await app.As("intake").PostAsJsonAsync($"/api/cases/{id}/nodes/初審/signers", new { people = new[] { "A012" }, reason = "看", files });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Ask(await Upload("finance"))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Ask(Guid.NewGuid().ToString())).StatusCode);
        var many = new List<string>();
        for (var i = 0; i < 6; i++) many.Add(await Upload("intake"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Ask([.. many])).StatusCode);
        var mine = many[0];
        await Ok(await Ask(mine));
        // 已經用在這個案件的，不能再搬到別的地方
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await app.As("intake").PostAsJsonAsync($"/api/cases/{await Sent()}/nodes/初審/signers", new { people = new[] { "A012" }, reason = "看", files = new[] { mine } })).StatusCode);
    }

    [Fact]
    public async Task Each_entry_says_who_did_it_with_department_and_number()
    {
        var id = await Sent();
        await Ok(await app.As("intake").PostAsJsonAsync($"/api/cases/{id}/nodes/初審/transfer", new { personId = "A012", reason = "不在" }));
        await Ok(await app.As("legal").PostAsJsonAsync($"/api/cases/{id}/nodes/初審/complete", new { values = new { } }));
        void Check(JsonObject c)
        {
            Assert.Equal("applicant", Event(c, "submitted")["actorId"]!.ToString());
            Assert.Equal("legal", Event(c, "transferred")["personId"]!.ToString());
            Assert.Equal("legal", Event(c, "completed")["actorId"]!.ToString());
            Assert.Equal(("A012", "法務部"), (c["people"]!["legal"]!["id"]!.ToString(), c["people"]!["legal"]!["department"]!.ToString()));
        }
        Check(await Case("applicant", id));
        // 加這一欄以前的紀錄只有名字，也要找得回來
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<BpmDb>().CaseEvents.Where(e => e.CaseId == id).ExecuteUpdateAsync(s => s.SetProperty(e => e.ActorId, (string?)null).SetProperty(e => e.PersonId, (string?)null));
        Check(await Case("applicant", id));
    }

    [Fact]
    public async Task Card_shows_contact_and_photo_and_hr_cannot_publish_someone_elses_file()
    {
        var hr = app.As("hr");
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4];
        async Task<HttpResponseMessage> Save(string? photo) => await hr.PutAsJsonAsync("/api/company/employees/A026", new { id = "A026", userId = "audit", name = "梁庭瑜", department = "稽核室", title = "稽核", email = "audit@example.com", extension = "8026", active = true, photoId = photo });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Save(await Upload("finance", "x.png", png))).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Save(await Upload("hr", "x.txt"))).StatusCode);
        var first = await Upload("hr", "photo.png", png);
        await Ok(await Save(first));
        await app.As("audit").GetAsync("/api/todos");
        var card = (await app.As("applicant").GetFromJsonAsync<JsonObject>("/api/people/card?user=audit"))!;
        Assert.Equal(("8026", "audit@example.com", first, true), (card["extension"]!.ToString(), card["email"]!.ToString(), card["photoId"]!.ToString(), card["online"]!.GetValue<bool>()));
        Assert.NotNull(card["loginAt"]);
        var photo = await app.As("applicant").GetAsync("/api/people/photo?user=audit");
        Assert.Equal(png, await photo.Content.ReadAsByteArrayAsync());
        Assert.Equal("attachment", photo.Content.Headers.ContentDisposition!.DispositionType);
        // 換掉之後舊的檔案不留
        await Ok(await Save(await Upload("hr", "photo.png", png)));
        Assert.Equal(HttpStatusCode.NotFound, await Download("hr", first));
        await Ok(await Save(null));
        Assert.Equal(HttpStatusCode.NotFound, (await app.As("applicant").GetAsync("/api/people/photo?user=audit")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await app.As("applicant").GetAsync("/api/people/card?user=nobody")).StatusCode);
    }

    private sealed class Clock : TimeProvider { public DateTimeOffset Now = new(2026, 12, 1, 1, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => Now; }

    [Fact]
    public async Task Online_for_three_minutes_and_a_new_sign_in_after_half_an_hour_away()
    {
        var clock = new Clock();
        PresenceBoard New() => new(app.Services.GetRequiredService<IServiceScopeFactory>(), clock, NullLogger<PresenceBoard>.Instance);
        var board = New();
        var start = clock.Now.UtcDateTime;
        Assert.Equal((false, null), board.Of("誰"));
        board.Touch("誰");
        clock.Now = clock.Now.AddMinutes(2);
        Assert.Equal((true, start), board.Of("誰"));
        clock.Now = clock.Now.AddMinutes(20);
        Assert.Equal((false, start), board.Of("誰"));
        board.Touch("誰");
        Assert.Equal((true, start), board.Of("誰"));
        await board.SaveAsync(default);
        clock.Now = clock.Now.AddMinutes(31);
        // 重新啟動之後還記得
        var again = New();
        await again.StartAsync(default);
        Assert.Equal((false, start), again.Of("誰"));
        again.Touch("誰");
        Assert.Equal((true, clock.Now.UtcDateTime), again.Of("誰"));
        await again.StopAsync(default);
        using var scope = app.Services.CreateScope();
        Assert.Equal(clock.Now.UtcDateTime, (await scope.ServiceProvider.GetRequiredService<BpmDb>().Presences.SingleAsync(p => p.UserId == "誰")).LoginAt);
    }
}
