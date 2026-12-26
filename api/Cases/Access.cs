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
/// <param name="ByDepartment">可以查自己部門案件的表單。</param>
/// <param name="ByTeam">可以查部屬案件的表單。</param>
/// <param name="Closed">經手的人處理完就不能再查的表單。</param>
public sealed record Access(ICurrentUser Me, Employee? Self, List<string> ActsFor, List<int> Watched, List<int> ByDepartment, List<int> ByTeam, List<int> Closed)
{
    /// <summary>同部門的人、部屬（登入帳號）。沒有表單用到就不去查。</summary>
    private List<string> Colleagues { get; init; } = [];
    private List<string> Team { get; init; } = [];

    /// <summary>怎樣算經手：走到過自己的角色、走到過自己手上、自己處理過、被請來加簽或轉給過別人。分開寫，資料庫才能各用各的索引。</summary>
    private (Expression<Func<CaseNode, bool>> Role, Expression<Func<CaseNode, bool>> Hand, Expression<Func<CaseNode, bool>> Done, Expression<Func<CaseSigner, bool>> Sign) Touched()
    {
        var (id, roles, acts) = (Me.Id, Me.Roles.ToList(), ActsFor);
        return (n => roles.Contains(n.RoleId!), n => acts.Contains(n.AssigneeId!) && n.RoleId != Approvers.Applicant, n => n.CompletedById == id,
            s => acts.Contains(s.UserId) && s.State != SignerState.Cancelled);
    }

    /// <summary>自己申請的、經手的、表單指定可以看的；流程管理員看全部（別人的草稿除外）。找一件特定的案件用這個。</summary>
    public IQueryable<Case> Visible(IQueryable<Case> cases)
    {
        var (id, all, watched) = (Me.Id, Me.IsDesigner(), Watched);
        var (role, hand, done, sign) = Touched();
        var (dept, colleagues, boss, team, closed) = (ByDepartment, Colleagues, ByTeam, Team, Closed);
        return cases.Where(c => c.ApplicantId == id || (c.Status != CaseStatus.Draft && (all || watched.Contains(c.FormId)
            || (dept.Contains(c.FormId) && colleagues.Contains(c.ApplicantId)) || (boss.Contains(c.FormId) && team.Contains(c.ApplicantId))
            || (!closed.Contains(c.FormId) && (c.Nodes.AsQueryable().Any(role) || c.Nodes.AsQueryable().Any(hand) || c.Nodes.AsQueryable().Any(done) || c.Nodes.Any(n => n.Signers.AsQueryable().Any(sign))))
            || (closed.Contains(c.FormId) && (c.Status == CaseStatus.Running || c.Status == CaseStatus.Stuck) && (c.Nodes.AsQueryable().Where(Open).Any(role) || c.Nodes.AsQueryable().Where(Open).Any(hand)
                || c.Nodes.AsQueryable().Where(Open).Any(n => n.Signers.AsQueryable().Where(Pending).Any(sign)))))));
    }

    /// <summary>正停在這一關；正在等他回覆加簽。</summary>
    private static readonly Expression<Func<CaseNode, bool>> Open = n => n.State == NodeState.Waiting || n.State == NodeState.Stuck;
    private static readonly Expression<Func<CaseSigner, bool>> Pending = s => s.State == SignerState.Asked;

    /// <summary>範圍和 Visible 一樣，列清單用：先從關卡的索引找出經手的案件，不用每一件都回頭查關卡。</summary>
    public IQueryable<Case> VisibleList(BpmDb db)
    {
        var (id, watched, cases) = (Me.Id, Watched, db.Cases.AsNoTracking());
        if (Me.IsDesigner()) return cases.Where(c => c.ApplicantId == id || c.Status != CaseStatus.Draft);
        var (role, hand, done, sign) = Touched();
        var seen = db.CaseNodes.Where(hand).Select(n => n.CaseId).Union(db.CaseNodes.Where(done).Select(n => n.CaseId)).Union(db.CaseSigners.Where(sign).Select(s => s.CaseId));
        if (Me.Roles.Count > 0) seen = seen.Union(db.CaseNodes.Where(role).Select(n => n.CaseId));
        if (Closed.Count > 0)
        {
            var (closed, before) = (Closed, seen); // 條件裡不能直接用 seen，下面會換掉它
            var now = db.CaseNodes.Where(Open).Where(hand).Select(n => n.CaseId).Union(db.CaseSigners.Where(Pending).Where(sign).Select(s => s.CaseId));
            if (Me.Roles.Count > 0) now = now.Union(db.CaseNodes.Where(Open).Where(role).Select(n => n.CaseId));
            seen = db.Cases.Where(c => (!closed.Contains(c.FormId) && before.Contains(c.Id)) || (closed.Contains(c.FormId) && (c.Status == CaseStatus.Running || c.Status == CaseStatus.Stuck) && now.Contains(c.Id))).Select(c => c.Id);
        }
        if (Colleagues.Count + Team.Count > 0)
        {
            var (dept, colleagues, boss, team) = (ByDepartment, Colleagues, ByTeam, Team);
            seen = seen.Union(db.Cases.Where(c => (dept.Contains(c.FormId) && colleagues.Contains(c.ApplicantId)) || (boss.Contains(c.FormId) && team.Contains(c.ApplicantId))).Select(c => c.Id));
        }
        return watched.Count == 0
            ? cases.Where(c => c.ApplicantId == id || (c.Status != CaseStatus.Draft && seen.Contains(c.Id)))
            : cases.Where(c => c.ApplicantId == id || (c.Status != CaseStatus.Draft && watched.Contains(c.FormId)) || (c.Status != CaseStatus.Draft && seen.Contains(c.Id)));
    }

    /// <summary>正在等我處理的關卡。請人加簽、還沒回覆的先不算。</summary>
    public IQueryable<CaseNode> Mine(BpmDb db)
    {
        var (id, roles, acts) = (Me.Id, Me.Roles.ToList(), ActsFor);
        // 先用索引縮小到可能是我的，再套完整的規則。申請人自己的關卡也記在 AssigneeId
        var maybe = db.CaseNodes.Where(n => n.State == NodeState.Waiting && acts.Contains(n.AssigneeId!)).Select(n => n.Id)
            .Union(db.CaseNodes.Where(n => n.State == NodeState.Waiting && roles.Contains(n.RoleId!)).Select(n => n.Id));
        return db.CaseNodes.AsNoTracking().Where(n => maybe.Contains(n.Id)).Where(n => (n.RoleId == Approvers.Applicant && n.Case.ApplicantId == id)
            || (n.RoleId != Approvers.Applicant && n.AssigneeId != null && n.Case.ApplicantId != id && acts.Contains(n.AssigneeId))
            || (n.RoleId != null && roles.Contains(n.RoleId) && !(n.AssigneeId != null && n.Case.ApplicantId == id)))
            .Where(n => !n.Signers.Any(s => s.State == SignerState.Asked));
    }

    /// <summary>正在等我加簽的。</summary>
    public IQueryable<CaseSigner> ToSign(BpmDb db)
    {
        var (id, acts) = (Me.Id, ActsFor);
        return db.CaseSigners.AsNoTracking().Where(s => s.State == SignerState.Asked && acts.Contains(s.UserId) && s.CaseNode.Case.ApplicantId != id);
    }

    /// <summary>能不能回覆這一筆加簽。和簽核一樣，不能簽自己的案件，代理人可以代回。</summary>
    public bool CanSign(string applicantId, CaseSigner s) => s.State == SignerState.Asked && applicantId != Me.Id && ActsFor.Contains(s.UserId);

    /// <summary>被請來加簽的人看得到這一關負責的人看得到的內容。</summary>
    public bool Signs(CaseNode n) => n.Signers.Any(s => s.State is SignerState.Asked or SignerState.Agreed or SignerState.Objected && ActsFor.Contains(s.UserId));

    /// <summary>不能處理自己的案件裡已經改送主管的關卡，代理人也一樣。指定給申請人本人的關卡只有他能處理。</summary>
    public bool CanHandle(string applicantId, CaseNode n) =>
        n.RoleId == Approvers.Applicant ? applicantId == Me.Id :
        (n.AssigneeId is { } a && applicantId != Me.Id && ActsFor.Contains(a))
        || (n.RoleId is { } r && Me.Roles.Contains(r) && !(n.AssigneeId is not null && applicantId == Me.Id));

    /// <summary>簽核紀錄上的名字。替別人簽的要寫清楚。</summary>
    public string SignAs(CaseNode n) =>
        n.AssigneeId is null || n.AssigneeId == Me.Id || (n.RoleId is { } r && Me.Roles.Contains(r)) ? Me.Name : For(n.AssigneeName);
    public string SignAs(CaseSigner s) => s.UserId == Me.Id ? Me.Name : For(s.Name);
    private string For(string? name) => L.Keep(() => L.T($"{Me.Name}（代理{name}）"));

    public static async Task<Access> LoadAsync(BpmDb db, ICurrentUser me, TimeProvider clock, CancellationToken ct)
    {
        var acts = new List<string> { me.Id };
        var self = await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.UserId == me.Id && e.Active, ct);
        var forms = (await db.Forms.AsNoTracking().Where(f => f.AccessJson != "{}").Select(f => new { f.Id, f.AccessJson }).ToListAsync(ct))
            .Select(f => (f.Id, Rule: Json.Read<FormAccess>(f.AccessJson))).ToList();
        List<int> Pick(Func<FormAccess, bool> fit) => [.. forms.Where(f => fit(f.Rule)).Select(f => f.Id)];
        var (watched, closed) = (Pick(a => a.Watch?.Includes(me, self) == true), Pick(a => a.HandlersOnlyWhileWaiting));
        if (self is null) return new(me, null, acts, watched, [], [], closed);
        var department = self.Department.Length == 0 ? [] : Pick(a => a.WatchDepartment?.Includes(me, self) == true);
        var team = Pick(a => a.WatchTeam);
        var myId = self.Id;
        var now = CompanyData.LocalNow(clock, await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new());
        acts.AddRange(await Covered(db, now).Where(e => e.DelegateId == myId).Select(e => e.UserId).ToListAsync(ct));
        return new(me, self, acts, watched, department, team, closed)
        {
            Colleagues = department.Count == 0 ? [] : await db.Employees.Where(e => e.Department == self.Department && e.UserId != "").Select(e => e.UserId).ToListAsync(ct),
            Team = team.Count == 0 ? [] : await TeamAsync(db, myId, ct),
        };
    }

    /// <summary>現在由代理人代簽的人：在指定的代理期間，或本人的假已經核准而且正在休。</summary>
    public static IQueryable<Employee> Covered(BpmDb db, DateTime now)
    {
        var (today, stamp) = (DateOnly.FromDateTime(now), now.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture));
        return db.Employees.Where(e => e.DelegateId != null && e.DelegateId != e.Id && (
            (e.DelegateFrom != null && e.DelegateFrom <= today && (e.DelegateTo == null || e.DelegateTo >= today))
            || db.LeaveRecords.Any(r => r.EmployeeId == e.Id && r.State == LeaveState.Approved && r.From.CompareTo(stamp) <= 0 && r.To.CompareTo(stamp) > 0)));
    }

    /// <summary>底下所有的人，一層一層往下找。離職的也算，他以前的案件才查得到。</summary>
    private static async Task<List<string>> TeamAsync(BpmDb db, string boss, CancellationToken ct)
    {
        var found = new Dictionary<string, string>();
        for (var level = new List<string> { boss }; level.Count > 0;)
        {
            var above = level;
            var next = (await db.Employees.Where(e => above.Contains(e.ManagerId!)).Select(e => new { e.Id, e.UserId }).ToListAsync(ct)).Where(e => e.Id != boss && found.TryAdd(e.Id, e.UserId)).ToList();
            level = [.. next.Select(e => e.Id)];
        }
        return [.. found.Values.Where(x => x.Length > 0)];
    }
}
