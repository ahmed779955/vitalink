using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using Vitalink.Application.Common;
using Vitalink.Application.DTOs;
using Vitalink.Domain.Entities;
using Vitalink.Infrastructure.Auth;
using Vitalink.Infrastructure.Persistence;

namespace Vitalink.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly SignInManager<ApplicationUser> _signIn;
    private readonly JwtTokenService _jwt;
    private readonly VitalinkDbContext _db;
    private readonly ICurrentUser _current;

    public AuthController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
        JwtTokenService jwt, VitalinkDbContext db, ICurrentUser current)
    {
        _users = users;
        _signIn = signIn;
        _jwt = jwt;
        _db = db;
        _current = current;
    }

    /// <summary>Login. The SAME error for unknown email and wrong password (no account enumeration).</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim();
        var user = await _users.FindByEmailAsync(email);
        if (user == null || !user.IsActive)
            throw new ServiceException(401, "INVALID_CREDENTIALS", "Invalid email or password");

        var check = await _signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (!check.Succeeded)
            throw new ServiceException(401, "INVALID_CREDENTIALS", "Invalid email or password");

        var (token, expires) = _jwt.CreateToken(user);
        return Ok(new LoginResponse(token, expires, new AuthUserDto(user.Id, user.FullName, user.Email!, user.Role.ToString(), null)));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<AuthUserDto>> Me(CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(_current.UserId.ToString())
            ?? throw ServiceException.NotFound("User");
        int? patientId = user.Role == Domain.Enums.Role.Patient ? user.Id : null;
        return Ok(new AuthUserDto(user.Id, user.FullName, user.Email!, user.Role.ToString(), patientId));
    }

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(_current.UserId.ToString())
            ?? throw ServiceException.NotFound("User");
        var result = await _users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == "PasswordMismatch"))
                throw new ServiceException(401, "INVALID_CREDENTIALS", "Current password is incorrect");
            throw new ServiceException(400, "VALIDATION_FAILED", "Password does not meet the policy",
                result.Errors.GroupBy(e => "newPassword").ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));
        }
        return NoContent();
    }
}
