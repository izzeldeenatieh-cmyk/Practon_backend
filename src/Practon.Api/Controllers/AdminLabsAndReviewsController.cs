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
                s.Code,
                s.Name,
                s.Description,
                s.DisplayOrder,
                status = s.PublicationStatus.ToString(),
                labsCount = s.Labs.Count
            })
            .ToListAsync();

        return Ok(systems);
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
                systemCode = l.PrimarySystem.Code,
                systemName = l.PrimarySystem.Name,
                track = l.Track.ToString(),
                status = l.PublicationStatus.ToString(),
                currentVersion = l.Versions
                    .Where(v => v.Id == l.CurrentVersionId)
                    .Select(v => new { v.Id, v.VersionNumber, v.Title, difficulty = v.Difficulty.ToString(), v.Points })
                    .FirstOrDefault()
            })
            .ToListAsync();

        return Ok(labs);
    }

    [HttpPost("labs/{labId:int}/assignments")]
    public async Task<IActionResult> AssignLab(int labId, [FromBody] AssignLabRequest request)
    {
        var lab = await _db.Labs.FindAsync(labId);
        if (lab is null) return NotFound(new { message = "Lab not found." });
        if (lab.PublicationStatus != PublicationStatus.Published)
        {
            return BadRequest(new { message = "Only published labs can be assigned to students." });
        }

        var adminId = _userManager.GetUserId(User)!;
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
                createdCount++;
            }
        }

        await _db.SaveChangesAsync();
        return Ok(new { message = $"Assigned lab {lab.LabCode} to {createdCount} student(s)." });
    }

    [HttpGet("submissions")]
    public async Task<IActionResult> GetSubmissions([FromQuery] string? status = "PendingReview")
    {
        var query = _db.Submissions
            .Include(s => s.LabVersion)
            .ThenInclude(v => v.Lab)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<SubmissionStatus>(status, true, out var parsedStatus))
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

        _db.Reviews.Add(new LabReview
        {
            SubmissionId = submission.Id,
            ReviewCommandId = request.ReviewCommandId,
            ReviewerId = reviewerId,
            Decision = ReviewDecision.Approved,
            Reason = request.Feedback
        });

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
        }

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
}