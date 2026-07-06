using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PhoneLink.Server.Data;

namespace PhoneLink.Server.Controllers;

[Route("api/dashboard")]
[Authorize(Policy = "UserOnly")]
public class DashboardController(AppDbContext db) : ApiControllerBase
{
    [HttpGet("stats")]
    public async Task<IActionResult> Stats()
    {
        var today = DateTime.UtcNow.Date;

        var callsToday = await db.CallCommands.CountAsync(c => c.UserId == UserId && c.CreatedAt >= today);
        var smsToday = await db.SmsCommands.CountAsync(c => c.UserId == UserId && c.CreatedAt >= today && c.Status != "failed");
        var missedCalls = await db.CallLogs.CountAsync(c => c.UserId == UserId && c.CallType == "missed" && c.CallDateTime >= today);
        var lastSync = await db.Devices.Where(d => d.UserId == UserId && d.IsPaired)
            .MaxAsync(d => (DateTime?)d.LastSeenAt);

        var recentActivity = await db.AuditLogs.Where(a => a.UserId == UserId)
            .OrderByDescending(a => a.CreatedAt).Take(15)
            .Select(a => new { a.Action, a.Details, a.CreatedAt })
            .ToListAsync();

        return Ok(new { callsToday, smsToday, missedCalls, lastSync, recentActivity });
    }

    [HttpGet("audit")]
    public async Task<IActionResult> Audit([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
    {
        pageSize = Math.Clamp(pageSize, 1, 200);
        var q = db.AuditLogs.Where(a => a.UserId == UserId);
        var total = await q.CountAsync();
        var items = await q.OrderByDescending(a => a.CreatedAt)
            .Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize)
            .Select(a => new { a.Id, a.DeviceId, a.Action, a.Details, a.CreatedAt })
            .ToListAsync();
        return Ok(new { total, items });
    }
}
