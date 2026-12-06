using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Practon.Domain.Entities;
using Practon.Domain.Enums;
using Practon.Infrastructure.Data;
using Practon.Infrastructure.Identity;

namespace Practon.Api.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Policy = "AdminOnly")]
public sealed class AdminLabsAndReviewsController : ControllerBase
{
    private readonly PractonDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public AdminLabsAndReviewsController(PractonDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public sealed record CreateSystemRequest(string SystemCode, string Name, string? Description, int DisplayOrder);
    public sealed record CreateLabRequest(
        string LabCode,
        int? PrimarySystemId,
        string Track,
        int DisplayOrder,
        string Title,
        string Objective,
        string TaskDescription,
        string Difficulty,
        int Points,
        int MaxAttempts);
    public sealed record AssignLabRequest(List<string> StudentIds, DateTimeOffset? DueUtc);
    public sealed record ReviewDecisionRequest(string? Feedback, string ExpectedRowVersion, Guid ReviewCommandId);

    [HttpGet("systems")]
    public async Task<IActionResult> GetSystems()
    {
        var systems = await _db.TrainingSystems
            .OrderBy(s => s.DisplayOrder)
            .Select(s => new
            {
                s.Id,
                systemCode = s.Code,
                s.Name,
                s.Description,
                s.DisplayOrder,
                publicationStatus = s.PublicationStatus.ToString(),
                labsCount = s.Labs.Count
            })
            .ToListAsync();

        return Ok(systems);
    }

    [HttpPost("systems")]
    public async Task<IActionResult> CreateSystem([FromBody] CreateSystemRequest request)
    {
        if (await _db.TrainingSystems.AnyAsync(s => s.Code == request.SystemCode))
            return Conflict(new { message = "System code already exists." });

        var sys = new TrainingSystem
        {
            Code = request.SystemCode.Trim(),
            Name = request.Name.Trim(),
            Description = request.Description?.Trim() ?? string.Empty,
            DisplayOrder = request.DisplayOrder,
            PublicationStatus = PublicationStatus.Draft
        };

        _db.TrainingSystems.Add(sys);
        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = _userManager.GetUserId(User),
            Action = "CreateSystem",
            EntityType = "TrainingSystem",
            EntityId = sys.Code
        });

        await _db.SaveChangesAsync();
        return Ok(new { id = sys.Id, systemCode = sys.Code, sys.Name });
    }

    [HttpPost("systems/{id:int}/publish")]
    public async Task<IActionResult> PublishSystem(int id)
    {
        var sys = await _db.TrainingSystems.FindAsync(id);
        if (sys is null) return NotFound();

        sys.PublicationStatus = PublicationStatus.Published;
        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = _userManager.GetUserId(User),
            Action = "PublishSystem",
            EntityType = "TrainingSystem",
            EntityId = sys.Id.ToString()
        });

        await _db.SaveChangesAsync();
        return Ok(new { message = "System published." });
    }

    [HttpGet("labs")]
    public async Task<IActionResult> GetLabs()
    {
        var labs = await _db.Labs
            .Include(l => l.PrimarySystem)
            .Include(l => l.Versions)
            .OrderBy(l => l.DisplayOrder)
            .Select(l => new
            {
                l.Id,
                l.LabCode,
                l.PrimarySystemId,
                systemCode = l.PrimarySystem != null ? l.PrimarySystem.Code : null,
                systemName = l.PrimarySystem != null ? l.PrimarySystem.Name : null,
                track = l.Track.ToString(),
                publicationStatus = l.PublicationStatus.ToString(),
                currentVersion = l.Versions
                    .OrderByDescending(v => v.VersionNumber)
                    .Select(v => new { v.Id, v.VersionNumber, v.Title, difficulty = v.Difficulty.ToString(), v.Points })
                    .FirstOrDefault()
            })
            .ToListAsync();

        return Ok(labs);
    }

    [HttpPost("labs")]
    public async Task<IActionResult> CreateLab([FromBody] CreateLabRequest request)
    {
        if (await _db.Labs.AnyAsync(l => l.LabCode == request.LabCode))
            return Conflict(new { message = "Lab code already exists." });

        var adminId = _userManager.GetUserId(User)!;
        var track = Enum.TryParse<LabTrack>(request.Track, true, out var parsedTrack) ? parsedTrack : LabTrack.Application;
        var diff = Enum.TryParse<LabDifficulty>(request.Difficulty, true, out var parsedDiff) ? parsedDiff : LabDifficulty.Beginner;

        await using var tx = await _db.Database.BeginTransactionAsync();

        var lab = new Lab
        {
            LabCode = request.LabCode.Trim(),
            PrimarySystemId = request.PrimarySystemId ?? 1,
            Track = track,
            DisplayOrder = request.DisplayOrder,
            PublicationStatus = PublicationStatus.Draft,
            CreatedById = adminId
        };
        _db.Labs.Add(lab);
        await _db.SaveChangesAsync();

        var version = new LabVersion
        {
            LabId = lab.Id,
            VersionNumber = 1,
            Title = request.Title.Trim(),
            Objective = request.Objective.Trim(),
            TaskDescription = request.TaskDescription.Trim(),
            Difficulty = diff,
            Points = request.Points,
            MaxAttempts = request.MaxAttempts
        };
        _db.LabVersions.Add(version);
        await _db.SaveChangesAsync();

        lab.CurrentVersionId = version.Id;
        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = adminId,
            Action = "CreateLab",
            EntityType = "Lab",
            EntityId = lab.Id.ToString(),
            MetadataJson = $"{{\"labCode\":\"{lab.LabCode}\"}}"
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return Ok(new { id = lab.Id, lab.LabCode, versionId = version.Id });
    }

    [HttpPost("labs/{id:int}/publish")]
    public async Task<IActionResult> PublishLab(int id)
    {
        var lab = await _db.Labs.Include(l => l.Versions).FirstOrDefaultAsync(l => l.Id == id);
        if (lab is null) return NotFound();

        lab.PublicationStatus = PublicationStatus.Published;
        var latestVersion = lab.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
        if (latestVersion is not null)
        {
            latestVersion.PublishedUtc = DateTimeOffset.UtcNow;
            lab.CurrentVersionId = latestVersion.Id;
        }

        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = _userManager.GetUserId(User),
            Action = "PublishLab",
            EntityType = "Lab",
            EntityId = lab.Id.ToString()
        });

        await _db.SaveChangesAsync();
        return Ok(new { message = "Lab published." });
    }

    [HttpPost("labs/{labId:int}/assign")]
    [HttpPost("labs/{labId:int}/assignments")]
    public async Task<IActionResult> AssignLab(int labId, [FromBody] AssignLabRequest request)
    {
        var lab = await _db.Labs.Include(l => l.Versions).FirstOrDefaultAsync(l => l.Id == labId);
        if (lab is null) return NotFound(new { message = "Lab not found." });
        if (lab.PublicationStatus != PublicationStatus.Published)
        {
            return BadRequest(new { message = "Only published labs can be assigned to students." });
        }

        var adminId = _userManager.GetUserId(User)!;
        var labTitle = lab.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault()?.Title ?? lab.LabCode;
        var createdCount = 0;

        foreach (var studentId in request.StudentIds.Distinct())
        {
            var exists = await _db.Assignments.AnyAsync(a => a.StudentId == studentId && a.LabId == labId);
            if (!exists)
            {
                _db.Assignments.Add(new StudentLabAssignment
                {
                    StudentId = studentId,
                    LabId = labId,
                    AssignedById = adminId,
                    DueUtc = request.DueUtc,
                    AssignmentStatus = AssignmentStatus.Assigned
                });

                _db.Notifications.Add(new Notification
                {
                    UserId = studentId,
                    NotificationType = "LabAssigned",
                    Title = $"New Lab Assigned: {lab.LabCode}",
                    Message = $"You have been assigned '{labTitle}'.",
                    TargetPath = $"/student/labs/{lab.Id}"
                });

                createdCount++;
            }
        }

        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = adminId,
            Action = "AssignLab",
            EntityType = "Lab",
            EntityId = lab.Id.ToString(),
            MetadataJson = $"{{\"assignedCount\":{createdCount}}}"
        });

        await _db.SaveChangesAsync();
        return Ok(new { assigned = createdCount, message = $"Assigned lab {lab.LabCode} to {createdCount} student(s)." });
    }

    [HttpGet("submissions")]
    public async Task<IActionResult> GetSubmissions([FromQuery] string? status = null)
    {
        var query = _db.Submissions
            .Include(s => s.LabVersion)
            .ThenInclude(v => v.Lab)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status) &&
            !status.Equals("all", StringComparison.OrdinalIgnoreCase) &&
            Enum.TryParse<SubmissionStatus>(status, true, out var parsedStatus))
        {
            query = query.Where(s => s.Status == parsedStatus);
        }

        var list = await query
            .OrderByDescending(s => s.SubmittedUtc)
            .Select(s => new
            {
                s.Id,
                s.StudentId,
                labCode = s.LabVersion.Lab.LabCode,
                labTitle = s.LabVersion.Title,
                s.AttemptNumber,
                s.AnswerRedacted,
                status = s.Status.ToString(),
                s.SubmittedUtc,
                s.ReviewedUtc,
                s.ReviewerFeedback,
                rowVersion = Convert.ToBase64String(s.RowVersion)
            })
            .ToListAsync();

        return Ok(list);
    }

    [HttpPost("submissions/{id:guid}/approve")]
    public async Task<IActionResult> ApproveSubmission(Guid id, [FromBody] ReviewDecisionRequest request)
    {
        if (await _db.Reviews.AnyAsync(r => r.ReviewCommandId == request.ReviewCommandId))
        {
            return Ok(new { message = "Review command already processed (idempotent)." });
        }

        var submission = await _db.Submissions
            .Include(s => s.LabVersion)
            .ThenInclude(v => v.Lab)
            .Include(s => s.Assignment)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (submission is null) return NotFound();
        if (submission.Status != SubmissionStatus.PendingReview)
        {
            return BadRequest(new { message = "Only PendingReview submissions can be approved." });
        }

        var currentRowVersion = Convert.ToBase64String(submission.RowVersion);
        if (currentRowVersion != request.ExpectedRowVersion)
        {
            return Conflict(new { message = "Submission state changed by another reviewer." });
        }

        var reviewerId = _userManager.GetUserId(User)!;
        await using var tx = await _db.Database.BeginTransactionAsync();

        submission.Status = SubmissionStatus.Approved;
        submission.ReviewedUtc = DateTimeOffset.UtcNow;
        submission.ReviewerId = reviewerId;
        submission.ReviewerFeedback = request.Feedback;
        submission.Assignment.AssignmentStatus = AssignmentStatus.Completed;

        var review = new LabReview
        {
            SubmissionId = submission.Id,
            ReviewCommandId = request.ReviewCommandId,
            ReviewerId = reviewerId,
            Decision = ReviewDecision.Approved,
            Reason = request.Feedback
        };
        _db.Reviews.Add(review);

        var alreadyCompleted = await _db.Progress
            .AnyAsync(p => p.StudentId == submission.StudentId && p.LabId == submission.LabVersion.LabId);

        var awardedPoints = 0;
        if (!alreadyCompleted)
        {
            awardedPoints = submission.LabVersion.Points;
            _db.Progress.Add(new StudentLabProgress
            {
                StudentId = submission.StudentId,
                LabId = submission.LabVersion.LabId,
                AwardedPoints = awardedPoints,
                ApprovedSubmissionId = submission.Id
            });

            _db.PointsLedger.Add(new PointsLedgerEntry
            {
                StudentId = submission.StudentId,
                LabId = submission.LabVersion.LabId,
                SubmissionId = submission.Id,
                LabReviewId = review.Id,
                PointsDelta = awardedPoints,
                EntryReason = "Award",
                Explanation = $"Approved solution for {submission.LabVersion.Lab.LabCode}"
            });
        }

        _db.Notifications.Add(new Notification
        {
            UserId = submission.StudentId,
            NotificationType = "SubmissionApproved",
            Title = $"Solution Approved: {submission.LabVersion.Lab.LabCode}",
            Message = $"Your submission was approved (+{awardedPoints} pts).",
            TargetPath = $"/student/labs/{submission.LabVersion.LabId}"
        });

        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = reviewerId,
            Action = "ApproveSubmission",
            EntityType = "LabSubmission",
            EntityId = submission.Id.ToString(),
            MetadataJson = $"{{\"awardedPoints\":{awardedPoints}}}"
        });

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        return Ok(new
        {
            submissionId = submission.Id,
            status = "Approved",
            completed = true,
            pointsAwarded = awardedPoints
        });
    }

    [HttpPost("submissions/{id:guid}/request-revision")]
    public async Task<IActionResult> RequestRevision(Guid id, [FromBody] ReviewDecisionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Feedback))
        {
            return BadRequest(new { message = "Actionable feedback is required when requesting revision." });
        }

        var submission = await _db.Submissions
            .Include(s => s.LabVersion)
            .ThenInclude(v => v.Lab)
            .Include(s => s.Assignment)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (submission is null) return NotFound();
        if (submission.Status != SubmissionStatus.PendingReview)
        {
            return BadRequest(new { message = "Only PendingReview submissions can be returned for revision." });
        }

        var currentRowVersion = Convert.ToBase64String(submission.RowVersion);
        if (currentRowVersion != request.ExpectedRowVersion)
        {
            return Conflict(new { message = "Submission state changed by another reviewer." });
        }

        var reviewerId = _userManager.GetUserId(User)!;

        submission.Status = SubmissionStatus.NeedsRevision;
        submission.ReviewedUtc = DateTimeOffset.UtcNow;
        submission.ReviewerId = reviewerId;
        submission.ReviewerFeedback = request.Feedback.Trim();
        submission.Assignment.AssignmentStatus = AssignmentStatus.InProgress;

        _db.Reviews.Add(new LabReview
        {
            SubmissionId = submission.Id,
            ReviewCommandId = request.ReviewCommandId,
            ReviewerId = reviewerId,
            Decision = ReviewDecision.NeedsRevision,
            Reason = request.Feedback.Trim()
        });

        _db.Notifications.Add(new Notification
        {
            UserId = submission.StudentId,
            NotificationType = "SubmissionNeedsRevision",
            Title = $"Revision Requested: {submission.LabVersion.Lab.LabCode}",
            Message = request.Feedback.Trim(),
            TargetPath = $"/student/labs/{submission.LabVersion.LabId}"
        });

        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = reviewerId,
            Action = "RequestRevision",
            EntityType = "LabSubmission",
            EntityId = submission.Id.ToString()
        });

        await _db.SaveChangesAsync();

        return Ok(new
        {
            submissionId = submission.Id,
            status = "NeedsRevision",
            completed = false,
            pointsAwarded = 0
        });
    }

    [HttpGet("audit-events")]
    public async Task<IActionResult> GetAuditEvents([FromQuery] int take = 100)
    {
        var events = await _db.AuditEvents
            .OrderByDescending(e => e.CreatedUtc)
            .Take(Math.Clamp(take, 1, 500))
            .Select(e => new
            {
                e.Id,
                e.ActorId,
                e.Action,
                e.EntityType,
                e.EntityId,
                e.Outcome,
                e.MetadataJson,
                e.CreatedUtc
            })
            .ToListAsync();

        return Ok(events);
    }

    [HttpGet("points-ledger")]
    public async Task<IActionResult> GetPointsLedger()
    {
        var entries = await _db.PointsLedger
            .OrderByDescending(p => p.CreatedUtc)
            .Take(200)
            .ToListAsync();

        return Ok(entries);
    }
}