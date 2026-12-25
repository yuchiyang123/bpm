using System.ComponentModel.DataAnnotations;
using Bpm.Api.Flow;

namespace Bpm.Api.Data;

/// <summary>設計中的表單。發布時另外存一份 FormVersion，之後再改這裡不影響已發布的版本。</summary>
public sealed class Form
{
    public int Id { get; set; }
    [MaxLength(100)] public string Name { get; set; } = "";
    [MaxLength(500)] public string Description { get; set; } = "";
    /// <summary>單據分類，例如人事、採購。只用來找案件，改了馬上生效，不跟著版本走。</summary>
    [MaxLength(30)] public string Category { get; set; } = "";
    /// <summary>FormAccess：誰可以申請、誰可以看所有案件。改了馬上生效，不跟著版本走。</summary>
    public string AccessJson { get; set; } = "{}";
    public string SchemaJson { get; set; } = "{}";
    public string BindingJson { get; set; } = "{}";
    /// <summary>選流程當下存的一份流程圖。</summary>
    public string? FlowJson { get; set; }
    public int? FlowVersionId { get; set; }
    [ConcurrencyCheck] public int Revision { get; set; }
    /// <summary>上次發布時的 Revision，用來看有沒有還沒發布的修改。</summary>
    public int? PublishedRevision { get; set; }
    public int? CurrentVersionId { get; set; }
    public bool Archived { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    [MaxLength(100)] public string UpdatedBy { get; set; } = "";
}

/// <summary>在這個系統裡畫的流程。表單選用時會存一份快照，所以之後再改不影響已經選用的表單。</summary>
public sealed class OwnFlow
{
    public int Id { get; set; }
    [MaxLength(100)] public string Name { get; set; } = "";
    /// <summary>FlowSnapshot，編號與版次以這一列為準。</summary>
    public string FlowJson { get; set; } = "{}";
    [ConcurrencyCheck] public int Revision { get; set; }
    public DateTime UpdatedAt { get; set; }
    [MaxLength(100)] public string UpdatedBy { get; set; } = "";
}

/// <summary>發布出去的快照，不會再改。案件綁在這上面。</summary>
public sealed class FormVersion
{
    public int Id { get; set; }
    public int FormId { get; set; }
    public int Number { get; set; }
    [MaxLength(100)] public string Name { get; set; } = "";
    [MaxLength(500)] public string Description { get; set; } = "";
    public string SchemaJson { get; set; } = "";
    public string BindingJson { get; set; } = "";
    public string FlowJson { get; set; } = "";
    public DateTime PublishedAt { get; set; }
    [MaxLength(100)] public string PublishedBy { get; set; } = "";
}

public enum CaseStatus { Draft, Running, Completed, Stuck, Withdrawn }

public sealed class Case
{
    public int Id { get; set; }
    public int FormId { get; set; }
    public int FormVersionId { get; set; }
    public FormVersion FormVersion { get; set; } = null!;
    [MaxLength(200)] public string Title { get; set; } = "";
    [MaxLength(100)] public string ApplicantId { get; set; } = "";
    [MaxLength(100)] public string ApplicantName { get; set; } = "";
    /// <summary>送出當時申請人有哪些角色；輪到自己的角色時要改送主管。</summary>
    [MaxLength(500)] public string ApplicantRolesJson { get; set; } = "[]";
    public CaseStatus Status { get; set; }
    public string DataJson { get; set; } = "{}";
    /// <summary>走過的連線（流程快照裡的順序）。</summary>
    public string TakenEdgesJson { get; set; } = "[]";
    /// <summary>結案時最後經過的關卡，例如「歸檔」或「駁回通知」。</summary>
    [MaxLength(200)] public string? Outcome { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    /// <summary>每次更新加一。兩個人同時處理時，後存的那個會失敗。</summary>
    [ConcurrencyCheck] public int Version { get; set; }
    public List<CaseNode> Nodes { get; set; } = [];
    public List<CaseEvent> Events { get; set; } = [];
}

/// <summary>案件走到的關卡。還沒走到的不會有資料。</summary>
public sealed class CaseNode
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public Case Case { get; set; } = null!;
    [MaxLength(100)] public string NodeId { get; set; } = "";
    [MaxLength(200)] public string Name { get; set; } = "";
    [MaxLength(100)] public string? RoleId { get; set; }
    /// <summary>指定給某個人（申請人的主管）時，那個人的登入帳號與姓名。</summary>
    [MaxLength(100)] public string? AssigneeId { get; set; }
    [MaxLength(100)] public string? AssigneeName { get; set; }
    public NodeState State { get; set; }
    public int Order { get; set; }
    public string? Reason { get; set; }
    public DateTime ArrivedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    [MaxLength(100)] public string? CompletedBy { get; set; }
    [MaxLength(100)] public string? CompletedById { get; set; }
}

public enum CaseEventType { Submitted, Waiting, Completed, AutoPassed, Joining, Notice, Stuck, Finished, Withdrawn, Reopened }

public sealed class CaseEvent
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public DateTime At { get; set; }
    public CaseEventType Type { get; set; }
    [MaxLength(100)] public string? NodeId { get; set; }
    [MaxLength(200)] public string? NodeName { get; set; }
    [MaxLength(100)] public string? ActorName { get; set; }
    [MaxLength(100)] public string? RoleName { get; set; }
    public string? Message { get; set; }
    /// <summary>通知類事件的動作類型（1 通知、2 傳送訊息、3 指派）。</summary>
    public int? ActionType { get; set; }
    /// <summary>這個人這一次填的值。</summary>
    public string? DataJson { get; set; }
}

public sealed class StoredFile
{
    public Guid Id { get; set; }
    [MaxLength(255)] public string Name { get; set; } = "";
    public long Size { get; set; }
    [MaxLength(100)] public string UploaderId { get; set; } = "";
    /// <summary>送出後綁到案件；還沒綁的只有上傳的人能看。</summary>
    public int? CaseId { get; set; }
    public DateTime UploadedAt { get; set; }
}

/// <summary>主站流程 API 的回應快取。Key 是 list 或 versionId。</summary>
public sealed class FlowCache
{
    [Key, MaxLength(50)] public string Key { get; set; } = "";
    public string Json { get; set; } = "";
    public DateTime FetchedAt { get; set; }
}
