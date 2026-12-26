using System.Globalization;
using System.Text.Json.Nodes;
using Bpm.Api.Data;
using Bpm.Api.Forms;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Company;

/// <summary>請假單、銷假單和額度的關係：送出保留、核准生效、駁回或撤回退還。</summary>
public static class LeaveService
{
    /// <summary>送出時檢查並保留。有問題就把原因加到 errors（欄位代號 → 說明）。</summary>
    public static async Task SubmitAsync(BpmDb db, Case item, LeaveSetting leave, JsonObject data, CompanyData company, Dictionary<string, string> errors, CancellationToken ct)
    {
        if (leave.Action == LeaveAction.Cancel)
        {
            var id = data[leave.RecordKey ?? ""]?["id"]?.ToString();
            // Cancellable 只有申請人自己已核准的假
            if (company.Cancellable.FirstOrDefault(r => r.Id.ToString(CultureInfo.InvariantCulture) == id) is not { } target) { errors[leave.RecordKey ?? ""] = L.T("這筆假已經不能取消"); return; }
            if (errors.Count > 0) return;
            var tracked = await db.LeaveRecords.FirstAsync(r => r.Id == target.Id, ct);
            tracked.CancelCaseId = item.Id;
            return;
        }

        var (typeKey, periodKey) = (leave.TypeKey ?? "", leave.PeriodKey ?? "");
        if (company.TypeOf(data[typeKey]?["id"]?.ToString()) is not { } type || Calculator.PeriodOf(data[periodKey]) is not { } period) return;
        if (company.Applicant is not { } me) { errors[typeKey] = L.T("你還沒有員工資料，請人資先建立"); return; }
        if (company.Schedule.Measure(period, type.Unit, type.CountHolidays) is not { } d) { errors[periodKey] = L.T($"期間最多 {WorkSchedule.MaxDays} 天"); return; }
        if (me.HireDate is { } hired && period.Start < hired) { errors[periodKey] = L.T($"{hired:yyyy/M/d} 才到職，不能請之前的假"); return; }
        if (me.EndDate is { } end && period.End > end) { errors[periodKey] = L.T($"最後工作日是 {end:yyyy/M/d}，不能請之後的假"); return; }
        if (d.Minutes == 0) { errors[periodKey] = L.T("這段時間都不用上班，不需要請假"); return; }

        if (company.Records.FirstOrDefault(r => string.CompareOrdinal(r.From, d.To) < 0 && string.CompareOrdinal(d.From, r.To) < 0) is { } clash)
            errors[periodKey] = L.T($"和已經請的假重疊：{CompanyData.Describe(clash)}");
        if (type.UsesQuota)
        {
            var added = d.Parts.Where(p => p.Minutes > 0).Select(p => new LeaveUse(p.Date, p.Minutes));
            var lack = LeaveBalance.Shortage(company.GrantsOf(type.Id), company.Uses(type.Id), added);
            if (lack > 0) errors[typeKey] = L.T($"{type.Name}額度不夠：這次要 {company.ShowDays(d.Minutes)}，還差 {company.ShowDays(lack)}");
        }
        if (type.NeedsProof && leave.ProofKey is { Length: > 0 } proof && data[proof] is null) errors[proof] = L.T($"請{type.Name}要附證明");
        if (errors.Count > 0) return;

        db.LeaveRecords.Add(new()
        {
            Case = item, EmployeeId = me.Id, LeaveTypeId = type.Id, TypeName = type.Name, UsesQuota = type.UsesQuota, Minutes = d.Minutes,
            Days = Math.Round(d.Days, 4), From = d.From, To = d.To, PartsJson = Json.Write(d.Parts), State = LeaveState.Held,
        });
    }

    /// <summary>填表當下的提醒：剩幾天、這次用幾天、有沒有重疊、代理人那段時間在不在。</summary>
    public static Dictionary<string, string> Hints(FormSchema schema, LeaveSetting? leave, JsonObject data, CompanyData company)
    {
        var hints = new Dictionary<string, string>();
        var fields = FormValues.Fields(schema);
        foreach (var c in fields.Values.Where(c => c.Type == "leavetype"))
        {
            if (company.TypeOf(data[c.Key]?["id"]?.ToString()) is not { } type) continue;
            var period = leave?.TypeKey == c.Key ? Calculator.PeriodOf(data[leave.PeriodKey ?? ""]) : null;
            var used = period is null ? null : company.Schedule.Measure(period, type.Unit, type.CountHolidays);
            var note = company.Balance(type, period?.Start ?? company.Today) is { } left ? L.T($"剩 {company.ShowDays(left)}{(used is { Minutes: > 0 } ? L.T($"，這次用 {company.ShowDays(used.Minutes)}") : "")}") : type.Note;
            if (note.Length > 0) hints[c.Key] = note;
            if (used is { Minutes: > 0 } && company.Records.FirstOrDefault(r => string.CompareOrdinal(r.From, used.To) < 0 && string.CompareOrdinal(used.From, r.To) < 0) is { } clash)
                hints[leave!.PeriodKey!] = L.T($"和已經請的假重疊：{CompanyData.Describe(clash)}");
        }
        foreach (var c in fields.Values.Where(c => c.Type == "employee" && c.Props?.BusyDuring is { Length: > 0 }))
        {
            if (data[c.Key]?["id"]?.ToString() is not { } id || Calculator.PeriodOf(data[c.Props!.BusyDuring!]) is not { } p) continue;
            var (from, to) = ($"{p.Start:yyyy-MM-dd}T{p.StartTime ?? TimeOnly.MinValue:HH:mm}", p.EndTime is { } e ? $"{p.End:yyyy-MM-dd}T{e:HH:mm}" : $"{p.End.AddDays(1):yyyy-MM-dd}T00:00");
            if (company.AwayOf(id).FirstOrDefault(r => string.CompareOrdinal(r.From, to) < 0 && string.CompareOrdinal(from, r.To) < 0) is { } away)
                hints[c.Key] = L.T($"這段時間他也請假：{CompanyData.Span(away.From, away.To)}");
        }
        return hints;
    }

    /// <summary>退回給申請人改：保留的額度先放掉，重新送出時再檢查一次。</summary>
    public static async Task ReleaseAsync(BpmDb db, Case item, CancellationToken ct)
    {
        db.LeaveRecords.RemoveRange(await db.LeaveRecords.Where(r => r.CaseId == item.Id).ToListAsync(ct));
        foreach (var r in await db.LeaveRecords.Where(r => r.CancelCaseId == item.Id).ToListAsync(ct)) (r.CancelCaseId, r.State) = (null, LeaveState.Approved);
    }

    /// <summary>案件有進展後更新：走到核准的關卡就生效，沒走到就結束或撤回則退還。</summary>
    public static async Task SettleAsync(BpmDb db, Case item, LeaveSetting? leave, CancellationToken ct)
    {
        if (leave is null) return;
        var approved = item.Nodes.Any(n => n.NodeId == leave.ApprovedNodeId && n.State == Flow.NodeState.Done);
        var over = item.Status is CaseStatus.Completed or CaseStatus.Withdrawn;
        if (leave.Action == LeaveAction.Request)
        {
            var record = db.LeaveRecords.Local.FirstOrDefault(r => r.Case == item || (item.Id != 0 && r.CaseId == item.Id))
                ?? await db.LeaveRecords.FirstOrDefaultAsync(r => r.CaseId == item.Id, ct);
            // 核准之後後面還有關卡時，撤回也要退還
            if (record is null) return;
            if (item.Status == CaseStatus.Withdrawn) record.State = LeaveState.Cancelled;
            // 核准之後又被退回：先當成還在簽核，額度繼續保留
            else if (record.State != LeaveState.Cancelled) record.State = approved ? LeaveState.Approved : over ? LeaveState.Cancelled : LeaveState.Held;
            return;
        }
        if (!approved && !over) return;
        var target = await db.LeaveRecords.FirstOrDefaultAsync(r => r.CancelCaseId == item.Id, ct);
        if (target is null || target.State != LeaveState.Approved) return;
        if (approved) target.State = LeaveState.Cancelled;
        else target.CancelCaseId = null;
    }
}
