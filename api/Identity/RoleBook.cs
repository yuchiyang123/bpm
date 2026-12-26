using System.ComponentModel.DataAnnotations;
using Bpm.Api.Components;
using Bpm.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Identity;

/// <summary>誰有哪個角色。跟著登入帳號走，沒有員工資料的帳號也可以有。</summary>
public sealed class RoleGrant
{
    [MaxLength(100)] public string RoleId { get; set; } = "";
    [MaxLength(100)] public string UserId { get; set; } = "";
    /// <summary>加入時的姓名，沒有員工資料時用。</summary>
    [MaxLength(100)] public string Name { get; set; } = "";
}

/// <summary>角色的異動紀錄，只增不改。</summary>
public sealed class RoleChange
{
    public int Id { get; set; }
    public DateTime At { get; set; }
    [MaxLength(100)] public string ById { get; set; } = "";
    [MaxLength(100)] public string ByName { get; set; } = "";
    [MaxLength(100)] public string RoleId { get; set; } = "";
    [MaxLength(100)] public string UserId { get; set; } = "";
    [MaxLength(100)] public string Name { get; set; } = "";
    public bool Added { get; set; }
}

/// <summary>
/// 角色由「公司資料」的「角色」設定，登入系統只要說得出是哪個帳號。離職的人自動失去角色。
/// 設定檔 Auth:Admins 裡的帳號一定是流程管理員：第一次上線，或流程管理員都離職時用。
/// </summary>
public sealed class RoleBook(BpmDb db, RoleDirectory roles, IConfiguration config) : IRoleMembers
{
    public IReadOnlyList<string> Admins { get; } = config.GetSection("Auth:Admins").Get<string[]>() ?? [];

    public IReadOnlySet<string> Of(string userId)
    {
        if (userId.Length == 0) return new HashSet<string>();
        var mine = db.RoleGrants.Where(g => g.UserId == userId && !db.Employees.Any(e => e.UserId == userId && !e.Active)).Select(g => g.RoleId).ToHashSet();
        mine.IntersectWith(roles.Ids);
        if (Admins.Contains(userId)) mine.Add(CurrentUserExtensions.Designer);
        return mine;
    }

    public async Task<IReadOnlyDictionary<string, List<RefItem>>> LoadAsync(CancellationToken ct) =>
        (await PeopleAsync(ct)).Where(p => p.Active).GroupBy(p => p.RoleId).ToDictionary(g => g.Key, g => g.Select(p => new RefItem(p.UserId, p.Name)).ToList());

    /// <param name="EmployeeId">沒有員工資料時是 null。</param>
    /// <param name="Fixed">設定檔指定的，畫面上不能移除。</param>
    public sealed record Holder(string RoleId, string UserId, string Name, string? EmployeeId, string Department, bool Active, bool Fixed);

    /// <summary>每個角色的人，包含已離職的，照員工編號排。</summary>
    public async Task<List<Holder>> PeopleAsync(CancellationToken ct)
    {
        var grants = await db.RoleGrants.AsNoTracking().ToListAsync(ct);
        foreach (var a in Admins.Where(a => !grants.Any(g => g.RoleId == CurrentUserExtensions.Designer && g.UserId == a))) grants.Add(new() { RoleId = CurrentUserExtensions.Designer, UserId = a, Name = a });
        var ids = grants.Select(g => g.UserId).Distinct().ToList();
        var staff = await db.Employees.AsNoTracking().Where(e => ids.Contains(e.UserId)).Select(e => new { e.UserId, e.Id, e.Name, e.Department, e.Active }).ToDictionaryAsync(e => e.UserId, ct);
        return [.. grants.Where(g => roles.Ids.Contains(g.RoleId)).Select(g =>
        {
            var (e, always) = (staff.GetValueOrDefault(g.UserId), g.RoleId == CurrentUserExtensions.Designer && Admins.Contains(g.UserId));
            return new Holder(g.RoleId, g.UserId, e?.Name ?? g.Name, e?.Id, e?.Department ?? "", always || e?.Active != false, always);
        }).OrderBy(h => h.EmployeeId is null).ThenBy(h => h.EmployeeId, StringComparer.Ordinal).ThenBy(h => h.UserId, StringComparer.Ordinal)];
    }

    /// <summary>加入或移除一個角色並記下來。還沒存。</summary>
    public void Set(string roleId, string userId, string name, bool on, ICurrentUser by, DateTime now)
    {
        if (on) db.RoleGrants.Add(new() { RoleId = roleId, UserId = userId, Name = name });
        else db.RoleGrants.Remove(db.RoleGrants.Local.FirstOrDefault(g => g.RoleId == roleId && g.UserId == userId) ?? new() { RoleId = roleId, UserId = userId });
        db.RoleChanges.Add(new() { At = now, ById = by.Id, ByName = by.Name, RoleId = roleId, UserId = userId, Name = name, Added = on });
    }

    /// <summary>
    /// 員工的登入帳號要改了，角色跟著搬到新帳號。只有流程管理員可以：
    /// 不然人資把別人的帳號換成自己的，就等於拿到他的角色。
    /// </summary>
    public async Task MoveAsync(string from, string to, string name, ICurrentUser by, DateTime now, CancellationToken ct)
    {
        var held = await db.RoleGrants.Where(g => g.UserId == from).ToListAsync(ct);
        if (held.Count == 0) return;
        if (!by.IsDesigner()) throw AppException.Invalid(L.T("這個人有角色，登入帳號要由流程管理員改。"), new Dictionary<string, string> { ["userId"] = L.T("要由流程管理員改") });
        var has = await db.RoleGrants.Where(g => g.UserId == to).Select(g => g.RoleId).ToListAsync(ct);
        foreach (var g in held)
        {
            Set(g.RoleId, from, name, false, by, now);
            if (!has.Contains(g.RoleId)) Set(g.RoleId, to, name, true, by, now);
        }
    }
}
