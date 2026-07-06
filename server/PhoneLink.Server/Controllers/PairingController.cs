using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PhoneLink.Server.Data;
using PhoneLink.Server.Dtos;
using PhoneLink.Server.Hubs;
using PhoneLink.Server.Models;
using PhoneLink.Server.Services;
using QRCoder;

namespace PhoneLink.Server.Controllers;

[Route("api/pairing")]
public class PairingController(AppDbContext db, JwtService jwt, AuditService audit,
    IHubContext<DeviceHub> hub, IConfiguration config) : ApiControllerBase
{
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromMinutes(5);

    [HttpPost("create-token")]
    [Authorize(Policy = "UserOnly")]
    public async Task<ActionResult<CreateTokenResponse>> CreateToken()
    {
        // Invalidate any previous unused tokens for this user (one active token at a time).
        await db.PairingTokens
            .Where(t => t.UserId == UserId && !t.IsUsed)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsUsed, true));

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var entry = new PairingToken
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            Token = token,
            ExpiresAt = DateTime.UtcNow.Add(TokenLifetime),
            IsUsed = false,
            CreatedAt = DateTime.UtcNow,
        };
        db.PairingTokens.Add(entry);
        audit.Log(UserId, null, "pairing.token_created", "QR pairing token generated");
        await db.SaveChangesAsync();

        // The QR encodes the server URL so the Android app knows where to connect.
        var serverUrl = config["PublicBaseUrl"];
        if (string.IsNullOrWhiteSpace(serverUrl))
            serverUrl = $"{Request.Scheme}://{Request.Host}";
        var payload = JsonSerializer.Serialize(new { v = 1, serverUrl, token });

        using var qrData = new QRCodeGenerator().CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(qrData).GetGraphic(10);

        return Ok(new CreateTokenResponse(token, entry.ExpiresAt, Convert.ToBase64String(png), payload));
    }

    /// <summary>Called by the Android app after scanning the QR code. Anonymous by design:
    /// the one-time token itself is the credential.</summary>
    [HttpPost("verify-token")]
    [AllowAnonymous]
    public async Task<ActionResult<VerifyTokenResponse>> VerifyToken(VerifyTokenRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Token) || string.IsNullOrWhiteSpace(req.DeviceUniqueId))
            return BadRequest(new { error = "Token and device id are required." });

        var entry = await db.PairingTokens.FirstOrDefaultAsync(t => t.Token == req.Token);
        if (entry is null || entry.IsUsed || entry.ExpiresAt < DateTime.UtcNow)
            return BadRequest(new { error = "Pairing code is invalid or has expired. Generate a new QR code." });

        entry.IsUsed = true; // one-time use

        var user = await db.Users.FirstAsync(u => u.Id == entry.UserId);

        // Re-pairing the same physical device updates the existing record.
        var device = await db.Devices.FirstOrDefaultAsync(
            d => d.UserId == user.Id && d.DeviceUniqueId == req.DeviceUniqueId);
        if (device is null)
        {
            device = new Device
            {
                Id = Guid.NewGuid(),
                UserId = user.Id,
                DeviceUniqueId = req.DeviceUniqueId,
                CreatedAt = DateTime.UtcNow,
                // First paired device becomes the default command target.
                IsDefault = !await db.Devices.AnyAsync(d => d.UserId == user.Id && d.IsPaired),
            };
            db.Devices.Add(device);
        }
        device.DeviceName = string.IsNullOrWhiteSpace(req.DeviceName) ? "Android device" : req.DeviceName.Trim();
        device.PhoneNumber = req.PhoneNumber;
        device.IsPaired = true;
        device.IsOnline = true;
        device.LastSeenAt = DateTime.UtcNow;

        audit.Log(user.Id, device.Id, "device.paired", $"Device '{device.DeviceName}' paired via QR code");
        await db.SaveChangesAsync();

        await hub.Clients.Group(DeviceHub.UserGroup(user.Id)).SendAsync("DevicePaired", new
        {
            deviceId = device.Id,
            device.DeviceName,
            device.PhoneNumber,
        });

        return Ok(new VerifyTokenResponse(jwt.CreateDeviceToken(device), device.Id, user.Email, user.FullName));
    }
}
