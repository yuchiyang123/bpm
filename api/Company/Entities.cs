using System.ComponentModel.DataAnnotations;
using Bpm.Api.Data;

namespace Bpm.Api.Company;

/// <summary>員工。主管、代理人都指到另一位員工；登入帳號對應 ICurrentUser.Id。</summary>
public sealed class Employee
{
    /// <summary>員工編號，匯入時用它認人。</summary>
    [MaxLength(50)] public string Id { get; set; } = "";
    [MaxLength(100)] public string UserId { get; set; } = "";
    [MaxLength(100)] public string Name { get; set; } = "";
    [MaxLength(100)] public string Department { get; set; } = "";
    [MaxLength(100)] public string Title { get; set; } = "";
    [MaxLength(200)] public string Email { get; set; } = "";
    /// <summary>公司電話的分機。</summary>
    [MaxLength(20)] public string Extension { get; set; } = "";
    /// <summary>頭像，指到上傳的檔案。</summary>
    public Guid? PhotoId { get; set; }
    [MaxLength(50)] public string? ManagerId { get; set; }
    /// <summary>不在時替他簽核的人。請假核准期間自動生效；其他時候用 DelegateFrom／To 指定。</summary>
    [MaxLength(50)] public string? DelegateId { get; set; }
    public DateOnly? DelegateFrom { get; set; }
    public DateOnly? DelegateTo { get; set; }
    public DateOnly? HireDate { get; set; }
    /// <summary>最後工作日。過了這天自動變成離職，之後也不能請假。</summary>
    public DateOnly? EndDate { get; set; }
    /// <summary>部分工時的人每週約定上班幾小時；空的是全時。特休照比例給。</summary>
    public decimal? WeeklyHours { get; set; }
    /// <summary>年資從哪天算，和到職日不同時才填：留職停薪、回任、集團轉調。</summary>
    public DateOnly? SeniorityDate { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped] public DateOnly? SeniorityStart => SeniorityDate ?? HireDate;
    /// <summary>固定的班別；空的用公司預設班。</summary>
    [MaxLength(20)] public string? ShiftId { get; set; }
    public bool Active { get; set; } = true;
    /// <summary>公司自己多出來的欄位，匯入時可以保留。</summary>
    public string CustomJson { get; set; } = "{}";
}

/// <summary>某個人最近一次登入和最近一次有動作的時間。</summary>
public sealed class Presence
{
    [Key, MaxLength(100)] public string UserId { get; set; } = "";
    public DateTime LoginAt { get; set; }
    public DateTime SeenAt { get; set; }
}

/// <summary>班別。時間是當天零點起的分鐘數，下班早於上班代表跨到隔天。</summary>
public sealed class Shift
{
    [MaxLength(20)] public string Id { get; set; } = "";
    [MaxLength(50)] public string Name { get; set; } = "";
    public int Start { get; set; }
    public int End { get; set; }
    public int? BreakStart { get; set; }
    public int? BreakEnd { get; set; }
}

/// <summary>和每週固定休假日不一樣的日子：國定假日、補班日、公司自訂假日。</summary>
public sealed class CalendarDay
{
    [Key] public DateOnly Date { get; set; }
    public bool IsWorkday { get; set; }
    [MaxLength(100)] public string Name { get; set; } = "";
}

/// <summary>某個人某一天的排班，比公司日曆優先。ShiftId 是 null 代表排休。</summary>
public sealed class RosterDay
{
    [MaxLength(50)] public string EmployeeId { get; set; } = "";
    public DateOnly Date { get; set; }
    [MaxLength(20)] public string? ShiftId { get; set; }
}

public sealed class CompanySetting
{
    public int Id { get; set; } = 1;
    /// <summary>每週固定休假，0 是星期日。</summary>
    [MaxLength(20)] public string WeeklyOff { get; set; } = "0,6";
    [MaxLength(20)] public string DefaultShiftId { get; set; } = "";
    public int UtcOffsetMinutes { get; set; } = 480;
}

public enum LeaveUnit { Day, HalfDay, Hour, HalfHour }

/// <summary>額度怎麼來。Manual：人資發放或匯入；Anniversary：依年資，到職日起算；Calendar：依年資，每年 1/1 起算。</summary>
public enum GrantRule { Manual, Anniversary, Calendar }

public sealed class LeaveType
{
    [MaxLength(20)] public string Id { get; set; } = "";
    [MaxLength(50)] public string Name { get; set; } = "";
    public LeaveUnit Unit { get; set; }
    public bool UsesQuota { get; set; }
    public GrantRule Grant { get; set; }
    /// <summary>滿一年以後，每年比法定多給幾天。</summary>
    public decimal ExtraDays { get; set; }
    public bool NeedsProof { get; set; }
    /// <summary>期間內的假日也算進去。</summary>
    public bool CountHolidays { get; set; }
    public bool Enabled { get; set; }
    public int Sort { get; set; }
    [MaxLength(300)] public string Note { get; set; } = "";
}

/// <summary>發給員工的額度。用分鐘記，負數是扣回。</summary>
public sealed class LeaveGrant
{
    public int Id { get; set; }
    [MaxLength(50)] public string EmployeeId { get; set; } = "";
    [MaxLength(20)] public string LeaveTypeId { get; set; } = "";
    public int Minutes { get; set; }
    public DateOnly ValidFrom { get; set; }
    public DateOnly ValidTo { get; set; }
    [MaxLength(200)] public string Note { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    [MaxLength(100)] public string CreatedBy { get; set; } = "";
    public const string ImportMark = "匯入";
    [System.ComponentModel.DataAnnotations.Schema.NotMapped] public bool IsImported => Note.StartsWith(ImportMark, StringComparison.Ordinal);
}

/// <summary>Held：簽核中先保留；Approved：核准；Cancelled：駁回、撤回或銷假，額度退回。</summary>
public enum LeaveState { Held, Approved, Cancelled }

/// <summary>一張請假單佔用的時間。送出時算好就不再變，之後改日曆或班表都不影響。</summary>
public sealed class LeaveRecord
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public Case Case { get; set; } = null!;
    [MaxLength(50)] public string EmployeeId { get; set; } = "";
    [MaxLength(20)] public string LeaveTypeId { get; set; } = "";
    [MaxLength(50)] public string TypeName { get; set; } = "";
    public bool UsesQuota { get; set; }
    public int Minutes { get; set; }
    public decimal Days { get; set; }
    /// <summary>公司當地時間 yyyy-MM-ddTHH:mm，可以直接比大小。</summary>
    [MaxLength(16)] public string From { get; set; } = "";
    [MaxLength(16)] public string To { get; set; } = "";
    public string PartsJson { get; set; } = "[]";
    public LeaveState State { get; set; }
    /// <summary>正在辦銷假的案件。</summary>
    public int? CancelCaseId { get; set; }
}

/// <summary>每種匯入上次用的欄位對應，下次直接套用。</summary>
public sealed class ImportMapping
{
    [Key, MaxLength(20)] public string Kind { get; set; } = "";
    public string Json { get; set; } = "{}";
}
