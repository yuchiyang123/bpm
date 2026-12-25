using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Bpm.Api.Data;

public sealed class BpmDb(DbContextOptions<BpmDb> options) : DbContext(options)
{
    public DbSet<Form> Forms => Set<Form>();
    public DbSet<FormVersion> FormVersions => Set<FormVersion>();
    public DbSet<Case> Cases => Set<Case>();
    public DbSet<CaseNode> CaseNodes => Set<CaseNode>();
    public DbSet<CaseEvent> CaseEvents => Set<CaseEvent>();
    public DbSet<StoredFile> Files => Set<StoredFile>();
    public DbSet<FlowCache> FlowCache => Set<FlowCache>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Case>().HasIndex(c => new { c.ApplicantId, c.Status });
        b.Entity<Case>().HasIndex(c => c.UpdatedAt);
        b.Entity<Case>().HasOne(c => c.FormVersion).WithMany().OnDelete(DeleteBehavior.Restrict);
        b.Entity<CaseNode>().HasIndex(n => new { n.CaseId, n.NodeId }).IsUnique();
        b.Entity<CaseNode>().HasIndex(n => new { n.State, n.RoleId });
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
