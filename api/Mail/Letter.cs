using System.ComponentModel.DataAnnotations;

namespace Bpm.Api.Mail;

public enum LetterState
{
    /// <summary>等著寄，或寄失敗等著再試。</summary>
    Waiting,
    Sent,
    /// <summary>模擬寄信：內容都寫好了，但沒有真的寄出去。</summary>
    Simulated,
    Failed,
    /// <summary>不知道要寄到哪裡：員工資料沒有 Email，或不知道這個角色有哪些人。</summary>
    NoAddress,
}

/// <summary>一封通知信。和案件的變動一起存進資料庫，所以案件存成功就一定有信，沒存成功就不會有；再由 MailRoom 寄出去。</summary>
public sealed class Letter
{
    public int Id { get; set; }
    public int? CaseId { get; set; }
    /// <summary>收件人的登入帳號。不知道角色有哪些人時是空的。</summary>
    [MaxLength(100)] public string ToId { get; set; } = "";
    [MaxLength(200)] public string ToName { get; set; } = "";
    [MaxLength(200)] public string Address { get; set; } = "";
    [MaxLength(300)] public string Subject { get; set; } = "";
    public string Body { get; set; } = "";
    /// <summary>內容用到限閱欄位的條件，寄信紀錄裡不能顯示。</summary>
    public bool Secret { get; set; }
    public LetterState State { get; set; }
    public int Tries { get; set; }
    [MaxLength(500)] public string? Error { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime NextTry { get; set; }
    public DateTime? SentAt { get; set; }
}
