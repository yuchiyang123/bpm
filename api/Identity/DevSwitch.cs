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

    /// <param name="Roles">第一次啟動時給的角色；之後在「公司資料」的「角色」改。</param>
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
        services.AddSingleton<TimeProvider, HeaderClock>();
    }

    /// <summary>從來沒設定過角色時，照上面的名單給一次。</summary>
    public static async Task SeedRolesAsync(BpmDb db)
    {
        if (await db.RoleGrants.AnyAsync() || await db.RoleChanges.AnyAsync()) return;
        db.RoleGrants.AddRange(Users.SelectMany(u => u.Roles.Select(r => new RoleGrant { RoleId = r, UserId = u.Id, Name = u.Name })));
        await db.SaveChangesAsync();
    }

    public static void MapDevSwitch(this IEndpointRouteBuilder app) => app.MapGet("/api/dev/users", async (string? q, BpmDb db, RoleBook book, CancellationToken ct) =>
    {
        var roles = (await book.PeopleAsync(ct)).Where(p => p.Active).ToLookup(p => p.UserId, p => p.RoleId);
        var ids = Users.Select(u => u.Id).ToList();
        var fixedUsers = Users.Select(u => u with { Title = L.T(u.Title), Roles = [.. roles[u.Id]] });
        var others = db.Employees.AsNoTracking().Where(e => e.Active && !ids.Contains(e.UserId));
        // 匯入的員工也能扮演：有角色的直接列出來，其他的用找的
        var text = q?.Trim() ?? "";
        if (text.Length > 0)
        {
            fixedUsers = fixedUsers.Where(u => u.Name.Contains(text) || u.Title.Contains(text, StringComparison.OrdinalIgnoreCase));
            others = others.Where(e => e.Name.Contains(text) || e.Id.Contains(text) || e.Department.Contains(text));
        }
        else others = others.Where(e => db.RoleGrants.Any(g => g.UserId == e.UserId));
        var staff = await others.OrderBy(e => e.Id).Take(30).Select(e => new { e.UserId, e.Name, e.Department, e.Title }).ToListAsync(ct);
        return fixedUsers.Concat(staff.Select(e => new DevUser(e.UserId, e.Name, $"{e.Department} {e.Title}".Trim(), [.. roles[e.UserId]])));
    });

    private sealed class HeaderClock(IHttpContextAccessor http) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() =>
            DateTimeOffset.TryParse(http.HttpContext?.Request.Headers[TimeHeader].ToString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var at) ? at : base.GetUtcNow();
    }

    private sealed class HeaderCurrentUser : ICurrentUser
    {
        private readonly DevUser? _user;
        public HeaderCurrentUser(IHttpContextAccessor http, BpmDb db, RoleBook book)
        {
            _user = Find(http.HttpContext?.Request.Headers[Header].ToString() ?? "", db);
            Roles = book.Of(Id);
        }
        private static DevUser? Find(string id, BpmDb db) => id.Length == 0 ? null : Users.FirstOrDefault(u => u.Id == id)
            ?? db.Employees.Where(e => e.UserId == id && e.Active).Select(e => new { e.UserId, e.Name, e.Title }).AsEnumerable().Select(e => new DevUser(e.UserId, e.Name, e.Title, [])).FirstOrDefault();
        public bool IsAuthenticated => _user is not null;
        public string Id => _user?.Id ?? "";
        public string Name => _user?.Name ?? "";
        public IReadOnlySet<string> Roles { get; }
    }
}
