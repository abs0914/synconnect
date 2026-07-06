using PhoneLink.Server.Data;
using PhoneLink.Server.Models;

namespace PhoneLink.Server.Services;

public class AuditService(AppDbContext db)
{
    /// <summary>Adds an audit entry to the current unit of work (saved by the caller's SaveChanges).</summary>
    public void Log(Guid userId, Guid? deviceId, string action, string details)
    {
        db.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            DeviceId = deviceId,
            Action = action,
            Details = details,
            CreatedAt = DateTime.UtcNow,
        });
    }
}
