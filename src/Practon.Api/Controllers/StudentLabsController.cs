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
[Route("api/student")]
[Authorize(Policy = "StudentOnly")]
public sealed class StudentLabsController : ControllerBase
{
    private readonly PractonDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public StudentLabsController(PractonDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public sealed record SubmitLabRequest(string Answer, string? EvidenceText);

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard()
    {
        var studentId = _userManager.GetUserId(User)!;

        var assignedCount = await _db.Assignments.CountAsync(a => a.StudentId == studentId);
        var completedCount = await _db.Progress.CountAsync(p => p.StudentId == studentId);
        var totalPoints = await _db.Progress
            .Where(p => p.StudentId == studentId)
            .SumAsync(p => (int?)p.AwardedPoints) ?? 0;

        var pendingCount = await _db.Submissions
            .CountAsync(s => s.StudentId == studentId && s.Status == SubmissionStatus.PendingReview);

        return Ok(new
        {
            assignedLabs = assignedCount,
            completedLabs = completedCount,
            pendingReviews = pendingCount,
            totalPoints
        });
    }

    [HttpGet("systems")]
    public async Task<IActionResult> GetSystems()
    {
        var studentId = _userManager.GetUserId(User)!;

        var systems = await _db.TrainingSystems
            .Where(s => s.PublicationStatus == PublicationStatus.Published)
            .OrderBy(s => s.DisplayOrder)
            .Select(s => new
            {
                s.Id,
                s.Code,
                s.Name,
                s.Description,
                assignedLabsCount = _db.Assignments.Count(a => a.StudentId == studentId && a.Lab.PrimarySystemId == s.Id),
                completedLabsCount = _db.Progress.Count(p => p.StudentId == studentId && p.Lab.PrimarySystemId == s.Id)
            })
            .ToListAsync();

        return Ok(systems);
    }

    [HttpGet("systems/{systemId:int}/labs")]
    public async Task<IActionResult> GetSystemLabs(int systemId)
    {
        var studentId = _userManager.GetUserId(User)!;

        var labs = await _db.Assignments
            .Where(a => a.StudentId == studentId && a.Lab.PrimarySystemId == systemId)
            .Include(a => a.Lab)
            .ThenInclude(l => l.Versions)
            .OrderBy(a => a.Lab.DisplayOrder)
            .Select(a => new
            {
                labId = a.LabId,
                labCode = a.Lab.LabCode,
                assignmentStatus = a.AssignmentStatus.ToString(),
                version = a.Lab.Versions
                    .Where(v => v.Id == a.Lab.CurrentVersionId)
                    .Select(v => new { v.Title, difficulty = v.Difficulty.ToString(), v.Points })
                    .FirstOrDefault()
            })
            .ToListAsync();

        return Ok(labs);
    }

    [HttpGet("labs/{labId:int}")]
    public async Task<IActionResult> GetLabDetail(int labId)
    {
        var studentId = _userManager.GetUserId(User)!;

        var assignment = await _db.Assignments
            .Include(a => a.Lab)
            .ThenInclude(l => l.Versions)
            .ThenInclude(v => v.Hints)
            .FirstOrDefaultAsync(a => a.StudentId == studentId && a.LabId == labId);

        if (assignment is null)
        {
            return NotFound(new { message = "Lab is not assigned to your account." });
        }

        var version = assignment.Lab.Versions.FirstOrDefault(v => v.Id == assignment.Lab.CurrentVersionId);
        if (version is null) return NotFound();

        var submissions = await _db.Submissions
            .Where(s => s.StudentId == studentId && s.AssignmentId == assignment.Id)
            .OrderByDescending(s => s.AttemptNumber)
            .Select(s => new
            {
                s.Id,
                s.AttemptNumber,
                status = s.Status.ToString(),
                s.SubmittedUtc,
                s.ReviewedUtc,
                s.ReviewerFeedback
            })
            .ToListAsync();

        return Ok(new
        {
            labId = assignment.LabId,
            labCode = assignment.Lab.LabCode,
            assignmentStatus = assignment.AssignmentStatus.ToString(),
            title = version.Title,
            objective = version.Objective,
            taskDescription = version.TaskDescription,
            difficulty = version.Difficulty.ToString(),
            points = version.Points,
            maxAttempts = version.MaxAttempts,
            hints = version.Hints.OrderBy(h => h.Sequence).Select(h => new { h.Id, h.Sequence, h.HintText }),
            submissions
        });
    }

    [HttpPost("labs/{labId:int}/submissions")]
    public async Task<IActionResult> SubmitSolution(int labId, [FromBody] SubmitLabRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Answer))
        {
            return BadRequest(new { message = "Answer is required." });
        }

        var studentId = _userManager.GetUserId(User)!;
        var assignment = await _db.Assignments
            .Include(a => a.Lab)
            .ThenInclude(l => l.Versions)
            .FirstOrDefaultAsync(a => a.StudentId == studentId && a.LabId == labId);

        if (assignment is null) return NotFound(new { message = "Lab not assigned." });
        if (assignment.AssignmentStatus == AssignmentStatus.Completed)
        {
            return BadRequest(new { message = "Lab is already completed." });
        }

        var hasPending = await _db.Submissions
            .AnyAsync(s => s.AssignmentId == assignment.Id && s.Status == SubmissionStatus.PendingReview);
        if (hasPending)
        {
            return BadRequest(new { message = "You already have a submission pending administrator review." });
        }

        var version = assignment.Lab.Versions.First(v => v.Id == assignment.Lab.CurrentVersionId);
        var previousAttempts = await _db.Submissions.CountAsync(s => s.AssignmentId == assignment.Id);

        if (previousAttempts >= version.MaxAttempts)
        {
            return BadRequest(new { message = "Maximum attempts reached for this lab." });
        }

        var submission = new LabSubmission
        {
            AssignmentId = assignment.Id,
            StudentId = studentId,
            LabVersionId = version.Id,
            AttemptNumber = previousAttempts + 1,
            AnswerRedacted = request.Answer.Trim(),
            Status = SubmissionStatus.PendingReview
        };

        if (!string.IsNullOrWhiteSpace(request.EvidenceText))
        {
            submission.Evidence.Add(new SubmissionEvidence
            {
                Kind = EvidenceKind.Text,
                TextValueEncrypted = request.EvidenceText.Trim()
            });
        }

        assignment.AssignmentStatus = AssignmentStatus.InProgress;
        _db.Submissions.Add(submission);
        await _db.SaveChangesAsync();

        return Accepted(new
        {
            submissionId = submission.Id,
            attemptNumber = submission.AttemptNumber,
            status = "PendingReview",
            message = "Submitted for administrator review."
        });
    }
}