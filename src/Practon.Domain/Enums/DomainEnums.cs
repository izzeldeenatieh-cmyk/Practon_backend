namespace Practon.Domain.Enums;

public enum PublicationStatus
{
    Draft = 0,
    InReview = 1,
    Published = 2,
    Archived = 3
}

public enum LabTrack
{
    Application = 0,
    Api = 1,
    Infrastructure = 2,
    Privilege = 3,
    Database = 4,
    Firewall = 5,
    Soc = 6
}

public enum LabDifficulty
{
    Beginner = 0,
    Intermediate = 1,
    Advanced = 2
}

public enum AssignmentStatus
{
    Assigned = 0,
    InProgress = 1,
    Completed = 2,
    Closed = 3
}

public enum SubmissionStatus
{
    PendingReview = 0,
    Approved = 1,
    NeedsRevision = 2,
    RejectedFinal = 3,
    Revoked = 4
}

public enum ReviewDecision
{
    Approved = 0,
    NeedsRevision = 1,
    RejectedFinal = 2,
    Revoked = 3
}

public enum EvidenceKind
{
    Flag = 0,
    Text = 1,
    Screenshot = 2,
    LogSnippet = 3,
    File = 4
}