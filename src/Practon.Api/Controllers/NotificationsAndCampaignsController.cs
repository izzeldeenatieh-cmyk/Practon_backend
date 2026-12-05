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
[Route("api")]
[Authorize]
public sealed class NotificationsAndCampaignsController : ControllerBase
{
    private readonly PractonDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationsAndCampaignsController(PractonDbContext db, UserManager<ApplicationUser> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    public sealed record CreateCampaignRequest(
        string CampaignCode,
        string Title,
        string? Description,
        string CampaignTrack,
        List<CreateCampaignTaskItem>? Tasks);

    public sealed record CreateCampaignTaskItem(
        string TaskCode,
        string Title,
        string Brief,
        int StepOrder,
        int Points,
        bool IsRequired);

    public sealed record AssignCampaignRequest(List<string> StudentIds);

    public sealed record UpdateSettingsRequest(
        bool SequentialUnlock,
        int MaxAttempts,
        string DefaultLanguage,
        int SessionTimeoutMinutes,
        string ReviewMode);

    // ==================== NOTIFICATIONS ====================

    [HttpGet("notifications")]
    public async Task<IActionResult> GetMyNotifications([FromQuery] bool unreadOnly = false)
    {
        var userId = _userManager.GetUserId(User)!;
        var query = _db.Notifications.Where(n => n.UserId == userId);

        if (unreadOnly)
            query = query.Where(n => !n.IsRead);

        var items = await query
            .OrderByDescending(n => n.CreatedUtc)
            .Take(50)
            .Select(n => new
            {
                n.Id,
                n.NotificationType,
                n.Title,
                n.Message,
                n.TargetPath,
                n.IsRead,
                n.CreatedUtc
            })
            .ToListAsync();

        var unreadCount = await _db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead);
        return Ok(new { unreadCount, items });
    }

    [HttpPost("notifications/{id:long}/read")]
    public async Task<IActionResult> MarkNotificationRead(long id)
    {
        var userId = _userManager.GetUserId(User)!;
        var notification = await _db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.UserId == userId);
        if (notification is null) return NotFound();

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadUtc = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync();
        }

        return Ok(new { message = "Marked as read." });
    }

    [HttpPost("notifications/read-all")]
    public async Task<IActionResult> MarkAllNotificationsRead()
    {
        var userId = _userManager.GetUserId(User)!;
        var unread = await _db.Notifications.Where(n => n.UserId == userId && !n.IsRead).ToListAsync();
        var now = DateTimeOffset.UtcNow;

        foreach (var n in unread)
        {
            n.IsRead = true;
            n.ReadUtc = now;
        }

        await _db.SaveChangesAsync();
        return Ok(new { updated = unread.Count });
    }

    // ==================== CAMPAIGNS (ADMIN) ====================

    [HttpGet("admin/campaigns")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> GetAdminCampaigns()
    {
        var list = await _db.Campaigns
            .Include(c => c.Tasks)
            .OrderByDescending(c => c.CreatedUtc)
            .Select(c => new
            {
                c.Id,
                c.CampaignCode,
                c.Title,
                c.Description,
                c.CampaignTrack,
                status = c.CampaignStatus.ToString(),
                tasksCount = c.Tasks.Count,
                totalPoints = c.Tasks.Sum(t => t.Points),
                c.CreatedUtc
            })
            .ToListAsync();

        return Ok(list);
    }

    [HttpPost("admin/campaigns")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> CreateCampaign([FromBody] CreateCampaignRequest request)
    {
        if (await _db.Campaigns.AnyAsync(c => c.CampaignCode == request.CampaignCode))
            return Conflict(new { message = "Campaign code already exists." });

        var adminId = _userManager.GetUserId(User)!;
        var campaign = new Campaign
        {
            CampaignCode = request.CampaignCode.Trim(),
            Title = request.Title.Trim(),
            Description = request.Description?.Trim(),
            CampaignTrack = string.IsNullOrWhiteSpace(request.CampaignTrack) ? "RedTeam" : request.CampaignTrack.Trim(),
            CampaignStatus = PublicationStatus.Draft,
            CreatedById = adminId
        };

        if (request.Tasks is not null)
        {
            foreach (var t in request.Tasks.OrderBy(x => x.StepOrder))
            {
                campaign.Tasks.Add(new CampaignTask
                {
                    TaskCode = t.TaskCode.Trim(),
                    Title = t.Title.Trim(),
                    Brief = t.Brief.Trim(),
                    StepOrder = t.StepOrder,
                    Points = t.Points,
                    IsRequired = t.IsRequired
                });
            }
        }

        _db.Campaigns.Add(campaign);
        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = adminId,
            Action = "CreateCampaign",
            EntityType = "Campaign",
            EntityId = campaign.CampaignCode
        });

        await _db.SaveChangesAsync();
        return Ok(new { id = campaign.Id, campaign.CampaignCode, campaign.Title });
    }

    [HttpPost("admin/campaigns/{id:int}/publish")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> PublishCampaign(int id)
    {
        var campaign = await _db.Campaigns.FindAsync(id);
        if (campaign is null) return NotFound();

        campaign.CampaignStatus = PublicationStatus.Published;
        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = _userManager.GetUserId(User),
            Action = "PublishCampaign",
            EntityType = "Campaign",
            EntityId = campaign.Id.ToString()
        });

        await _db.SaveChangesAsync();
        return Ok(new { message = "Campaign published." });
    }

    [HttpPost("admin/campaigns/{id:int}/assign")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> AssignCampaign(int id, [FromBody] AssignCampaignRequest request)
    {
        var campaign = await _db.Campaigns.FindAsync(id);
        if (campaign is null) return NotFound();
        if (campaign.CampaignStatus != PublicationStatus.Published)
            return BadRequest(new { message = "Only published campaigns can be assigned." });

        var adminId = _userManager.GetUserId(User)!;
        var assigned = 0;

        foreach (var studentId in request.StudentIds.Distinct())
        {
            var exists = await _db.CampaignAssignments.AnyAsync(a => a.StudentId == studentId && a.CampaignId == id);
            if (!exists)
            {
                _db.CampaignAssignments.Add(new StudentCampaignAssignment
                {
                    StudentId = studentId,
                    CampaignId = id,
                    AssignedById = adminId,
                    Status = "Assigned"
                });

                _db.Notifications.Add(new Notification
                {
                    UserId = studentId,
                    NotificationType = "CampaignAssigned",
                    Title = $"New Campaign: {campaign.Title}",
                    Message = $"You have been enrolled in the '{campaign.CampaignTrack}' campaign.",
                    TargetPath = "/student/labs-dashboard"
                });

                assigned++;
            }
        }

        await _db.SaveChangesAsync();
        return Ok(new { assigned });
    }

    // ==================== CAMPAIGNS (STUDENT) ====================

    [HttpGet("student/campaigns")]
    [Authorize(Policy = "StudentOnly")]
    public async Task<IActionResult> GetStudentCampaigns()
    {
        var studentId = _userManager.GetUserId(User)!;
        var assignments = await _db.CampaignAssignments
            .Include(a => a.Campaign)
            .ThenInclude(c => c.Tasks)
            .Where(a => a.StudentId == studentId)
            .Select(a => new
            {
                a.Id,
                a.CampaignId,
                a.Campaign.CampaignCode,
                a.Campaign.Title,
                a.Campaign.Description,
                a.Campaign.CampaignTrack,
                a.Status,
                tasks = a.Campaign.Tasks.OrderBy(t => t.StepOrder).Select(t => new
                {
                    t.Id,
                    t.TaskCode,
                    t.Title,
                    t.Brief,
                    t.StepOrder,
                    t.Points,
                    t.IsRequired
                })
            })
            .ToListAsync();

        return Ok(assignments);
    }

    // ==================== PLATFORM SETTINGS ====================

    [HttpGet("admin/settings")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> GetSettings()
    {
        var setting = await _db.PlatformSettings.FirstOrDefaultAsync();
        if (setting is null)
        {
            setting = new PlatformSetting();
            _db.PlatformSettings.Add(setting);
            await _db.SaveChangesAsync();
        }

        return Ok(new
        {
            settings = new
            {
                setting.SequentialUnlock,
                attemptLimit = setting.MaxAttempts,
                sessionTimeout = setting.SessionTimeoutMinutes,
                setting.DefaultLanguage,
                setting.ReviewMode
            }
        });
    }

    [HttpPut("admin/settings")]
    [Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> UpdateSettings([FromBody] UpdateSettingsRequest request)
    {
        var setting = await _db.PlatformSettings.FirstOrDefaultAsync();
        if (setting is null)
        {
            setting = new PlatformSetting();
            _db.PlatformSettings.Add(setting);
        }

        setting.SequentialUnlock = request.SequentialUnlock;
        setting.MaxAttempts = Math.Clamp(request.MaxAttempts, 1, 20);
        setting.SessionTimeoutMinutes = Math.Clamp(request.SessionTimeoutMinutes, 5, 240);
        setting.DefaultLanguage = request.DefaultLanguage == "ar" ? "ar" : "en";
        setting.ReviewMode = string.IsNullOrWhiteSpace(request.ReviewMode) ? "ManualAdmin" : request.ReviewMode;
        setting.UpdatedUtc = DateTimeOffset.UtcNow;

        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = _userManager.GetUserId(User),
            Action = "UpdatePlatformSettings",
            EntityType = "PlatformSetting",
            EntityId = setting.Id.ToString()
        });

        await _db.SaveChangesAsync();
        return Ok(new { message = "Settings saved." });
    }
}