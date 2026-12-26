using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Bpm.Api.Tests;

/// <summary>語系只改「顯示的字」：值、條件、權限和存起來的內容都不能因為換語言而不同。</summary>
[Collection(nameof(LangTests)), CollectionDefinition(nameof(LangTests), DisableParallelization = true)] // 翻譯放在共用的靜態欄位，別的測試啟動時會重讀
public class LangTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private HttpClient As(string user, string lang) { var c = app.As(user); c.DefaultRequestHeaders.Add("X-Lang", lang); return c; }
    private static async Task<JsonNode> Ok(HttpResponseMessage r) { var text = await r.Content.ReadAsStringAsync(); Assert.True(r.IsSuccessStatusCode, text); return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!; }
    private static async Task<string> Message(HttpResponseMessage r) => JsonNode.Parse(await r.Content.ReadAsStringAsync())!["message"]!.ToString();
    private static object When(string value) => new { @operator = "AND", leaves = new[] { new { field = "結果", op = "=", value } }, groups = Array.Empty<object>() };

    [Theory]
    [InlineData("api/lang")]
    [InlineData("web/app/lang")]
    public void Every_language_has_the_same_texts_and_the_same_blanks_to_fill(string folder)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "docker-compose.yml"))) root = root.Parent;
        var all = Directory.GetFiles(Path.Combine(root.FullName, folder), "*.json").ToDictionary(f => Path.GetFileNameWithoutExtension(f), f => Json.Read<Dictionary<string, string>>(File.ReadAllText(f)));
        Assert.Equal(["en", "ja", "vi", "zh-CN"], all.Keys.Order(StringComparer.Ordinal));
        static string Holes(string s) => string.Join(",", Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Order());
        foreach (var (lang, texts) in all)
        {
            Assert.Empty(all["en"].Keys.Except(texts.Keys).Concat(texts.Keys.Except(all["en"].Keys)));
            Assert.All(texts, t => { Assert.False(string.IsNullOrEmpty(t.Value), $"{lang} {t.Key}"); Assert.True(Holes(t.Key) == Holes(t.Value), $"{lang} {t.Key} → {t.Value}"); });
        }
    }

    /// <summary>程式裡寫死的訊息都要在語系檔裡，之後加新訊息忘了翻就會在這裡發現。</summary>
    [Theory]
    [InlineData("api", "*.cs", """L\.T\((\$?)"((?:[^"\\]|\\.)*)"\)""")]
    [InlineData("web/app", "*.vue", """\btr\((\$?)["']((?:[^"'\\]|\\.)*)["']""")]
    [InlineData("web/app", "*.ts", """\btr\((\$?)["']((?:[^"'\\]|\\.)*)["']""")]
    public void Texts_in_the_code_are_translated(string folder, string files, string pattern)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "docker-compose.yml"))) root = root.Parent;
        var known = Json.Read<Dictionary<string, string>>(File.ReadAllText(Path.Combine(root.FullName, folder, "lang", "en.json")));
        var missing = new List<string>();
        foreach (var f in Directory.GetFiles(Path.Combine(root.FullName, folder), files, SearchOption.AllDirectories).Where(f => !Regex.IsMatch(f, @"[\\/](bin|obj)[\\/]")))
            foreach (Match m in Regex.Matches(File.ReadAllText(f), pattern))
                if (m.Groups[1].Length == 0 && !m.Groups[2].Value.Contains('\\') && Regex.IsMatch(m.Groups[2].Value, "[一-龥]") && !known.ContainsKey(m.Groups[2].Value)) missing.Add($"{Path.GetFileName(f)}: {m.Groups[2].Value}");
        Assert.Empty(missing);
    }

    [Fact]
    public async Task Messages_follow_the_language_and_unknown_languages_get_the_original()
    {
        Assert.Equal("找不到這個案件", await Message(await app.As("applicant").GetAsync("/api/cases/999999")));
        Assert.Equal("Could not find this case", await Message(await As("applicant", "en").GetAsync("/api/cases/999999")));
        Assert.Equal("找不到這個案件", await Message(await As("applicant", "../en").GetAsync("/api/cases/999999")));
        Assert.Contains((await As("designer", "en").GetFromJsonAsync<JsonArray>("/api/roles"))!, r => r!["name"]!.ToString() == "Finance");
    }

    [Fact]
    public async Task Form_flow_and_history_are_shown_in_the_readers_language_but_values_stay_the_same()
    {
        var d = app.As("designer");
        object N(string id, string name, int type) => new { id, stageName = name, type, positionX = 0, positionY = 0, rules = Array.Empty<object>() };
        var flow = await Ok(await d.PostAsJsonAsync("/api/flows/own", new
        {
            name = "翻譯測試", nodes = new[] { N("s", "開始", 0), N("a", "倉庫點收", 1), N("e", "結束", -1) },
            edges = new object[] { new { sourceNodeId = "s", targetNodeId = "a" }, new { sourceNodeId = "a", targetNodeId = "e", condition = When("收到") } },
        }));
        var id = (await Ok(await d.PostAsJsonAsync("/api/forms", new { name = "點收單" })))["id"]!.GetValue<int>();
        var linked = await Ok(await d.PostAsJsonAsync($"/api/forms/{id}/flow", new { versionId = flow["versionId"]!.GetValue<int>(), refresh = false, revision = 1 }));
        object F(string key, string type, object? options = null, string[]? stages = null, object? readers = null) => new { id = $"c-{key}", type, key, label = key, width = 12, options, stages, readers };
        var hidden = new { applicant = false, stages = Array.Empty<string>(), roles = Array.Empty<string>() };
        await Ok(await d.PutAsJsonAsync($"/api/forms/{id}", new
        {
            name = "點收單", revision = linked["revision"]!.GetValue<int>(),
            schema = new { components = new[] { F("貨名", "text"), F("結果", "radio", new[] { new { value = "收到", label = "收到" }, new { value = "沒收到", label = "沒收到" } }, ["a"]), F("私下備註", "text", null, ["a"], hidden) } },
            binding = new { fieldMap = new { 結果 = "結果" }, stages = new { a = new { mode = "manual", roleId = "finance" } } },
        }));
        await Ok(await d.PostAsync($"/api/forms/{id}/publish", null));

        // 只有流程管理員能改翻譯；清單包含欄位、選項、關卡、角色
        Assert.Equal(HttpStatusCode.Forbidden, (await app.As("applicant").GetAsync($"/api/forms/{id}/words")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.As("applicant").PutAsJsonAsync("/api/words", new { lang = "en", words = new { 貨名 = "x" } })).StatusCode);
        var rows = (await Ok(await d.GetAsync($"/api/forms/{id}/words"))).AsArray().Select(r => r!["text"]!.ToString()).ToList();
        Assert.All(new[] { "點收單", "貨名", "沒收到", "倉庫點收", "財務" }, t => Assert.Contains(t, rows));
        await Ok(await d.PutAsJsonAsync("/api/words", new { lang = "en", words = new { 點收單 = "Goods receipt", 貨名 = "Goods", 收到 = "Received", 倉庫點收 = "Warehouse check", 私下備註 = "Private note" } }));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await d.PutAsJsonAsync("/api/words", new { lang = "xx", words = new { 貨名 = "x" } })).StatusCode);

        var shown = (await Ok(await As("applicant", "en").GetAsync($"/api/apply/{id}"))).ToJsonString(Json.Options);
        Assert.Contains("Goods receipt", shown); Assert.Contains("\"label\":\"Goods\"", shown); Assert.Contains("\"key\":\"貨名\"", shown);
        Assert.DoesNotContain("Private note", shown); Assert.DoesNotContain("私下備註", shown);

        // 選項值照舊；卡住的原因存起來後，各自看各自的語言
        var c = (await Ok(await As("applicant", "en").PostAsJsonAsync("/api/cases", new { formId = id, values = new { 貨名 = "桌子" }, submit = true })))["id"]!.GetValue<int>();
        await Ok(await As("finance", "en").PostAsJsonAsync($"/api/cases/{c}/nodes/a/complete", new { values = new { 結果 = "沒收到", 私下備註 = "破了" } }));
        async Task<string> See(string user, string lang) => (await Ok(await As(user, lang).GetAsync($"/api/cases/{c}"))).ToJsonString(Json.Options);
        var en = await See("finance", "en"); var zh = await See("finance", "zh-TW");
        Assert.Contains("No exit of “Warehouse check” matches", en); Assert.Contains("\"value\":\"沒收到\"", en); Assert.Contains("Private note", en);
        Assert.Contains("「倉庫點收」沒有任何出口成立", zh); Assert.Contains("財務", zh);
        Assert.DoesNotContain('\u0002', en + zh);
        Assert.DoesNotContain("Private note", await See("applicant", "en"));

        await Ok(await As("finance", "en").PostAsync($"/api/cases/{c}/nodes/a/reopen", null));
        await Ok(await As("finance", "en").PostAsJsonAsync($"/api/cases/{c}/nodes/a/complete", new { values = new { 結果 = "收到" } }));
        Assert.Equal("completed", JsonNode.Parse(await See("applicant", "zh-TW"))!["status"]!.ToString());

        // 設計畫面拿到的永遠是原文，不然一存檔就把翻譯存成原文了
        Assert.DoesNotContain("Goods", (await Ok(await As("designer", "en").GetAsync($"/api/forms/{id}"))).ToJsonString(Json.Options));

        // 清空就回到原文
        await Ok(await d.PutAsJsonAsync("/api/words", new { lang = "en", words = new { 貨名 = " " } }));
        Assert.Contains("\"label\":\"貨名\"", (await Ok(await As("applicant", "en").GetAsync($"/api/apply/{id}"))).ToJsonString(Json.Options));
    }

    [Fact]
    public void Kept_messages_survive_odd_text_and_old_plain_text()
    {
        Assert.Equal("以前存的一句話", L.Show("以前存的一句話"));
        var kept = L.Keep(() => L.T($"「{"{1} 怪名字"}」等{L.T("財務")}處理"));
        Assert.Equal("「{1} 怪名字」等財務處理", L.Show(kept));
        L.Lang = "en";
        Assert.DoesNotContain('\u0002', L.Show(kept)!);
        Assert.Contains("Finance", L.Show(kept)!);
    }
}
