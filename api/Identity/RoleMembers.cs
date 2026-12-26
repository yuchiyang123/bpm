using Bpm.Api.Components;

namespace Bpm.Api.Identity;

/// <summary>
/// 每個角色有哪些人，只用來告訴大家「會送給誰」，不影響誰能簽（那個看 ICurrentUser.Roles）。
/// 角色是登入系統管的，所以接 Mini-SSO 時也要實作這個；沒接的話畫面只寫得出角色名稱。
/// </summary>
public interface IRoleMembers
{
    /// <summary>角色代號 → 在職的人（登入帳號、姓名）。</summary>
    Task<IReadOnlyDictionary<string, List<RefItem>>> LoadAsync(CancellationToken ct);
}

public sealed class UnknownRoleMembers : IRoleMembers
{
    public Task<IReadOnlyDictionary<string, List<RefItem>>> LoadAsync(CancellationToken ct) => Task.FromResult<IReadOnlyDictionary<string, List<RefItem>>>(new Dictionary<string, List<RefItem>>());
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
