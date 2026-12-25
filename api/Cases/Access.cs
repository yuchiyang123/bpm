using System.Globalization;
using System.Linq.Expressions;
using Bpm.Api.Company;
using Bpm.Api.Data;
using Bpm.Api.Flow;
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
    /// <summary>怎樣算經手：走到過自己的角色、走到過自己手上、自己處理過。分成三條，資料庫才能各用各的索引。</summary>
    private (Expression<Func<CaseNode, bool>> Role, Expression<Func<CaseNode, bool>> Hand, Expression<Func<CaseNode, bool>> Done) Touched()
    {
        var (id, roles, acts) = (Me.Id, Me.Roles.ToList(), ActsFor);
        return (n => roles.Contains(n.RoleId!), n => acts.Contains(n.AssigneeId!) && n.RoleId != Approvers.Applicant, n => n.CompletedById == id);
    }

    /// <summary>自己申請的、經手的、表單指定可以看的；流程管理員看全部（別人的草稿除外）。找一件特定的案件用這個。</summary>
    public IQueryable<Case> Visible(IQueryable<Case> cases)
    {
        var (id, all, watched) = (Me.Id, Me.IsDesigner(), Watched);
        var (role, hand, done) = Touched();
        return cases.Where(c => c.ApplicantId == id || (c.Status != CaseStatus.Draft && (all || watched.Contains(c.FormId) || c.Nodes.AsQueryable().Any(role) || c.Nodes.AsQueryable().Any(hand) || c.Nodes.AsQueryable().Any(done))));
    }

    /// <summary>範圍和 Visible 一樣，列清單用：先從關卡的索引找出經手的案件，不用每一件都回頭查關卡。</summary>
    public IQueryable<Case> VisibleList(BpmDb db)
    {
        var (id, watched, cases) = (Me.Id, Watched, db.Cases.AsNoTracking());
        if (Me.IsDesigner()) return cases.Where(c => c.ApplicantId == id || c.Status != CaseStatus.Draft);
        var (role, hand, done) = Touched();
        var seen = db.CaseNodes.Where(hand).Select(n => n.CaseId).Union(db.CaseNodes.Where(done).Select(n => n.CaseId));
        if (Me.Roles.Count > 0) seen = seen.Union(db.CaseNodes.Where(role).Select(n => n.CaseId));
        return watched.Count == 0
            ? cases.Where(c => c.ApplicantId == id || (c.Status != CaseStatus.Draft && seen.Contains(c.Id)))
            : cases.Where(c => c.ApplicantId == id || (c.Status != CaseStatus.Draft && watched.Contains(c.FormId)) || (c.Status != CaseStatus.Draft && seen.Contains(c.Id)));
    }

    /// <summary>正在等我處理的關卡。</summary>
    public IQueryable<CaseNode> Mine(BpmDb db)
    {
        var (id, roles, acts) = (Me.Id, Me.Roles.ToList(), ActsFor);
        // 先用索引縮小到可能是我的，再套完整的規則。申請人自己的關卡也記在 AssigneeId
        var maybe = db.CaseNodes.Where(n => n.State == NodeState.Waiting && acts.Contains(n.AssigneeId!)).Select(n => n.Id)
            .Union(db.CaseNodes.Where(n => n.State == NodeState.Waiting && roles.Contains(n.RoleId!)).Select(n => n.Id));
        return db.CaseNodes.AsNoTracking().Where(n => maybe.Contains(n.Id)).Where(n => (n.RoleId == Approvers.Applicant && n.Case.ApplicantId == id)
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
