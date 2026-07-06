using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PhoneLink.Server.Data;
using PhoneLink.Server.Dtos;
using PhoneLink.Server.Models;
using PhoneLink.Server.Services;

namespace PhoneLink.Server.Controllers;

[Route("api/auth")]
public class AuthController(AppDbContext db, JwtService jwt, AuditService audit) : ApiControllerBase
{
    private static readonly PasswordHasher<User> Hasher = new();

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.FullName))
            return BadRequest(new { error = "Full name and email are required." });
        if (req.Password is null || req.Password.Length < 8)
            return BadRequest(new { error = "Password must be at least 8 characters." });

        var email = req.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email))
            return Conflict(new { error = "An account with this email already exists." });

        var user = new User
        {
            Id = Guid.NewGuid(),
            FullName = req.FullName.Trim(),
            Email = email,
            // First account becomes Admin, everyone after is Staff.
            Role = await db.Users.AnyAsync() ? Roles.Staff : Roles.Admin,
            CreatedAt = DateTime.UtcNow,
        };
        user.PasswordHash = Hasher.HashPassword(user, req.Password);
        db.Users.Add(user);
        audit.Log(user.Id, null, "user.register", $"Account created for {email}");
        await db.SaveChangesAsync();

        return Ok(new AuthResponse(jwt.CreateUserToken(user), user.Id, user.FullName, user.Email, user.Role));
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest req)
    {
        var email = (req.Email ?? "").Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user is null ||
            Hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password ?? "") == PasswordVerificationResult.Failed)
            return Unauthorized(new { error = "Invalid email or password." });

        audit.Log(user.Id, null, "user.login", "Signed in to web dashboard");
        await db.SaveChangesAsync();
        return Ok(new AuthResponse(jwt.CreateUserToken(user), user.Id, user.FullName, user.Email, user.Role));
    }

    [HttpPost("logout")]
    [Authorize(Policy = "UserOnly")]
    public async Task<IActionResult> Logout()
    {
        // JWTs are stateless; the client discards its token. Recorded for the audit trail.
        audit.Log(UserId, null, "user.logout", "Signed out of web dashboard");
        await db.SaveChangesAsync();
        return Ok(new { message = "Logged out." });
    }
}
