namespace Bpm.Api.Company;

/// <param name="Hourly">true：Amount 是時薪；false：Amount 是月薪（正常工作時間的工資）。</param>
public sealed record SettlementBody(string EmployeeId, DateOnly LastDay, bool Hourly, decimal? Amount);
/// <param name="Pay">要發的錢；null 是沒填薪資，或要另外照別的標準算。</param>
public sealed record SettlementLine(string TypeName, decimal Days, decimal Hours, decimal? Pay, string How);
public sealed record SettlementResult(string Name, DateOnly LastDay, string Seniority, decimal? DayWage, List<SettlementLine> Lines, List<string> Notes);

/// <summary>
/// 離職時還有多少假沒休、要折多少錢。依勞動基準法第 38 條第 4 項、施行細則第 24-1 條：
/// 未休日數乘以一日工資，月薪制的一日工資是月薪除以 30。純計算，不存薪資。
/// </summary>
public static class Settlement
{
    public static SettlementResult Compute(CompanyData c, DateOnly last, bool hourly, decimal? amount)
    {
        var who = c.Applicant!;
        var start = who.SeniorityStart ?? throw AppException.Invalid(L.T("這位員工沒有到職日，算不出特休。"));
        if (last < start) throw AppException.Invalid(L.T("最後工作日早於到職日。"));
        var day = c.Schedule.StandardMinutes;
        var (lines, notes) = (new List<SettlementLine>(), new List<string>());
        decimal? Pay(decimal minutes) => amount is not { } a ? null : Math.Ceiling(Math.Round(hourly ? minutes / 60 * a : minutes / day * a / 30, 4));
        string Show(decimal minutes) => L.T($"{Math.Round(minutes / day, 2):0.##} 天");

        foreach (var t in c.LeaveTypes.Where(t => t.UsesQuota))
        {
            var grants = c.GrantsOf(t.Id);
            var uses = c.Uses(t.Id).Where(u => u.Date <= last).ToList();
            decimal left = LeaveBalance.On(grants, uses, last);
            if (t.Grant == GrantRule.Manual)
            {
                // 補休沒休完要照加班費給，標準和特休不同；其他有額度的假離職就失效
                if (t.Id == "comp" && left > 0) lines.Add(new(t.Name, Days(left), Hours(left), null, L.T("照當初加班那天的加班費標準另外算")));
                continue;
            }
            if (t.Grant == GrantRule.Calendar)
            {
                // 曆年制只是分配方式，離職時總天數不能少於照到職日算的
                var (due, given) = (AnnualLeave.Accrued(who, t.ExtraDays, last) * c.LeaveDayMinutes, AnnualLeave.GivenByYear(who, t.ExtraDays, last.Year) * c.LeaveDayMinutes);
                var fair = left + due - given;
                if (Math.Abs(fair - left) >= 1) notes.Add(L.T($"{t.Name}照 1/1 起算還剩 {Show(left)}，照到職日結算是 {Show(fair)}，離職要用到職日的數字。"));
                left = fair;
            }
            if (left < 0) notes.Add(L.T($"{t.Name}多休了 {Show(-left)}。要不要扣回，請先和員工談好，不能直接從工資扣。"));
            var rest = Math.Max(0, left);
            lines.Add(new(t.Name, Days(rest), Hours(rest), Pay(rest), hourly ? L.T("未休時數 × 時薪") : L.T("未休天數 × 月薪 ÷ 30")));

            foreach (var g in LeaveBalance.Settle(grants, uses).Grants.Where(g => g.Left > 0 && g.Grant.ValidTo < last && g.Grant.ValidTo >= last.AddYears(-1)))
                notes.Add(L.T($"上一期{t.Name}（到 {g.Grant.ValidTo:yyyy/M/d}）系統裡還有 {Show(g.Left)}沒休{(Pay(g.Left) is { } p ? L.T($"，折 {p:N0} 元") : "")}。到期後 30 天內就該發，已經發過就不用再算。"));
        }
        foreach (var r in c.Records.Where(r => string.CompareOrdinal(r.From[..10], last.ToString("yyyy-MM-dd")) > 0))
            notes.Add(L.T($"離職日之後還有一筆{CompanyData.Describe(r)}，要先銷假或撤回；這裡沒有算它。"));
        if (c.Records.Any(r => r.State == LeaveState.Held)) notes.Add(L.T("還有假在簽核中，這裡先當成會核准。"));
        return new(who.Name, last, AnnualLeave.Length(AnnualLeave.Months(start, last)).Trim(), hourly || amount is null ? null : Math.Round(amount.Value / 30, 2), lines, notes);

        decimal Days(decimal minutes) => Math.Round(minutes / day, 2);
        static decimal Hours(decimal minutes) => Math.Round(minutes / 60, 2);
    }
}
