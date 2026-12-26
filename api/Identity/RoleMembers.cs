using Bpm.Api.Components;

namespace Bpm.Api.Identity;

/// <summary>
/// 每個角色有哪些人，用來告訴大家「會送給誰」和決定通知信寄給誰；誰能簽看 ICurrentUser.Roles。
/// 預設是 RoleBook。角色改由登入系統管時，這兩個要一起換掉。
/// </summary>
public interface IRoleMembers
{
    /// <summary>角色代號 → 在職的人（登入帳號、姓名）。</summary>
    Task<IReadOnlyDictionary<string, List<RefItem>>> LoadAsync(CancellationToken ct);
}

public static class RoleMembersExtensions
{
    /// <summary>這個角色除了申請人以外的人。申請人不能簽自己的單。</summary>
    public static List<RefItem> Of(this IReadOnlyDictionary<string, List<RefItem>> members, string? roleId, string applicantId) =>
        [.. (members.GetValueOrDefault(roleId ?? "") ?? []).Where(p => p.Id != applicantId)];

    /// <summary>「許文柏、葉佳穎（主管）」；人多只列前三位，不知道有誰就只寫角色。</summary>
    public static string Label(IReadOnlyList<RefItem> people, string role)
    {
        if (people.Count == 0) return role;
        var names = string.Join(L.T("、"), people.Take(3).Select(p => p.Name));
        if (people.Count > 3) names = L.T($"{names} 等 {people.Count} 人");
        return role.Length == 0 ? names : L.T($"{names}（{role}）");
    }
}
