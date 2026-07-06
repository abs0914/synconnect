using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PhoneLink.Server.Data;
using PhoneLink.Server.Services;

namespace PhoneLink.Server.Hubs;

/// <summary>
/// Single hub for both web dashboard clients and Android devices.
/// Web clients join group "user-{userId}"; devices join "device-{deviceId}".
/// Events to Android: CallCommandReceived, SmsCommandReceived, DeviceUnpaired.
/// Events to web:     DeviceOnline, DeviceOffline, DevicePaired, CallStatusUpdated,
///                    SmsStatusUpdated, InboxSynced, CallLogsSynced.
/// </summary>
[Authorize]
public class DeviceHub(AppDbContext db) : Hub
{
    public static string UserGroup(Guid userId) => $"user-{userId}";
    public static string DeviceGroup(Guid deviceId) => $"device-{deviceId}";

    public override async Task OnConnectedAsync()
    {
        var userId = Guid.Parse(Context.User!.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var tokenType = Context.User!.FindFirstValue(JwtService.TokenTypeClaim);

        if (tokenType == "device")
        {
            var deviceId = Guid.Parse(Context.User!.FindFirstValue(JwtService.DeviceIdClaim)!);
            var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == deviceId && d.IsPaired);
            if (device is null)
            {
                Context.Abort();
                return;
            }
            await Groups.AddToGroupAsync(Context.ConnectionId, DeviceGroup(deviceId));
            device.IsOnline = true;
            device.LastSeenAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await Clients.Group(UserGroup(userId)).SendAsync("DeviceOnline", new { deviceId, device.DeviceName });
        }
        else
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
        }
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        var tokenType = Context.User?.FindFirstValue(JwtService.TokenTypeClaim);
        if (tokenType == "device")
        {
            var userId = Guid.Parse(Context.User!.FindFirstValue(ClaimTypes.NameIdentifier)!);
            var deviceId = Guid.Parse(Context.User!.FindFirstValue(JwtService.DeviceIdClaim)!);
            var device = await db.Devices.FindAsync(deviceId);
            if (device is not null)
            {
                device.IsOnline = false;
                device.LastSeenAt = DateTime.UtcNow;
                await db.SaveChangesAsync();
                await Clients.Group(UserGroup(userId)).SendAsync("DeviceOffline", new { deviceId, device.DeviceName });
            }
        }
        await base.OnDisconnectedAsync(exception);
    }
}
