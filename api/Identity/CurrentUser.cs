namespace Bpm.Api.Identity;

/// <summary>
/// 整個後端只從這裡知道「現在是誰」。之後接 Mini-SSO 時，實作這個介面、在 Program.cs 換掉註冊即可，
/// 其他程式都不用改。Id 要穩定不變（案件用它記錄申請人與簽核人），Roles 放 appsettings 的 Roles 裡定義的角色代號。
/// </summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }
    string Id { get; }
    string Name { get; }
    IReadOnlySet<string> Roles { get; }
}

public static class CurrentUserExtensions
{
    public const string Designer = "designer";
    public const string Hr = "hr";
    public static bool IsDesigner(this ICurrentUser u) => u.Roles.Contains(Designer);
    /// <summary>可以維護公司資料：人資與流程管理員。</summary>
    public static bool IsHr(this ICurrentUser u) => u.Roles.Contains(Hr) || u.IsDesigner();
}

/// <summary>沒有設定登入方式時用的：誰都不是，所有需要身分的 API 一律 401。</summary>
public sealed class NobodyCurrentUser : ICurrentUser
{
    public bool IsAuthenticated => false;
    public string Id => "";
    public string Name => "";
    public IReadOnlySet<string> Roles { get; } = new HashSet<string>();
}

public sealed record Role(string Id, string Name, string[]? Keywords = null);

/// <summary>系統裡有哪些角色，來自設定檔的 Roles。</summary>
public sealed class RoleDirectory(IConfiguration config)
{
    public IReadOnlyList<Role> All { get; } = config.GetSection("Roles").Get<List<Role>>() ?? [];
    public IReadOnlySet<string> Ids => _ids ??= All.Select(r => r.Id).ToHashSet();
    private HashSet<string>? _ids;

    public string NameOf(string? id) => L.T(RawName(id));
    public string NameOf(Forms.StageSetting s) => s is { RoleId: Company.Approvers.Person, PersonName: { Length: > 0 } name } ? name : NameOf(s.RoleId);
    /// <summary>沒翻譯的名稱，要存起來的時候用。</summary>
    public string RawName(string? id) => Company.Approvers.All.FirstOrDefault(a => a.Id == id).Name ?? All.FirstOrDefault(r => r.Id == id)?.Name ?? id ?? "";

    /// <summary>從關卡名稱猜負責角色：取最長的相符關鍵字（「財務長簽核」是財務長，不是財務）。</summary>
    public string? Guess(string stageName) => All
        .SelectMany(r => (r.Keywords ?? []).Append(r.Name).Select(k => (r.Id, Keyword: k)))
        .Where(x => stageName.Contains(x.Keyword, StringComparison.OrdinalIgnoreCase))
        .OrderByDescending(x => x.Keyword.Length).Select(x => x.Id).FirstOrDefault();
}
