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

/// <summary>Endpoints called by the Android companion app (device JWT required).</summary>
[Route("api/device")]
[Authorize(Policy = "DeviceOnly")]
public class DeviceController(AppDbContext db, IHubContext<DeviceHub> hub) : ApiControllerBase
{
    private async Task<Device?> GetPairedDevice() =>
        await db.Devices.FirstOrDefaultAsync(d => d.Id == DeviceId && d.UserId == UserId && d.IsPaired);

    [HttpPost("heartbeat")]
    public async Task<IActionResult> Heartbeat(HeartbeatRequest req)
    {
        var device = await GetPairedDevice();
        if (device is null) return Unauthorized(new { error = "Device is not paired.", unpaired = true });

        var wasOffline = !device.IsOnline;
        device.IsOnline = true;
        device.LastSeenAt = DateTime.UtcNow;
        if (req.BatteryLevel is not null) device.BatteryLevel = req.BatteryLevel;
        if (!string.IsNullOrWhiteSpace(req.NetworkType)) device.NetworkType = req.NetworkType;
        if (!string.IsNullOrWhiteSpace(req.PhoneNumber)) device.PhoneNumber = req.PhoneNumber;
        await db.SaveChangesAsync();

        var status = new
        {
            deviceId = device.Id,
            device.DeviceName,
            device.BatteryLevel,
            device.NetworkType,
            device.LastSeenAt,
            isOnline = true,
        };
        await hub.Clients.Group(DeviceHub.UserGroup(UserId))
            .SendAsync(wasOffline ? "DeviceOnline" : "DeviceStatusUpdated", status);
        return Ok(new { ok = true });
    }

    [HttpPost("update-status")]
    public async Task<IActionResult> UpdateStatus(UpdateStatusRequest req)
    {
        var device = await GetPairedDevice();
        if (device is null) return Unauthorized(new { error = "Device is not paired.", unpaired = true });

        if (!string.IsNullOrWhiteSpace(req.PhoneNumber)) device.PhoneNumber = req.PhoneNumber;
        if (!string.IsNullOrWhiteSpace(req.DeviceName)) device.DeviceName = req.DeviceName.Trim();
        await db.SaveChangesAsync();
        return Ok(new { ok = true });
    }

    [HttpPost("sync-call-logs")]
    public async Task<IActionResult> SyncCallLogs(SyncCallLogsRequest req)
    {
        var device = await GetPairedDevice();
        if (device is null) return Unauthorized(new { error = "Device is not paired.", unpaired = true });

        var added = 0;
        foreach (var item in req.Items.Take(500))
        {
            var exists = await db.CallLogs.AnyAsync(c =>
                c.DeviceId == device.Id && c.PhoneNumber == item.PhoneNumber &&
                c.CallDateTime == item.CallDateTime && c.CallType == item.CallType);
            if (exists) continue;
            db.CallLogs.Add(new CallLogEntry
            {
                Id = Guid.NewGuid(),
                UserId = UserId,
                DeviceId = device.Id,
                PhoneNumber = item.PhoneNumber,
                ContactName = item.ContactName,
                CallType = item.CallType,
                CallDateTime = item.CallDateTime,
                DurationSeconds = item.DurationSeconds,
                SimUsed = item.SimUsed,
                CreatedAt = DateTime.UtcNow,
            });
            added++;
        }
        await db.SaveChangesAsync();

        await hub.Clients.Group(DeviceHub.UserGroup(UserId))
            .SendAsync("CallLogsSynced", new { deviceId = device.Id, added });
        return Ok(new { added });
    }

    [HttpPost("sync-sms-inbox")]
    public async Task<IActionResult> SyncSmsInbox(SyncSmsRequest req)
    {
        var device = await GetPairedDevice();
        if (device is null) return Unauthorized(new { error = "Device is not paired.", unpaired = true });

        var added = 0;
        foreach (var item in req.Items.Take(500))
        {
            var direction = item.Direction is "outbound" ? "outbound" : "inbound";
            var exists = await db.SmsMessages.AnyAsync(m =>
                m.DeviceId == device.Id && m.PhoneNumber == item.PhoneNumber &&
                m.MessageDateTime == item.MessageDateTime && m.Direction == direction);
            if (exists) continue;
            db.SmsMessages.Add(new SmsMessage
            {
                Id = Guid.NewGuid(),
                UserId = UserId,
                DeviceId = device.Id,
                PhoneNumber = item.PhoneNumber,
                ContactName = item.ContactName,
                MessageBody = item.MessageBody,
                Direction = direction,
                Status = direction == "inbound" ? "received" : "sent",
                IsRead = item.IsRead,
                MessageDateTime = item.MessageDateTime,
                CreatedAt = DateTime.UtcNow,
            });
            added++;
        }
        await db.SaveChangesAsync();

        await hub.Clients.Group(DeviceHub.UserGroup(UserId))
            .SendAsync("InboxSynced", new { deviceId = device.Id, added });
        return Ok(new { added });
    }
}
