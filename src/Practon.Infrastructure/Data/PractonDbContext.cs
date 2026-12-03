using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Practon.Domain.Entities;
using Practon.Infrastructure.Identity;

namespace Practon.Infrastructure.Data;

public sealed class PractonDbContext : IdentityDbContext<ApplicationUser>
{
    public PractonDbContext(DbContextOptions<PractonDbContext> options)
        : base(options) { }

    public DbSet<StudentGroup> StudentGroups => Set<StudentGroup>();
    public DbSet<TrainingSystem> TrainingSystems => Set<TrainingSystem>();
    public DbSet<SystemAsset> SystemAssets => Set<SystemAsset>();
    public DbSet<Lab> Labs => Set<Lab>();
    public DbSet<LabVersion> LabVersions => Set<LabVersion>();
    public DbSet<LabHint> LabHints => Set<LabHint>();
    public DbSet<LabResource> LabResources => Set<LabResource>();
    public DbSet<StudentLabAssignment> Assignments => Set<StudentLabAssignment>();
    public DbSet<LabSubmission> Submissions => Set<LabSubmission>();
    public DbSet<SubmissionEvidence> SubmissionEvidence => Set<SubmissionEvidence>();
    public DbSet<LabReview> Reviews => Set<LabReview>();
    public DbSet<StudentLabProgress> Progress => Set<StudentLabProgress>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<PlatformSetting> PlatformSettings => Set<PlatformSetting>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<StudentGroup>().HasIndex(x => x.Code).IsUnique();
        builder.Entity<TrainingSystem>().HasIndex(x => x.Code).IsUnique();
        builder.Entity<SystemAsset>().HasIndex(x => x.AssetCode).IsUnique();

        builder.Entity<Lab>(e =>
        {
            e.HasIndex(x => x.LabCode).IsUnique();
            e.HasOne(x => x.PrimarySystem)
             .WithMany(s => s.Labs)
             .HasForeignKey(x => x.PrimarySystemId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LabVersion>(e =>
        {
            e.HasIndex(x => new { x.LabId, x.VersionNumber }).IsUnique();
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne(x => x.Lab)
             .WithMany(l => l.Versions)
             .HasForeignKey(x => x.LabId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StudentLabAssignment>(e =>
        {
            e.HasIndex(x => new { x.StudentId, x.LabId }).IsUnique();
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne(x => x.Lab)
             .WithMany()
             .HasForeignKey(x => x.LabId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LabSubmission>(e =>
        {
            e.HasIndex(x => new { x.StudentId, x.Status });
            e.HasIndex(x => x.SubmittedUtc);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne(x => x.Assignment)
             .WithMany()
             .HasForeignKey(x => x.AssignmentId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.LabVersion)
             .WithMany()
             .HasForeignKey(x => x.LabVersionId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<SubmissionEvidence>(e =>
        {
            e.HasOne(x => x.Submission)
             .WithMany(s => s.Evidence)
             .HasForeignKey(x => x.SubmissionId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<LabReview>(e =>
        {
            e.HasIndex(x => x.ReviewCommandId).IsUnique();
            e.HasOne(x => x.Submission)
             .WithMany()
             .HasForeignKey(x => x.SubmissionId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StudentLabProgress>(e =>
        {
            e.HasIndex(x => new { x.StudentId, x.LabId }).IsUnique();
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne(x => x.Lab)
             .WithMany()
             .HasForeignKey(x => x.LabId)
             .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<PlatformSetting>().Property(x => x.RowVersion).IsRowVersion();
    }
}