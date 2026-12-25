using System.Globalization;
using Bpm.Api.Company;
using Bpm.Api.Data;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Cases;

/// <summary>整個後端唯一決定「誰看得到案件、誰能處理這一關」的地方。</summary>
/// <param name="Self">自己的員工資料；沒有就是 null。</param>
/// <param name="Watched">可以看所有案件的表單。</param>
/// <param name="ActsFor">現在可以替誰簽核（登入帳號），包含自己。</param>
public sealed record Access(ICurrentUser Me, Employee? Self, List<string> ActsFor, List<int> Watched)
{
    /// <summary>自己申請的、走到過自己角色或自己手上的、表單指定可以看的；流程管理員看全部（別人的草稿除外）。</summary>
    public IQueryable<Case> Visible(IQueryable<Case> cases)
    {
        var (id, roles, all, acts, watched) = (Me.Id, Me.Roles.ToList(), Me.IsDesigner(), ActsFor, Watched);
        return cases.Where(c => c.ApplicantId == id || (c.Status != CaseStatus.Draft && (all || watched.Contains(c.FormId) || c.Nodes.Any(n =>
            (n.RoleId != null && roles.Contains(n.RoleId)) || (n.AssigneeId != null && n.RoleId != Approvers.Applicant && acts.Contains(n.AssigneeId)) || n.CompletedById == id))));
    }

    public IQueryable<CaseNode> Mine(IQueryable<CaseNode> nodes)
    {
        var (id, roles, acts) = (Me.Id, Me.Roles.ToList(), ActsFor);
        return nodes.Where(n => (n.RoleId == Approvers.Applicant && n.Case.ApplicantId == id)
            || (n.RoleId != Approvers.Applicant && n.AssigneeId != null && n.Case.ApplicantId != id && acts.Contains(n.AssigneeId))
            || (n.RoleId != null && roles.Contains(n.RoleId) && !(n.AssigneeId != null && n.Case.ApplicantId == id)));
    }

    /// <summary>不能處理自己的案件裡已經改送主管的關卡，代理人也一樣。指定給申請人本人的關卡只有他能處理。</summary>
    public bool CanHandle(string applicantId, CaseNode n) =>
        n.RoleId == Approvers.Applicant ? applicantId == Me.Id :
        (n.AssigneeId is { } a && applicantId != Me.Id && ActsFor.Contains(a))
        || (n.RoleId is { } r && Me.Roles.Contains(r) && !(n.AssigneeId is not null && applicantId == Me.Id));

    /// <summary>簽核紀錄上的名字。替別人簽的要寫清楚。</summary>
    public string SignAs(CaseNode n) =>
        n.AssigneeId is null || n.AssigneeId == Me.Id || (n.RoleId is { } r && Me.Roles.Contains(r)) ? Me.Name : L.Keep(() => L.T($"{Me.Name}（代理{n.AssigneeName}）"));

    public static async Task<Access> LoadAsync(BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct)
    {
        var acts = new List<string> { me.Id };
        var self = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.UserId == me.Id && e.Active, ct);
        var watched = (await db.Forms.AsNoTracking().Where(f => f.AccessJson != "{}").Select(f => new { f.Id, f.AccessJson }).ToListAsync(ct))
            .Where(f => Json.Read<FormAccess>(f.AccessJson).Watch?.Includes(me, self) == true).Select(f => f.Id).ToList();
        if (self is null) return new(me, null, acts, watched);
        var myId = self.Id;
        var now = CompanyData.LocalNow(clock, await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new());
        var (today, stamp) = (DateOnly.FromDateTime(now), now.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture));
        // 指定的代理期間，或本人的假已經核准而且正在休
        acts.AddRange(await db.Employees.Where(e => e.DelegateId == myId && e.Id != myId && (
                (e.DelegateFrom != null && e.DelegateFrom <= today && (e.DelegateTo == null || e.DelegateTo >= today))
                || db.LeaveRecords.Any(r => r.EmployeeId == e.Id && r.State == LeaveState.Approved && r.From.CompareTo(stamp) <= 0 && r.To.CompareTo(stamp) > 0)))
            .Select(e => e.UserId).ToListAsync(ct));
        return new(me, self, acts, watched);
    }
}
