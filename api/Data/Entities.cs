using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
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

public enum CaseStatus
{
    Draft, Running, Completed, Stuck, Withdrawn,
    /// <summary>退回給申請人修改，等他重新送出。</summary>
    Returned,
}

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
    public List<CaseSigner> Signers { get; set; } = [];
}

public enum SignerState
{
    /// <summary>等他回覆。</summary>
    Asked,
    Agreed,
    Objected,
    /// <summary>不用回了：負責的人取消，或這一關已經退回、撤回。</summary>
    Cancelled,
    /// <summary>不是加簽，是把這一關轉給別人的人。留著紀錄他才看得到案件。</summary>
    Handed,
}

/// <summary>某一關除了負責的人以外，被請來加簽的人。</summary>
public sealed class CaseSigner
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public int CaseNodeId { get; set; }
    public CaseNode CaseNode { get; set; } = null!;
    [MaxLength(100)] public string UserId { get; set; } = "";
    [MaxLength(100)] public string Name { get; set; } = "";
    public SignerState State { get; set; }
    /// <summary>請他看什麼。</summary>
    [MaxLength(500)] public string Reason { get; set; } = "";
    /// <summary>他的意見。</summary>
    [MaxLength(500)] public string Comment { get; set; } = "";
    /// <summary>請他看的附件，和他回覆時附上的（List&lt;FileRef&gt;）。</summary>
    public string? AskFilesJson { get; set; }
    public string? FilesJson { get; set; }
    [MaxLength(100)] public string AskedBy { get; set; } = "";
    public DateTime AskedAt { get; set; }
    public DateTime? AnsweredAt { get; set; }
}

public enum CaseEventType
{
    Submitted, Waiting, Completed, AutoPassed, Joining, Notice, Stuck, Finished, Withdrawn, Reopened,
    /// <summary>以下幾種的 RoleName 是對象：轉給誰、請誰加簽、退回到哪一關（空的是申請人）。Message 是原因或意見。</summary>
    Transferred, SignerAsked, SignerAgreed, SignerObjected, SignerCancelled, Returned, Resubmitted,
}

public sealed class CaseEvent
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public DateTime At { get; set; }
    public CaseEventType Type { get; set; }
    [MaxLength(100)] public string? NodeId { get; set; }
    [MaxLength(200)] public string? NodeName { get; set; }
    /// <summary>誰做的（登入帳號）。加這一欄以前的紀錄是空的。</summary>
    [MaxLength(100)] public string? ActorId { get; set; }
    [MaxLength(100)] public string? ActorName { get; set; }
    /// <summary>對象是人的時候，那個人的登入帳號：轉給誰、請誰加簽、等誰處理。</summary>
    [MaxLength(100)] public string? PersonId { get; set; }
    [MaxLength(100)] public string? RoleName { get; set; }
    public string? Message { get; set; }
    /// <summary>通知類事件的動作類型（1 通知、2 傳送訊息、3 指派）。</summary>
    public int? ActionType { get; set; }
    /// <summary>這個人這一次填的值。</summary>
    public string? DataJson { get; set; }
    /// <summary>加簽時附上的檔案（List&lt;FileRef&gt;）。看得到案件的人都能下載。</summary>
    public string? FilesJson { get; set; }
    /// <summary>通知要寄給誰。只有剛發生、還沒寄信的時候用，不存。</summary>
    [NotMapped] public Flow.Recipient? NotifyTo { get; set; }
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
