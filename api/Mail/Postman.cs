using System.Text.Json.Nodes;
using Bpm.Api.Cases;
using Bpm.Api.Company;
using Bpm.Api.Components;
using Bpm.Api.Data;
using Bpm.Api.Flow;
using Bpm.Api.Forms;
using Bpm.Api.Identity;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Mail;

/// <summary>案件有變動時，決定要通知誰、寫什麼。只把信放進資料庫，和案件一起存；寄信是 MailRoom 的事。</summary>
public sealed class Postman(BpmDb db, IRoleMembers members, RoleDirectory roles, MailOptions options, TimeProvider clock)
{
    /// <summary>排前面的比較要緊：同一個人一次有好幾件事時合成一封，用最要緊的當主旨。</summary>
    private enum Kind { Handle, Sign, Revise, Stuck, Answered, Finished, Notice }

    /// <param name="Id">登入帳號；空的代表只知道角色名稱。</param>
    private sealed record Person(string Id, string Name);
    private sealed record Note(Person To, Kind Kind, string Stage, string Line, bool Secret = false);

    /// <summary>照這次新增的紀錄（還沒存的 Events）寫信。</summary>
    public async Task WriteAsync(Case item, CancellationToken ct)
    {
        var fresh = item.Events.Where(e => e.Id == 0).ToList();
        if (fresh.Count == 0) return;
        var lang = L.Lang;
        L.Lang = options.Lang;
        try { await PostAsync(item, await NotesAsync(item, fresh, ct), ct); } finally { L.Lang = lang; }
    }

    /// <summary>負責的人換了（主管異動、離職），通知接手的人。</summary>
    public async Task HandOverAsync(Case item, CaseNode node, CancellationToken ct)
    {
        var lang = L.Lang;
        L.Lang = options.Lang;
        try { await PostAsync(item, await HandlersAsync(item, node, null, ct), ct); } finally { L.Lang = lang; }
    }

    private async Task<List<Note>> NotesAsync(Case item, List<CaseEvent> fresh, CancellationToken ct)
    {
        var notes = new List<Note>();
        var applicant = new Person(item.ApplicantId, item.ApplicantName);
        CaseNode? NodeOf(CaseEvent e) => item.Nodes.FirstOrDefault(n => n.NodeId == e.NodeId);
        // 退回到前面某一關時，要處理的人也該知道為什麼
        var back = fresh.FirstOrDefault(e => e is { Type: CaseEventType.Returned, RoleName: not null });
        foreach (var e in fresh)
        {
            var (stage, by) = (L.T(e.NodeName) ?? "", L.Show(e.ActorName));
            switch (e.Type)
            {
                case CaseEventType.Waiting when NodeOf(e) is { State: NodeState.Waiting } n:
                    notes.AddRange(await HandlersAsync(item, n, back is not null && back.RoleName == n.Name ? L.T($"{L.Show(back.ActorName)}從「{L.T(back.NodeName)}」退回：{back.Message}") : null, ct));
                    break;
                case CaseEventType.Transferred when NodeOf(e) is { } n:
                    notes.AddRange(await HandlersAsync(item, n, L.T($"{by}轉給你處理：{e.Message}"), ct));
                    break;
                case CaseEventType.SignerAsked when e.PersonId is { } id:
                    notes.AddRange((await WithDelegatesAsync(new(id, e.RoleName ?? ""), item.ApplicantId, ct)).Select(p => new Note(p, Kind.Sign, stage, L.T($"{by}請你在「{stage}」加簽：{e.Message}"))));
                    break;
                case CaseEventType.SignerAgreed or CaseEventType.SignerObjected when NodeOf(e) is { State: NodeState.Waiting } n:
                    var line = e.Type == CaseEventType.SignerAgreed ? L.T($"{by}回覆了「{stage}」的加簽：同意") : L.T($"{by}回覆了「{stage}」的加簽：不同意");
                    if (e.Message is { Length: > 0 } comment) line = L.T($"{line}。{comment}");
                    // 問的那一關還有別人沒回，就先不用回來處理，但意見可以先看
                    notes.AddRange((await HandlersAsync(item, n, null, ct)).Select(x => x with { Kind = Kind.Answered, Line = line }));
                    break;
                case CaseEventType.Returned when e.RoleName is null:
                    notes.Add(new(applicant, Kind.Revise, stage, L.T($"{by}在「{stage}」退回給你修改：{e.Message}")));
                    break;
                case CaseEventType.Stuck:
                    // 不寫原因：可能會說出限閱欄位的內容
                    notes.AddRange((await RoleAsync(CurrentUserExtensions.Designer, null, ct)).Select(p => new Note(p, Kind.Stuck, stage, L.T($"「{stage}」沒有出口可以走，停住了。"))));
                    break;
                case CaseEventType.Finished:
                    notes.Add(new(applicant, Kind.Finished, stage, item.Outcome is { } last ? L.T($"你的申請已經結案，最後經過「{L.T(last)}」。") : L.T("你的申請已經結案。")));
                    break;
                case CaseEventType.Notice when e.ActionType is RuleAction.Notify or RuleAction.SendMessage && e.Message is { Length: > 0 }:
                    notes.AddRange(await NoticeAsync(item, e, stage, ct));
                    break;
            }
        }
        return notes;
    }

    /// <summary>流程裡設定的通知。沒指定寄給誰就寄給申請人。</summary>
    private async Task<IEnumerable<Note>> NoticeAsync(Case item, CaseEvent e, string stage, CancellationToken ct)
    {
        var binding = Json.Read<FlowBinding>(item.FormVersion.BindingJson);
        var flow = Json.Read<FlowSnapshot>(item.FormVersion.FlowJson);
        var schema = Json.Read<FormSchema>(item.FormVersion.SchemaJson);
        bool Hidden(Redaction r) => r.Flow(flow, binding).Messages.Contains((e.NodeId ?? "", e.Message));
        var nobody = new HashSet<string>();
        var to = e.NotifyTo;
        var people = to?.RoleId switch
        {
            null or "" or Approvers.Applicant => [new(item.ApplicantId, item.ApplicantName)],
            Approvers.Manager or Approvers.Upper => One(Approvers.Pick(to.RoleId, await ManagersAsync(item.ApplicantId, ct))),
            Approvers.Person => One(await EmployeeAsync(to.PersonId, ct)),
            Approvers.Field => One(await EmployeeAsync((Json.Read<JsonObject>(item.DataJson)[to.FieldKey ?? ""] as JsonObject)?["id"]?.ToString(), ct)),
            var role => await RoleAsync(role, null, ct),
        };
        // 條件用到申請人看不到的欄位時，收到這封信就等於知道內容了
        if (Hidden(new(schema, true, nobody, Json.Read<HashSet<string>>(item.ApplicantRolesJson)))) people = [.. people.Where(p => p.Id != item.ApplicantId)];
        var secret = Hidden(new(schema, false, nobody, nobody));
        return people.Select(p => new Note(p, Kind.Notice, stage, L.Show(e.Message)!, secret));
        static List<Person> One(Employee? x) => x is null ? [] : [new(x.UserId, x.Name)];
    }

    /// <summary>這一關現在誰能處理：指名的那個人和他的代理人，或角色裡的每個人。</summary>
    private async Task<List<Note>> HandlersAsync(Case item, CaseNode n, string? reason, CancellationToken ct)
    {
        var people = n.AssigneeId is null ? await RoleAsync(n.RoleId, item.ApplicantId, ct)
            : n.RoleId == Approvers.Applicant ? [new(n.AssigneeId, n.AssigneeName ?? "")]
            : await WithDelegatesAsync(new(n.AssigneeId, n.AssigneeName ?? ""), item.ApplicantId, ct);
        var line = L.T($"「{L.T(n.Name)}」等你處理。");
        return [.. people.Select(p => new Note(p, Kind.Handle, L.T(n.Name), n.AssigneeId is null || n.AssigneeId == p.Id ? Join(line, reason) : Join(line, reason, L.T($"你現在代理{n.AssigneeName}。"))))];
    }

    private static string Join(params string?[] lines) => string.Join("\n", lines.Where(x => !string.IsNullOrEmpty(x)));

    private async Task<List<Person>> RoleAsync(string? role, string? except, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(role)) return [];
        var all = (_members ??= await members.LoadAsync(ct)).GetValueOrDefault(role) ?? [];
        return all.Count == 0 ? [new("", roles.NameOf(role))] : [.. all.Where(p => p.Id != except).Select(p => new Person(p.Id, p.Name))];
    }
    private IReadOnlyDictionary<string, List<RefItem>>? _members;

    private async Task<List<Person>> WithDelegatesAsync(Person who, string applicantId, CancellationToken ct)
    {
        var now = CompanyData.LocalNow(clock, await db.CompanySettings.AsNoTracking().FirstOrDefaultAsync(ct) ?? new());
        var stand = await (from e in Access.Covered(db, now) join d in db.Employees on e.DelegateId equals d.Id
                           where e.UserId == who.Id && d.Active && d.UserId != "" && d.UserId != applicantId select new { d.UserId, d.Name }).ToListAsync(ct);
        return [who, .. stand.Select(d => new Person(d.UserId, d.Name))];
    }

    private async Task<List<Employee>> ManagersAsync(string userId, CancellationToken ct) =>
        await CompanyData.ManagersAsync(db, await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.UserId == userId, ct), ct);

    private async Task<Employee?> EmployeeAsync(string? id, CancellationToken ct) =>
        id is null ? null : await db.Employees.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && e.Active && e.UserId != "", ct);

    private async Task PostAsync(Case item, List<Note> notes, CancellationToken ct)
    {
        // 匯入以前的案件時，時間是以前的，不用通知任何人
        if (notes.Count == 0 || TimeProvider.System.GetUtcNow() - clock.GetUtcNow() > MailRoom.TooOld) return;
        var ids = notes.Select(n => n.To.Id).Distinct().ToList();
        var staff = await db.Employees.AsNoTracking().Where(e => ids.Contains(e.UserId)).Select(e => new { e.UserId, e.Email, e.Active }).ToDictionaryAsync(e => e.UserId, ct);
        var title = L.T(item.Title);
        foreach (var g in notes.GroupBy(n => n.To.Id.Length > 0 ? n.To.Id : $"?{n.To.Name}"))
        {
            var (to, top) = (g.First().To, g.MinBy(n => n.Kind)!);
            if (staff.GetValueOrDefault(to.Id) is { Active: false }) continue;
            var subject = top.Kind switch
            {
                Kind.Handle => L.T($"請處理：{title}（{top.Stage}）"),
                Kind.Sign => L.T($"請加簽：{title}（{top.Stage}）"),
                Kind.Revise => L.T($"請修改後重新送出：{title}"),
                Kind.Stuck => L.T($"流程停住了：{title}"),
                Kind.Answered => L.T($"加簽有回覆了：{title}"),
                Kind.Finished => L.T($"已結案：{title}"),
                _ => L.T($"通知：{title}"),
            };
            var (no, link) = (CaseEndpoints.No(item.Id), $"{options.SiteUrl.TrimEnd('/')}/cases/{item.Id}");
            var body = string.Join("\n\n", new[]
            {
                L.T($"{to.Name}，你好："),
                Join([.. g.OrderBy(n => n.Kind).Select(n => n.Line).Distinct()]),
                Join(L.T($"案件：{title}（{no}）"), L.T($"表單：{L.T(item.FormVersion.Name)}"), L.T($"申請人：{item.ApplicantName}")),
                options.SiteUrl.Length > 0 ? L.T($"打開案件：{link}") : "",
            }.Where(x => x.Length > 0));
            db.Letters.Add(Make(clock, to.Id, to.Name, staff.GetValueOrDefault(to.Id)?.Email ?? "", subject, body, item.Id, g.Any(n => n.Secret)));
        }
    }

    public static Letter Make(TimeProvider clock, string id, string name, string address, string subject, string body, int? caseId = null, bool secret = false)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var one = string.Join(' ', subject.Split((char[])['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)); // 標題是使用者填的，主旨不能換行
        return new()
        {
            CaseId = caseId, ToId = id, ToName = name, Address = address.Trim(), Subject = one.Length > 300 ? one[..300] : one, Body = body, Secret = secret,
            State = address.Trim().Length == 0 ? LetterState.NoAddress : LetterState.Waiting, CreatedAt = now, NextTry = now,
        };
    }
}
