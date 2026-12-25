using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Bpm.Api.Company;

namespace Bpm.Api.Tests;

/// <summary>特休依年資算。數字對照勞動基準法第 38 條和勞動部的說明。</summary>
public class AnnualLeaveTests
{
    private static LeaveType Type(GrantRule rule, decimal extra = 0) => new() { Id = "annual", Name = "特休", UsesQuota = true, Grant = rule, ExtraDays = extra };
    private static Employee Hired(string date, string? seniority = null) => new() { Id = "A", HireDate = DateOnly.Parse(date), SeniorityDate = seniority is null ? null : DateOnly.Parse(seniority) };
    private static List<(string From, string To, decimal Days)> Give(GrantRule rule, Employee who, string until, decimal extra = 0) =>
        [.. AnnualLeave.Grants(Type(rule, extra), who, 480, DateOnly.Parse(until)).Select(g => ($"{g.ValidFrom:yyyy-MM-dd}", $"{g.ValidTo:yyyy-MM-dd}", g.Minutes / 480m))];

    [Theory]
    [InlineData(5, 0)] [InlineData(6, 3)] [InlineData(11, 3)] [InlineData(12, 7)] [InlineData(23, 7)] [InlineData(24, 10)] [InlineData(35, 10)]
    [InlineData(36, 14)] [InlineData(59, 14)] [InlineData(60, 15)] [InlineData(119, 15)] [InlineData(120, 16)] [InlineData(132, 17)] [InlineData(288, 30)] [InlineData(480, 30)]
    public void Days_follow_the_law(int months, int days) => Assert.Equal(days, AnnualLeave.StatutoryDays(months));

    [Fact]
    public void Anniversary_periods_follow_each_other()
    {
        Assert.Equal([("2025-01-01", "2025-06-30", 3m), ("2025-07-01", "2026-06-30", 7m), ("2026-07-01", "2027-06-30", 10m)], Give(GrantRule.Anniversary, Hired("2024-07-01"), "2026-12-25"));
        Assert.Equal(12, Give(GrantRule.Anniversary, Hired("2024-07-01"), "2026-12-25", extra: 2)[^1].Days);
        Assert.Equal(3, Give(GrantRule.Anniversary, Hired("2024-07-01"), "2026-12-25", extra: 2)[0].Days); // 半年的不加
        Assert.Empty(Give(GrantRule.Anniversary, Hired("2027-01-01"), "2026-12-25"));
        Assert.Empty(Give(GrantRule.Manual, Hired("2020-01-01"), "2026-12-25"));
    }

    [Fact]
    public void Calendar_year_splits_by_proportion_and_never_rounds_down()
    {
        // 7/1 到職：隔年上半年的 3 天，加上滿一年的 7 天按下半年比例（7 × 184/365 = 3.53）
        var g = Give(GrantRule.Calendar, Hired("2024-07-01"), "2026-12-31");
        Assert.Equal([("2025-01-01", "2025-12-31"), ("2026-01-01", "2026-12-31")], g.Select(x => (x.From, x.To)));
        Assert.Equal([6.5625m, 8.5625m], g.Select(x => x.Days));
        // 滿五年以後每年都一樣，按比例拆開再加起來還是 15 天
        Assert.Equal(15, Give(GrantRule.Calendar, Hired("2018-03-01"), "2026-12-31")[^1].Days);
        // 還沒滿半年不能先用
        Assert.Equal("2026-09-01", Give(GrantRule.Calendar, Hired("2026-03-01"), "2026-12-31")[0].From);
    }

    [Fact]
    public void Seniority_date_wins_and_leap_day_works()
    {
        Assert.Equal(7, Give(GrantRule.Anniversary, Hired("2020-01-01", "2025-06-01"), "2026-12-25")[^1].Days); // 回任重新起算
        Assert.Equal(("2025-02-28", "2026-02-27", 7m), Give(GrantRule.Anniversary, Hired("2024-02-29"), "2026-01-01")[1]);
    }

    [Fact]
    public void Imported_balance_replaces_only_the_current_period()
    {
        var auto = AnnualLeave.Grants(Type(GrantRule.Anniversary), Hired("2022-07-01"), 480, new(2027, 12, 31));
        LeaveGrant Old(string note) => new() { Id = 1, LeaveTypeId = "annual", Minutes = 5 * 480, ValidFrom = new(2027, 1, 1), ValidTo = new(2027, 6, 30), Note = note };
        decimal On(string note, DateOnly d) => LeaveBalance.On(AnnualLeave.Merge([Old(note)], auto), [], d) / 480m;
        Assert.Equal((5, 15), (On("匯入：舊系統剩餘", new(2027, 3, 1)), On("匯入：舊系統剩餘", new(2027, 8, 1))));
        Assert.Equal(19, On("主管加發", new(2027, 3, 1))); // 人工發的是另外加上去：14 + 5
    }

    [Fact]
    public async Task Changing_the_hire_date_changes_the_balance_right_away()
    {
        using var app = new ApiFactory();
        var hr = app.As("hr");
        async Task<JsonObject> Row() => (await hr.GetFromJsonAsync<JsonArray>("/api/company/balances?q=A022"))!.Single(r => r!["leaveTypeId"]!.ToString() == "annual")!.AsObject();
        async Task Set(string? date)
        {
            var e = (await hr.GetFromJsonAsync<JsonObject>("/api/company/employees?q=A022"))!["items"]![0]!.AsObject();
            (e["hireDate"], e["seniorityDate"]) = (date, null);
            Assert.Equal(HttpStatusCode.NoContent, (await hr.PutAsJsonAsync("/api/company/employees/A022", e)).StatusCode);
        }
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        await Set(today.AddMonths(-13).ToString("yyyy-MM-dd"));
        var row = await Row();
        Assert.Equal(7, row["leftDays"]!.GetValue<decimal>());
        Assert.StartsWith("年資 1 年 1 個月，", row["basis"]!.ToString());
        await Set(today.AddMonths(-7).ToString("yyyy-MM-dd"));
        Assert.Equal(3, (await Row())["leftDays"]!.GetValue<decimal>());
        await Set(null);
        Assert.Equal((0m, "沒有到職日，算不出天數"), ((await Row())["leftDays"]!.GetValue<decimal>(), (await Row())["basis"]!.ToString()));
    }

    [Fact]
    public async Task Cases_can_be_filtered_by_category_and_form()
    {
        using var app = new ApiFactory();
        var designer = app.As("designer");
        var forms = (await designer.GetFromJsonAsync<JsonArray>("/api/forms"))!;
        var leave = forms.Single(f => f!["name"]!.ToString() == "請假申請")!;
        Assert.Equal("人事", leave["category"]!.ToString());
        var id = leave["id"]!.GetValue<int>();
        foreach (var form in forms.Select(f => f!["id"]!.GetValue<int>()))
            Assert.True((await app.As("applicant").PostAsJsonAsync("/api/cases", new { formId = form, values = new { }, submit = false })).IsSuccessStatusCode);
        async Task<JsonObject> List(string query) => (await app.As("applicant").GetFromJsonAsync<JsonObject>($"/api/cases?{query}"))!;

        var all = await List("");
        Assert.Equal(3, all["total"]!.GetValue<int>());
        Assert.Equal(["人事", "人事", "採購"], all["forms"]!.AsArray().Select(f => f!["category"]!.ToString()).Order());
        var hr = await List($"category={Uri.EscapeDataString("人事")}");
        Assert.Equal((2, 3), (hr["total"]!.GetValue<int>(), hr["forms"]!.AsArray().Count)); // 清單不縮，才能換別種
        Assert.Equal("請假申請", (await List($"form={id}"))["items"]!.AsArray().Single()!["formName"]!.ToString());

        // 改分類馬上生效，不用重新發布
        var detail = (await designer.GetFromJsonAsync<JsonObject>($"/api/forms/{id}"))!;
        detail["category"] = "差勤";
        Assert.True((await designer.PutAsJsonAsync($"/api/forms/{id}", detail)).IsSuccessStatusCode);
        Assert.Equal(1, (await List($"category={Uri.EscapeDataString("差勤")}"))["total"]!.GetValue<int>());
    }
}
