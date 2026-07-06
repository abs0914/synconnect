using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using PhoneLink.Server.Data;
using PhoneLink.Server.Hubs;

namespace PhoneLink.Server.Services;

/// <summary>
/// Marks devices offline when no heartbeat/connection activity has been seen recently.
/// Heartbeats arrive every 30-60s; a device is considered offline after 2 minutes of silence.
/// </summary>
public class OfflineSweeper(IServiceScopeFactory scopeFactory, IHubContext<DeviceHub> hub) : BackgroundService
{
    private static readonly TimeSpan Threshold = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var cutoff = DateTime.UtcNow - Threshold;
                var stale = await db.Devices
                    .Where(d => d.IsOnline && (d.LastSeenAt == null || d.LastSeenAt < cutoff))
                    .ToListAsync(stoppingToken);
                foreach (var device in stale)
                {
                    device.IsOnline = false;
                    await hub.Clients.Group(DeviceHub.UserGroup(device.UserId))
                        .SendAsync("DeviceOffline", new { deviceId = device.Id, device.DeviceName }, stoppingToken);
                }
                if (stale.Count > 0) await db.SaveChangesAsync(stoppingToken);
            }
            catch (OperationCanceledException) { throw; }
            catch { /* keep sweeping on transient errors */ }
        }
    }
}
