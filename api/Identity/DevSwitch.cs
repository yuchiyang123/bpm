namespace Bpm.Api.Identity;

/// <summary>
/// 測試用的角色切換：前端在 X-Dev-User 標頭說自己是誰，後端就信。沒有任何保護，
/// 所以只有設定 Auth:Mode = DevSwitch 時才會註冊。接好 Mini-SSO 之後整個檔案可以刪掉。
/// </summary>
public static class DevSwitch
{
    public const string Mode = "DevSwitch";
    public const string Header = "X-Dev-User";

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
        new("audit", "梁庭瑜", "內部稽核", ["audit"]),
        new("hr", "林書妤", "人資", ["hr"]),
        new("designer", "戴明哲", "流程管理員", ["designer"]),
    ];

    public static void AddDevSwitch(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HeaderCurrentUser>();
    }

    public static void MapDevSwitch(this IEndpointRouteBuilder app) => app.MapGet("/api/dev/users", () => Users.Select(u => u with { Title = L.T(u.Title) }));

    private sealed class HeaderCurrentUser(IHttpContextAccessor http) : ICurrentUser
    {
        private readonly DevUser? _user = Users.FirstOrDefault(u => u.Id == http.HttpContext?.Request.Headers[Header].ToString());
        public bool IsAuthenticated => _user is not null;
        public string Id => _user?.Id ?? "";
        public string Name => _user?.Name ?? "";
        public IReadOnlySet<string> Roles => _user?.Roles.ToHashSet() ?? [];
    }
}
