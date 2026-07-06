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

[Route("api/sms")]
public class SmsController(AppDbContext db, AuditService audit, IHubContext<DeviceHub> hub) : ApiControllerBase
{
    private static readonly string[] ValidStatuses = ["queued", "sending", "sent", "failed"];

    [HttpPost("create-command")]
    [Authorize(Policy = "UserOnly")]
    public async Task<IActionResult> CreateCommand(CreateSmsCommandRequest req)
    {
        var number = (req.RecipientNumber ?? "").Trim();
        if (number.Length < 3 || !number.All(c => char.IsDigit(c) || c == '+'))
            return BadRequest(new { error = "Enter a valid recipient number." });
        if (string.IsNullOrWhiteSpace(req.MessageBody))
            return BadRequest(new { error = "Message body is required." });
        if (req.MessageBody.Length > 1600)
            return BadRequest(new { error = "Message is too long (max 1600 characters)." });

        var device = req.DeviceId is Guid id
            ? await db.Devices.FirstOrDefaultAsync(d => d.Id == id && d.UserId == UserId && d.IsPaired)
            : await db.Devices.Where(d => d.UserId == UserId && d.IsPaired && d.IsOnline)
                .OrderByDescending(d => d.IsDefault).FirstOrDefaultAsync();
        if (device is null)
            return BadRequest(new { error = "No Android phone connected." });
        if (!device.IsOnline)
            return BadRequest(new { error = $"'{device.DeviceName}' is offline." });

        var cmd = new SmsCommand
        {
            Id = Guid.NewGuid(),
            UserId = UserId,
            DeviceId = device.Id,
            RecipientNumber = number,
            MessageBody = req.MessageBody,
            Status = CommandStatus.Pending,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow,
        };
        db.SmsCommands.Add(cmd);
        audit.Log(UserId, device.Id, "sms.command_created", $"SMS command to {number} ({req.MessageBody.Length} chars)");
        await db.SaveChangesAsync();

        await hub.Clients.Group(DeviceHub.DeviceGroup(device.Id)).SendAsync("SmsCommandReceived", new
        {
            commandId = cmd.Id,
            recipientNumber = number,
            messageBody = req.MessageBody,
        });
        return Ok(new { commandId = cmd.Id, deviceId = device.Id, status = cmd.Status });
    }

    [HttpPost("update-command-status")]
    [Authorize(Policy = "DeviceOnly")]
    public async Task<IActionResult> UpdateCommandStatus(UpdateCommandStatusRequest req)
    {
        if (!ValidStatuses.Contains(req.Status))
            return BadRequest(new { error = "Invalid status." });

        var cmd = await db.SmsCommands.FirstOrDefaultAsync(
            c => c.Id == req.CommandId && c.DeviceId == DeviceId && c.UserId == UserId);
        if (cmd is null) return NotFound(new { error = "Command not found." });

        cmd.Status = req.Status;
        cmd.ErrorMessage = req.ErrorMessage;
        cmd.UpdatedAt = DateTime.UtcNow;

        // Record successfully sent messages in the outbound SMS history.
        if (req.Status == "sent")
        {
            db.SmsMessages.Add(new SmsMessage
            {
                Id = Guid.NewGuid(),
                UserId = UserId,
                DeviceId = DeviceId,
                PhoneNumber = cmd.RecipientNumber,
                MessageBody = cmd.MessageBody,
                Direction = "outbound",
                Status = "sent",
                IsRead = true,
                MessageDateTime = DateTime.UtcNow,
                CreatedAt = DateTime.UtcNow,
            });
        }
        if (req.Status == "failed")
            audit.Log(UserId, DeviceId, "sms.failed", $"SMS to {cmd.RecipientNumber} failed: {req.ErrorMessage}");
        await db.SaveChangesAsync();

        await hub.Clients.Group(DeviceHub.UserGroup(UserId)).SendAsync("SmsStatusUpdated", new
        {
            commandId = cmd.Id,
            recipientNumber = cmd.RecipientNumber,
            status = cmd.Status,
            errorMessage = cmd.ErrorMessage,
        });
        return Ok(new { ok = true });
    }

    [HttpGet("inbox")]
    [Authorize(Policy = "UserOnly")]
    public async Task<IActionResult> Inbox([FromQuery] string? search,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        => Ok(await QueryMessages("inbound", search, page, pageSize));

    [HttpGet("sent")]
    [Authorize(Policy = "UserOnly")]
    public async Task<IActionResult> Sent([FromQuery] string? search,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 50)
        => Ok(await QueryMessages("outbound", search, page, pageSize));

    /// <summary>Recent SMS commands with live status (for the sent tab / activity feed).</summary>
    [HttpGet("commands")]
    [Authorize(Policy = "UserOnly")]
    public async Task<IActionResult> Commands([FromQuery] int take = 20)
    {
        var items = await db.SmsCommands.Where(c => c.UserId == UserId)
            .OrderByDescending(c => c.CreatedAt).Take(Math.Clamp(take, 1, 100))
            .Select(c => new { c.Id, c.RecipientNumber, c.MessageBody, c.Status, c.ErrorMessage, c.CreatedAt, c.UpdatedAt })
            .ToListAsync();
        return Ok(items);
    }

    private async Task<object> QueryMessages(string direction, string? search, int page, int pageSize)
    {
        var q = db.SmsMessages.Where(m => m.UserId == UserId && m.Direction == direction);
        if (!string.IsNullOrWhiteSpace(search))
            q = q.Where(m => m.PhoneNumber.Contains(search) || m.MessageBody.Contains(search) ||
                             (m.ContactName != null && m.ContactName.Contains(search)));

        pageSize = Math.Clamp(pageSize, 1, 200);
        var total = await q.CountAsync();
        var items = await q.OrderByDescending(m => m.MessageDateTime)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize)
            .Select(m => new
            {
                m.Id, m.PhoneNumber, m.ContactName, m.MessageBody,
                m.Status, m.IsRead, m.MessageDateTime, m.DeviceId,
            })
            .ToListAsync();
        return new { total, items };
    }
}
