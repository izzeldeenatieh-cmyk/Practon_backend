using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Practon.Infrastructure.Data;
using Practon.Infrastructure.Identity;

namespace Practon.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly PractonDbContext _db;

    public AuthController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        PractonDbContext db)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _db = db;
    }

    public sealed record LoginRequest(string Email, string Password);
    public sealed record ChangeInitialPasswordRequest(string CurrentPassword, string NewPassword);

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("AuthStrict")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var user = await _userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || !user.IsActive)
        {
            return Unauthorized(new { message = "Invalid credentials or inactive account." });
        }

        if (user.MustChangePassword && user.InitialPasswordExpiresUtc is not null &&
            user.InitialPasswordExpiresUtc < DateTimeOffset.UtcNow)
        {
            return Unauthorized(new { message = "Initial password has expired. Contact administrator." });
        }

        var result = await _signInManager.PasswordSignInAsync(
            user, request.Password, isPersistent: false, lockoutOnFailure: true);

        if (!result.Succeeded)
        {
            return Unauthorized(new { message = "Invalid credentials or account locked." });
        }

        user.LastLoginUtc = DateTimeOffset.UtcNow;
        await _userManager.UpdateAsync(user);

        var roles = await _userManager.GetRolesAsync(user);
        var role = roles.Contains("Administrator") ? "admin" : "student";
        var nextRoute = user.MustChangePassword
            ? "/change-password"
            : (role == "admin" ? "/admin/panel" : "/student/labs-dashboard");

        return Ok(new
        {
            user = new
            {
                id = user.Id,
                email = user.Email,
                fullName = user.FullName,
                role,
                isActive = user.IsActive
            },
            mustChangePassword = user.MustChangePassword,
            nextRoute
        });
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null || !user.IsActive)
        {
            return Unauthorized();
        }

        var roles = await _userManager.GetRolesAsync(user);
        var role = roles.Contains("Administrator") ? "admin" : "student";

        return Ok(new
        {
            id = user.Id,
            email = user.Email,
            fullName = user.FullName,
            role,
            isActive = user.IsActive,
            mustChangePassword = user.MustChangePassword
        });
    }

    [HttpPost("change-initial-password")]
    [Authorize]
    public async Task<IActionResult> ChangeInitialPassword([FromBody] ChangeInitialPasswordRequest request)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null || !user.IsActive)
        {
            return Unauthorized();
        }

        var result = await _userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            return BadRequest(new { errors = result.Errors.Select(e => e.Description) });
        }

        user.MustChangePassword = false;
        user.InitialPasswordExpiresUtc = null;
        await _userManager.UpdateSecurityStampAsync(user);
        await _userManager.UpdateAsync(user);
        await _signInManager.RefreshSignInAsync(user);

        return Ok(new { message = "Password updated successfully.", mustChangePassword = false });
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return Ok(new { message = "Logged out." });
    }
}