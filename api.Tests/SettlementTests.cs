using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Bpm.Api.Company;

namespace Bpm.Api.Tests;

/// <summary>部分工時的特休比例與離職結算。每個測試用自己的員工。</summary>
public class SettlementTests(ApiFactory app) : IClassFixture<ApiFactory>
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));

    private async Task Put(string id, object change, HttpStatusCode expect = HttpStatusCode.NoContent)
    {
        var e = new JsonObject { ["id"] = id, ["userId"] = id, ["name"] = id, ["active"] = true };
        foreach (var (k, v) in JsonNode.Parse(Json.Write(change))!.AsObject()) e[k] = v?.DeepClone();
        var res = await app.As("hr").PutAsJsonAsync($"/api/company/employees/{id}", e);
        Assert.True(res.StatusCode == expect, await res.Content.ReadAsStringAsync());
    }

    private async Task<JsonObject> Settle(string id, DateOnly last, decimal? amount = null, bool hourly = false)
    {
        var res = await app.As("hr").PostAsJsonAsync("/api/company/settlement", new { employeeId = id, lastDay = last, hourly, amount });
        Assert.True(res.IsSuccessStatusCode, await res.Content.ReadAsStringAsync());
        return (await res.Content.ReadFromJsonAsync<JsonObject>())!;
    }
    private static JsonNode Annual(JsonObject r) => r["lines"]!.AsArray().Single(l => l!["typeName"]!.ToString() == "特休")!;

    [Theory]
    [InlineData(20, 0.5)] [InlineData(24, 0.6)] [InlineData(40, null)] [InlineData(44, null)]
    public void Share_is_weekly_hours_over_full_time(double hours, double? share) =>
        Assert.Equal((decimal?)share, AnnualLeave.PartTimeShare(new() { WeeklyHours = (decimal)hours }, 40 * 60));

    [Fact]
    public void Part_time_hours_round_up_to_half_an_hour_and_stop_at_the_last_day()
    {
        var who = new Employee { Id = "P", HireDate = new(2024, 1, 1), WeeklyHours = 15 };
        var type = new LeaveType { Id = "annual", Grant = GrantRule.Anniversary };
        // 7 天 × 8 小時 × 15/40 = 21 小時；3 天 = 9 小時
        Assert.Equal([540, 1260], AnnualLeave.Grants(type, who, 480 * 15 / 40m, new(2025, 6, 1)).Select(g => g.Minutes));
        who.WeeklyHours = 13; // 7 × 8 × 13/40 = 18.2 小時 → 18.5
        Assert.Equal(1110, AnnualLeave.Grants(type, who, 480 * 13 / 40m, new(2025, 6, 1))[1].Minutes);
        who.EndDate = new(2024, 12, 31); // 沒做滿一年，7 天就不會給
        Assert.Single(AnnualLeave.Grants(type, who, 480, new(2026, 6, 1)));
    }

    [Fact]
    public async Task Monthly_pay_is_divided_by_thirty_and_part_timers_by_their_hours()
    {
        await Put("S1", new { hireDate = Today.AddYears(-1).AddDays(-10) });
        var r = await Settle("S1", Today, 45000);
        Assert.Equal((7m, 10500m, 1500m), (Annual(r)["days"]!.GetValue<decimal>(), Annual(r)["pay"]!.GetValue<decimal>(), r["dayWage"]!.GetValue<decimal>()));
        await Put("S2", new { hireDate = Today.AddYears(-1).AddDays(-10), weeklyHours = 20 });
        r = await Settle("S2", Today, 200, hourly: true);
        Assert.Equal((28m, 5600m), (Annual(r)["hours"]!.GetValue<decimal>(), Annual(r)["pay"]!.GetValue<decimal>()));
        Assert.Null(Annual(await Settle("S1", Today))["pay"]); // 沒填薪資只算天數
    }

    [Fact]
    public void Calendar_year_plan_is_settled_by_the_hire_date()
    {
        // 2024/7/1 到職、2026/8/1 離職：到職日制總共 3+7+10=20 天，不管曆年制先給了多少
        var who = new Employee { Id = "C", HireDate = new(2024, 7, 1) };
        Assert.Equal(20, AnnualLeave.Accrued(who, 0, new(2026, 8, 1)));
        Assert.Equal(10, AnnualLeave.Accrued(who, 0, new(2026, 6, 30)));
        var given = AnnualLeave.GivenByYear(who, 0, 2026);
        Assert.InRange(given, 15.0m, 15.2m); // 6.53 + 8.51
    }

    [Fact]
    public async Task Leavers_are_deactivated_and_can_still_be_settled()
    {
        await Put("S3", new { hireDate = Today.AddYears(-3), endDate = Today.AddDays(-1) });
        var e = (await app.As("hr").GetFromJsonAsync<JsonObject>("/api/company/employees?q=S3"))!["items"]![0]!;
        Assert.False(e["active"]!.GetValue<bool>());
        Assert.True(Annual(await Settle("S3", Today.AddDays(-1), 30000))["days"]!.GetValue<decimal>() >= 10); // 離職之後還是算得出來
    }

    [Fact]
    public async Task Nonsense_employee_data_is_refused_with_the_field()
    {
        await Put("S5", new { hireDate = "0113-03-01" }, HttpStatusCode.UnprocessableEntity);
        await Put("S5", new { hireDate = Today, endDate = Today.AddDays(-5) }, HttpStatusCode.UnprocessableEntity);
        await Put("S5", new { weeklyHours = 100 }, HttpStatusCode.UnprocessableEntity);
        await Put("S5", new { email = "ming@" }, HttpStatusCode.UnprocessableEntity);
        await Put("S5", new { email = "ming@example.com", weeklyHours = 20 });
    }

    [Fact]
    public async Task Only_hr_can_settle()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await app.As("applicant").PostAsJsonAsync("/api/company/settlement", new { employeeId = "A020", lastDay = Today, hourly = false })).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await app.As("hr").PostAsJsonAsync("/api/company/settlement", new { employeeId = "A020", lastDay = "2001-01-01", hourly = false })).StatusCode);
    }

    [Fact]
    public async Task No_leave_after_the_last_day()
    {
        var hr = app.As("hr");
        var me = (await hr.GetFromJsonAsync<JsonObject>("/api/company/employees?q=A020"))!["items"]![0]!.DeepClone().AsObject();
        var form = (await app.As("applicant").GetFromJsonAsync<JsonArray>("/api/apply"))!.First(f => f!["name"]!.ToString() == "請假申請")!["id"]!.GetValue<int>();
        Task<HttpResponseMessage> Ask(DateOnly day) => app.As("applicant").PostAsJsonAsync("/api/cases", new { formId = form, submit = true, values = new { 假別 = new { id = "annual" }, 請假期間 = new { start = day, end = day }, 請假事由 = "x" } });
        var day0 = Today.AddDays(7); while (day0.DayOfWeek != DayOfWeek.Wednesday) day0 = day0.AddDays(1);
        me["endDate"] = day0.AddDays(-1).ToString("yyyy-MM-dd");
        Assert.True((await hr.PutAsJsonAsync("/api/company/employees/A020", me)).IsSuccessStatusCode);
        var res = await Ask(day0);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, res.StatusCode);
        Assert.Contains("最後工作日", await res.Content.ReadAsStringAsync());
        me["endDate"] = null;
        Assert.True((await hr.PutAsJsonAsync("/api/company/employees/A020", me)).IsSuccessStatusCode);
        res = await Ask(day0);
        Assert.DoesNotContain("最後工作日", await res.Content.ReadAsStringAsync());
    }
}
