using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PhoneLink.Server.Data;
using PhoneLink.Server.Dtos;
using PhoneLink.Server.Hubs;
using PhoneLink.Server.Services;

namespace PhoneLink.Server.Controllers;

[Route("api/devices")]
[Authorize(Policy = "UserOnly")]
public class DevicesController(AppDbContext db, AuditService audit, IHubContext<DeviceHub> hub) : ApiControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<DeviceDto>>> List()
    {
        var devices = await db.Devices
            .Where(d => d.UserId == UserId && d.IsPaired)
            .OrderByDescending(d => d.IsDefault).ThenByDescending(d => d.LastSeenAt)
            .Select(d => new DeviceDto(d.Id, d.DeviceName, d.PhoneNumber, d.IsPaired, d.IsOnline,
                d.IsDefault, d.BatteryLevel, d.NetworkType, d.LastSeenAt, d.CreatedAt))
            .ToListAsync();
        return Ok(devices);
    }

    [HttpPost("{id:guid}/unpair")]
    public async Task<IActionResult> Unpair(Guid id)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == id && d.UserId == UserId);
        if (device is null) return NotFound(new { error = "Device not found." });

        device.IsPaired = false;
        device.IsOnline = false;
        device.IsDefault = false;
        audit.Log(UserId, device.Id, "device.unpaired", $"Device '{device.DeviceName}' unpaired");
        await db.SaveChangesAsync();

        // Tell the Android app it is no longer paired, and refresh web clients.
        await hub.Clients.Group(DeviceHub.DeviceGroup(device.Id)).SendAsync("DeviceUnpaired", new { deviceId = device.Id });
        await hub.Clients.Group(DeviceHub.UserGroup(UserId)).SendAsync("DeviceOffline", new { deviceId = device.Id, device.DeviceName });
        return Ok(new { message = "Device unpaired." });
    }

    [HttpPost("{id:guid}/set-default")]
    public async Task<IActionResult> SetDefault(Guid id)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == id && d.UserId == UserId && d.IsPaired);
        if (device is null) return NotFound(new { error = "Device not found." });

        await db.Devices.Where(d => d.UserId == UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.IsDefault, false));
        device.IsDefault = true;
        await db.SaveChangesAsync();
        return Ok(new { message = "Default device updated." });
    }
}
