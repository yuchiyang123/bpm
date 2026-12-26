using System.Globalization;
using Bpm.Api.Components;
using Bpm.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Bpm.Api.Identity;

/// <summary>
/// 測試用的角色切換：前端在 X-Dev-User 標頭說自己是誰，後端就信。沒有任何保護，
/// 所以只有設定 Auth:Mode = DevSwitch 時才會註冊。接好 Mini-SSO 之後整個檔案可以刪掉。
/// </summary>
public static class DevSwitch
{
    public const string Mode = "DevSwitch";
    public const string Header = "X-Dev-User";
    /// <summary>匯入以前的紀錄時，說這個動作是什麼時候做的（UTC）。</summary>
    public const string TimeHeader = "X-Dev-Time";

    public sealed record DevUser(string Id, string Name, string Title, string[] Roles);

    private static readonly DevUser[] Users =
    [
        new("applicant", "周以安", "申請人", []),
        new("intake", "江宜庭", "收件窗口", ["intake"]),
        new("procurement", "簡立群", "採購", ["procurement"]),
        new("compliance", "方詠晴", "法遵", ["compliance"]),
        new("legal", "沈柏勳", "法務", ["legal"]),
        new("security", "魏子軒", "資安", ["security"]),
        new("finance", "蘇曼如", "財務", ["finance"]),
        new("manager", "許文柏", "主管", ["manager"]),
        new("manager2", "葉佳穎", "主管（代理）", ["manager"]),
        new("director", "邱振宇", "處長", ["director"]),
        new("cfo", "高雅琪", "財務長", ["cfo"]),
        new("ceo", "陸承恩", "總經理", ["ceo"]),
        new("board", "范書瑋", "董事會秘書", ["board"]),
        new("it", "羅子晴", "資訊人員", ["it"]),
        new("warehouse", "江柏宇", "倉管", ["warehouse"]),
        new("audit", "梁庭瑜", "內部稽核", ["audit"]),
        new("hr", "林書妤", "人資", ["hr"]),
        new("designer", "戴明哲", "流程管理員", ["designer"]),
    ];

    public static void AddDevSwitch(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HeaderCurrentUser>();
        services.AddScoped<IRoleMembers, DevRoleMembers>();
        services.AddSingleton<TimeProvider, HeaderClock>();
    }

    public static void MapDevSwitch(this IEndpointRouteBuilder app) => app.MapGet("/api/dev/users", async (string? q, BpmDb db, CancellationToken ct) =>
    {
        var fixedUsers = Users.Select(u => u with { Title = L.T(u.Title) });
        if (q?.Trim() is not { Length: > 0 } text) return fixedUsers;
        // 匯入的員工也能扮演：沒有角色，但主管照樣簽得到部屬的單
        var ids = Users.Select(u => u.Id).ToList();
        var staff = await db.Employees.AsNoTracking().Where(e => e.Active && !ids.Contains(e.UserId) && (e.Name.Contains(text) || e.Id.Contains(text) || e.Department.Contains(text)))
            .OrderBy(e => e.Id).Take(30).Select(e => new { e.UserId, e.Name, e.Department, e.Title }).ToListAsync(ct);
        return fixedUsers.Where(u => u.Name.Contains(text) || u.Title.Contains(text, StringComparison.OrdinalIgnoreCase)).Concat(staff.Select(e => new DevUser(e.UserId, e.Name, $"{e.Department} {e.Title}".Trim(), [])));
    });

    private sealed class DevRoleMembers(BpmDb db) : IRoleMembers
    {
        public async Task<IReadOnlyDictionary<string, List<RefItem>>> LoadAsync(CancellationToken ct)
        {
            var ids = Users.Select(u => u.Id).ToList();
            var left = await db.Employees.Where(e => !e.Active && ids.Contains(e.UserId)).Select(e => e.UserId).ToListAsync(ct);
            return Users.Where(u => !left.Contains(u.Id)).SelectMany(u => u.Roles.Select(r => (Role: r, u.Id, u.Name))).GroupBy(x => x.Role).ToDictionary(g => g.Key, g => g.Select(x => new RefItem(x.Id, x.Name)).ToList());
        }
    }

    private sealed class HeaderClock(IHttpContextAccessor http) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            DateTimeOffset.TryParse(http.HttpContext?.Request.Headers[TimeHeader].ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) ? at : base.GetUtcNow();
    }

    private sealed class HeaderCurrentUser(IHttpContextAccessor http, BpmDb db) : ICurrentUser
    {
        private readonly DevUser? _user = Find(http.HttpContext?.Request.Headers[Header].ToString() ?? "", db);
        private static DevUser? Find(string id, BpmDb db) => id.Length == 0 ? null : Users.FirstOrDefault(u => u.Id == id)
            ?? db.Employees.Where(e => e.UserId == id && e.Active).Select(e => new { e.UserId, e.Name, e.Title }).AsEnumerable().Select(e => new DevUser(e.UserId, e.Name, e.Title, [])).FirstOrDefault();
        public bool IsAuthenticated => _user is not null;
        public string Id => _user?.Id ?? "";
        public string Name => _user?.Name ?? "";
        public IReadOnlySet<string> Roles => _user?.Roles.ToHashSet() ?? [];
    }
}
