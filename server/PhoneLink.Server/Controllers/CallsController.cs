using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PhoneLink.Server.Data;
using PhoneLink.Server.Dtos;
using PhoneLink.Server.Hubs;
using PhoneLink.Server.Models;
using PhoneLink.Server.Services;

namespace PhoneLink.Server.Controllers;

[Route("api/calls")]
public class CallsController(AppDbContext db, AuditService audit, IHubContext<DeviceHub> hub) : ApiControllerBase
{
    private static readonly string[] ValidStatuses = ["received", "dialing", "started", "completed", "failed"];

    [HttpPost("create-command")]
    [Authorize(Policy = "UserOnly")]
    public async Task<IActionResult> CreateCommand(CreateCallCommandRequest req)
    {
        var number = (req.PhoneNumber ?? "").Trim();
        if (number.Length < 3 || !number.All(c => char.IsDigit(c) || c is '+' or '*' or '#'))
            return BadRequest(new { error = "Enter a valid phone number." });

        // Target: explicit device, or the user's default/first online paired device.
        var device = req.DeviceId is Guid id
            ? await db.Devices.FirstOrDefaultAsync(d => d.Id == id && d.UserId == UserId && d.IsPaired)
            : await db.Devices.Where(d => d.UserId == UserId && d.IsPaired && d.IsOnline)
                .OrderByDescending(d => d.IsDefault).FirstOrDefaultAsync();
        if (device is null)
            return BadRequest(new { error = "No Android phone connected." });
        if (!device.IsOnline)
            return BadRequest(new { error = $"'{device.DeviceName}' is offline." });

        var cmd = new CallCommand
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            DeviceId = device.Id,
            PhoneNumber = number,
            Status = CommandStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        db.CallCommands.Add(cmd);
        audit.Log(UserId, device.Id, "call.command_created", $"Call command to {number}");
        await db.SaveChangesAsync();

        await hub.Clients.Group(DeviceHub.DeviceGroup(device.Id)).SendAsync("CallCommandReceived", new
        {
            commandId = cmd.Id,
            phoneNumber = number,
        });
        return Ok(new { commandId = cmd.Id, deviceId = device.Id, status = cmd.Status });
    }

    [HttpPost("update-command-status")]
    [Authorize(Policy = "DeviceOnly")]
    public async Task<IActionResult> UpdateCommandStatus(UpdateCommandStatusRequest req)
    {
        if (!ValidStatuses.Contains(req.Status))
            return BadRequest(new { error = "Invalid status." });

        var cmd = await db.CallCommands.FirstOrDefaultAsync(
            c => c.Id == req.CommandId && c.DeviceId == DeviceId && c.UserId == UserId);
        if (cmd is null) return NotFound(new { error = "Command not found." });

        cmd.Status = req.Status;
        cmd.ErrorMessage = req.ErrorMessage;
        cmd.UpdatedAt = DateTime.UtcNow;
        if (req.Status == "failed")
            audit.Log(UserId, DeviceId, "call.failed", $"Call to {cmd.PhoneNumber} failed: {req.ErrorMessage}");
        await db.SaveChangesAsync();

        await hub.Clients.Group(DeviceHub.UserGroup(UserId)).SendAsync("CallStatusUpdated", new
        {
            commandId = cmd.Id,
            phoneNumber = cmd.PhoneNumber,
            status = cmd.Status,
            errorMessage = cmd.ErrorMessage,
        });
        return Ok(new { ok = true });
    }

    [HttpGet("history")]
    [Authorize(Policy = "UserOnly")]
    public async Task<IActionResult> History([FromQuery] string? range, [FromQuery] string? type,
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
    {
        var q = db.CallLogs.Where(c => c.UserId == UserId);

        var today = DateTime.UtcNow.Date;
        q = range switch
        {
            "today" => q.Where(c => c.CallDateTime >= today),
            "7days" => q.Where(c => c.CallDateTime >= today.AddDays(-7)),
            _ => q,
        };
        if (type is "incoming" or "outgoing" or "missed")
            q = q.Where(c => c.CallType == type);
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(c => c.PhoneNumber.Contains(search) ||
                             (c.ContactName != null && c.ContactName.Contains(search)));

        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await q.CountAsync();
        var items = await q.OrderByDescending(c => c.CallDateTime)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize)
            .Select(c => new
            {
                c.Id, c.PhoneNumber, c.ContactName, c.CallType,
                c.CallDateTime, c.DurationSeconds, c.SimUsed, c.DeviceId,
            })
            .ToListAsync();
        return Ok(new { total, items });
    }

    /// <summary>Recent call commands (for the dialer's "recent" list and activity feed).</summary>
    [HttpGet("commands")]
    [Authorize(Policy = "UserOnly")]
    public async Task<IActionResult> Commands([FromQuery] int take = 20)
    {
        var items = await db.CallCommands.Where(c => c.UserId == UserId)
            .OrderByDescending(c => c.CreatedAt).Take(Math.Clamp(take, 1, 100))
            .Select(c => new { c.Id, c.PhoneNumber, c.Status, c.ErrorMessage, c.CreatedAt, c.UpdatedAt })
            .ToListAsync();
        return Ok(items);
    }
}
