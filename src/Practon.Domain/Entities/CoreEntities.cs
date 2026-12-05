using Practon.Domain.Enums;

namespace Practon.Domain.Entities;

public sealed class StudentGroup
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public bool Active { get; set; } = true;
}

public sealed class TrainingSystem
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }
    public PublicationStatus PublicationStatus { get; set; } = PublicationStatus.Published;
    public string? ScenarioAlias { get; set; }
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<Lab> Labs { get; set; } = new List<Lab>();
    public ICollection<SystemAsset> Assets { get; set; } = new List<SystemAsset>();
}

public sealed class SystemAsset
{
    public int Id { get; set; }
    public int SystemId { get; set; }
    public TrainingSystem System { get; set; } = null!;
    public string AssetCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string AssetType { get; set; } = string.Empty;
    public string? InternalHostnameAlias { get; set; }
    public string? TemplateKey { get; set; }
    public string Visibility { get; set; } = "Internal";
}

public sealed class Lab
{
    public int Id { get; set; }
    public string LabCode { get; set; } = string.Empty;
    public int PrimarySystemId { get; set; }
    public TrainingSystem PrimarySystem { get; set; } = null!;
    public LabTrack Track { get; set; } = LabTrack.Application;
    public int? CurrentVersionId { get; set; }
    public PublicationStatus PublicationStatus { get; set; } = PublicationStatus.Draft;
    public int DisplayOrder { get; set; }
    public string CreatedById { get; set; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<LabVersion> Versions { get; set; } = new List<LabVersion>();
}

public sealed class LabVersion
{
    public int Id { get; set; }
    public int LabId { get; set; }
    public Lab Lab { get; set; } = null!;
    public int VersionNumber { get; set; } = 1;
    public string Title { get; set; } = string.Empty;
    public string Objective { get; set; } = string.Empty;
    public string TaskDescription { get; set; } = string.Empty;
    public string? ReviewRubricPrivate { get; set; }
    public string? EvidenceRulesJson { get; set; }
    public LabDifficulty Difficulty { get; set; } = LabDifficulty.Beginner;
    public int Points { get; set; } = 100;
    public int MaxAttempts { get; set; } = 5;
    public DateTimeOffset? PublishedUtc { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public ICollection<LabHint> Hints { get; set; } = new List<LabHint>();
    public ICollection<LabResource> Resources { get; set; } = new List<LabResource>();
}

public sealed class LabHint
{
    public int Id { get; set; }
    public int LabVersionId { get; set; }
    public LabVersion LabVersion { get; set; } = null!;
    public int Sequence { get; set; }
    public string HintText { get; set; } = string.Empty;
    public string UnlockRule { get; set; } = "Always";
    public int OptionalCost { get; set; }
}

public sealed class LabResource
{
    public int Id { get; set; }
    public int LabVersionId { get; set; }
    public LabVersion LabVersion { get; set; } = null!;
    public string FileObjectKey { get; set; } = string.Empty;
    public string FriendlyName { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string SHA256 { get; set; } = string.Empty;
    public string Visibility { get; set; } = "AssignedStudents";
}

public sealed class StudentLabAssignment
{
    public int Id { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public int LabId { get; set; }
    public Lab Lab { get; set; } = null!;
    public string AssignedById { get; set; } = string.Empty;
    public DateTimeOffset AssignedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DueUtc { get; set; }
    public AssignmentStatus AssignmentStatus { get; set; } = AssignmentStatus.Assigned;
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

public sealed class LabSubmission
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public int AssignmentId { get; set; }
    public StudentLabAssignment Assignment { get; set; } = null!;
    public string StudentId { get; set; } = string.Empty;
    public int LabVersionId { get; set; }
    public LabVersion LabVersion { get; set; } = null!;
    public int AttemptNumber { get; set; } = 1;
    public string? AnswerRedacted { get; set; }
    public SubmissionStatus Status { get; set; } = SubmissionStatus.PendingReview;
    public DateTimeOffset SubmittedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReviewedUtc { get; set; }
    public string? ReviewerId { get; set; }
    public string? ReviewerFeedback { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();

    public ICollection<SubmissionEvidence> Evidence { get; set; } = new List<SubmissionEvidence>();
}

public sealed class SubmissionEvidence
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SubmissionId { get; set; }
    public LabSubmission Submission { get; set; } = null!;
    public EvidenceKind Kind { get; set; }
    public string? FileObjectKey { get; set; }
    public string? TextValueEncrypted { get; set; }
    public string? SHA256 { get; set; }
    public DateTimeOffset UploadedUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class LabReview
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SubmissionId { get; set; }
    public LabSubmission Submission { get; set; } = null!;
    public Guid ReviewCommandId { get; set; }
    public string ReviewerId { get; set; } = string.Empty;
    public ReviewDecision Decision { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class StudentLabProgress
{
    public int Id { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public int LabId { get; set; }
    public Lab Lab { get; set; } = null!;
    public DateTimeOffset CompletedUtc { get; set; } = DateTimeOffset.UtcNow;
    public int AwardedPoints { get; set; }
    public Guid ApprovedSubmissionId { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

public sealed class AuditEvent
{
    public long Id { get; set; }
    public string? ActorId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string Outcome { get; set; } = "Success";
    public string? CorrelationId { get; set; }
    public string? MetadataJson { get; set; }
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PlatformSetting
{
    public int Id { get; set; }
    public bool SequentialUnlock { get; set; } = true;
    public int MaxAttempts { get; set; } = 5;
    public string DefaultLanguage { get; set; } = "en";
    public int SessionTimeoutMinutes { get; set; } = 60;
    public string ReviewMode { get; set; } = "ManualAdmin";
    public DateTimeOffset UpdatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
public sealed class PointsLedgerEntry
{
    public long Id { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public int LabId { get; set; }
    public Guid? SubmissionId { get; set; }
    public Guid? LabReviewId { get; set; }
    public int PointsDelta { get; set; }
    public string EntryReason { get; set; } = "Award"; // Award, Revocation, Adjustment
    public string? Explanation { get; set; }
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Notification
{
    public long Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string NotificationType { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? TargetPath { get; set; }
    public bool IsRead { get; set; }
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReadUtc { get; set; }
}

public sealed class Campaign
{
    public int Id { get; set; }
    public string CampaignCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string CampaignTrack { get; set; } = "RedTeam"; // RedTeam, BlueTeam, Capstone
    public PublicationStatus CampaignStatus { get; set; } = PublicationStatus.Draft;
    public string CreatedById { get; set; } = string.Empty;
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<CampaignTask> Tasks { get; set; } = new List<CampaignTask>();
}

public sealed class CampaignTask
{
    public int Id { get; set; }
    public int CampaignId { get; set; }
    public Campaign Campaign { get; set; } = null!;
    public string TaskCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Brief { get; set; } = string.Empty;
    public int StepOrder { get; set; }
    public int Points { get; set; }
    public bool IsRequired { get; set; } = true;
}

public sealed class StudentCampaignAssignment
{
    public int Id { get; set; }
    public string StudentId { get; set; } = string.Empty;
    public int CampaignId { get; set; }
    public Campaign Campaign { get; set; } = null!;
    public string AssignedById { get; set; } = string.Empty;
    public DateTimeOffset AssignedUtc { get; set; } = DateTimeOffset.UtcNow;
    public string Status { get; set; } = "Assigned";
}