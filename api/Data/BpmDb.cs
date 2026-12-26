using Bpm.Api.Company;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Bpm.Api.Data;

public sealed class BpmDb : DbContext
{
    // 只寫一列也開交易，才會進 WriteQueue 排隊
    public BpmDb(DbContextOptions<BpmDb> options) : base(options) => Database.AutoTransactionBehavior = AutoTransactionBehavior.Always;

    public DbSet<Form> Forms => Set<Form>();
    public DbSet<FormVersion> FormVersions => Set<FormVersion>();
    public DbSet<Case> Cases => Set<Case>();
    public DbSet<CaseNode> CaseNodes => Set<CaseNode>();
    public DbSet<CaseSigner> CaseSigners => Set<CaseSigner>();
    public DbSet<CaseEvent> CaseEvents => Set<CaseEvent>();
    public DbSet<StoredFile> Files => Set<StoredFile>();
    public DbSet<OwnFlow> OwnFlows => Set<OwnFlow>();
    public DbSet<FlowCache> FlowCache => Set<FlowCache>();

    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<CalendarDay> Calendar => Set<CalendarDay>();
    public DbSet<RosterDay> Roster => Set<RosterDay>();
    public DbSet<CompanySetting> CompanySettings => Set<CompanySetting>();
    public DbSet<LeaveType> LeaveTypes => Set<LeaveType>();
    public DbSet<LeaveGrant> LeaveGrants => Set<LeaveGrant>();
    public DbSet<LeaveRecord> LeaveRecords => Set<LeaveRecord>();
    public DbSet<ImportMapping> ImportMappings => Set<ImportMapping>();

    public DbSet<Identity.RoleGrant> RoleGrants => Set<Identity.RoleGrant>();
    public DbSet<Identity.RoleChange> RoleChanges => Set<Identity.RoleChange>();

    public DbSet<Presence> Presences => Set<Presence>();

    public DbSet<Mail.Letter> Letters => Set<Mail.Letter>();

    public DbSet<Word> Words => Set<Word>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Word>().HasKey(w => new { w.Lang, w.Text });
        b.Entity<Mail.Letter>().HasIndex(m => new { m.State, m.NextTry });
        b.Entity<Mail.Letter>().HasIndex(m => m.CreatedAt);
        b.Entity<Identity.RoleGrant>().HasKey(g => new { g.UserId, g.RoleId });
        b.Entity<Employee>().HasIndex(e => e.UserId).IsUnique();
        b.Entity<Employee>().HasIndex(e => e.DelegateId);
        b.Entity<RosterDay>().HasKey(r => new { r.EmployeeId, r.Date });
        b.Entity<LeaveGrant>().HasIndex(g => g.EmployeeId);
        b.Entity<LeaveRecord>().HasIndex(r => new { r.EmployeeId, r.State });
        b.Entity<LeaveRecord>().HasIndex(r => r.CaseId).IsUnique();
        b.Entity<LeaveRecord>().HasOne(r => r.Case).WithMany().OnDelete(DeleteBehavior.Cascade);
        b.Entity<CaseNode>().HasIndex(n => new { n.State, n.AssigneeId });
        b.Entity<Case>().HasIndex(c => new { c.ApplicantId, c.Status });
        b.Entity<Case>().HasIndex(c => c.UpdatedAt);
        b.Entity<Case>().HasOne(c => c.FormVersion).WithMany().OnDelete(DeleteBehavior.Restrict);
        b.Entity<CaseNode>().HasIndex(n => new { n.CaseId, n.NodeId }).IsUnique();
        b.Entity<CaseNode>().HasIndex(n => new { n.State, n.RoleId });
        // 案件清單：找出經手過的案件
        b.Entity<CaseNode>().HasIndex(n => new { n.RoleId, n.CaseId });
        b.Entity<CaseNode>().HasIndex(n => new { n.AssigneeId, n.CaseId });
        b.Entity<CaseNode>().HasIndex(n => new { n.CompletedById, n.CaseId });
        b.Entity<CaseSigner>().HasIndex(s => new { s.UserId, s.State, s.CaseId });
        b.Entity<CaseSigner>().HasOne(s => s.CaseNode).WithMany(n => n.Signers).HasForeignKey(s => s.CaseNodeId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Case>().HasIndex(c => new { c.FormId, c.Status, c.ApplicantId });
        b.Entity<LeaveRecord>().HasIndex(r => r.CancelCaseId);
        b.Entity<CaseEvent>().HasIndex(e => e.CaseId);
        b.Entity<FormVersion>().HasIndex(v => new { v.FormId, v.Number }).IsUnique();
        b.Entity<StoredFile>().HasIndex(f => f.CaseId);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        // SQLite 讀回來的時間沒有時區資訊；一律當 UTC，輸出 JSON 才會帶 Z
        b.Properties<DateTime>().HaveConversion<UtcConverter>();
        b.Properties<Enum>().HaveConversion<string>().HaveMaxLength(20);
    }

    private sealed class UtcConverter() : ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
}
