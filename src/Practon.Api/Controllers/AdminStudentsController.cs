using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Practon.Domain.Entities;
using Practon.Infrastructure.Data;
using Practon.Infrastructure.Identity;

namespace Practon.Api.Controllers;

[ApiController]
[Route("api/admin/students")]
[Authorize(Policy = "AdminOnly")]
public sealed class AdminStudentsController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly PractonDbContext _db;

    public AdminStudentsController(UserManager<ApplicationUser> userManager, PractonDbContext db)
    {
        _userManager = userManager;
        _db = db;
    }

    public sealed record CreateStudentRequest(string FullName, string Email, int? StudentGroupId);

    [HttpGet]
    public async Task<IActionResult> ListStudents()
    {
        var students = await _userManager.GetUsersInRoleAsync("Student");
        var result = students.Select(s => new
        {
            id = s.Id,
            fullName = s.FullName,
            email = s.Email,
            isActive = s.IsActive,
            mustChangePassword = s.MustChangePassword,
            studentGroupId = s.StudentGroupId,
            createdUtc = s.CreatedUtc,
            lastLoginUtc = s.LastLoginUtc
        });

        return Ok(result);
    }

    [HttpPost]
    public async Task<IActionResult> CreateStudent([FromBody] CreateStudentRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            return BadRequest(new { message = "A user with this email already exists." });
        }

        // Generate a cryptographically random one-time 14-character password
        var oneTimeSecret = $"Pr@{Convert.ToHexString(RandomNumberGenerator.GetBytes(5))}!9";

        var student = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FullName = request.FullName.Trim(),
            StudentGroupId = request.StudentGroupId,
            IsActive = true,
            MustChangePassword = true,
            InitialPasswordExpiresUtc = DateTimeOffset.UtcNow.AddHours(48)
        };

        var createResult = await _userManager.CreateAsync(student, oneTimeSecret);
        if (!createResult.Succeeded)
        {
            return BadRequest(new { errors = createResult.Errors.Select(e => e.Description) });
        }

        await _userManager.AddToRoleAsync(student, "Student");

        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = _userManager.GetUserId(User),
            Action = "CreateStudent",
            EntityType = "ApplicationUser",
            EntityId = student.Id,
            MetadataJson = $"{{\"email\":\"{email}\"}}"
        });
        await _db.SaveChangesAsync();

        return Ok(new
        {
            id = student.Id,
            fullName = student.FullName,
            email = student.Email,
            oneTimePassword = oneTimeSecret,
            expiresUtc = student.InitialPasswordExpiresUtc,
            note = "Deliver this one-time password securely. It will not be shown again."
        });
    }

    [HttpPost("{id}/suspend")]
    public async Task<IActionResult> SuspendStudent(string id)
    {
        var student = await _userManager.FindByIdAsync(id);
        if (student is null) return NotFound();

        student.IsActive = false;
        await _userManager.UpdateSecurityStampAsync(student);
        await _userManager.UpdateAsync(student);

        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = _userManager.GetUserId(User),
            Action = "SuspendStudent",
            EntityType = "ApplicationUser",
            EntityId = student.Id
        });
        await _db.SaveChangesAsync();

        return Ok(new { message = "Student suspended and active sessions invalidated." });
    }

    [HttpPost("{id}/reactivate")]
    public async Task<IActionResult> ReactivateStudent(string id)
    {
        var student = await _userManager.FindByIdAsync(id);
        if (student is null) return NotFound();

        student.IsActive = true;
        await _userManager.UpdateAsync(student);

        _db.AuditEvents.Add(new AuditEvent
        {
            ActorId = _userManager.GetUserId(User),
            Action = "ReactivateStudent",
            EntityType = "ApplicationUser",
            EntityId = student.Id
        });
        await _db.SaveChangesAsync();

        return Ok(new { message = "Student reactivated." });
    }
}