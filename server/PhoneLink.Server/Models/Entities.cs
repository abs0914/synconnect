namespace PhoneLink.Server.Models;

public static class Roles
{
    public const string Admin = "Admin";
    public const string Staff = "Staff";
}

public static class CommandStatus
{
    // Call: pending -> received -> dialing -> started -> completed | failed
    // SMS:  pending -> queued -> sending -> sent | failed
    public const string Pending = "pending";
    public const string Failed = "failed";
}

public class User
{
    public Guid Id { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = Roles.Staff;
    public DateTime CreatedAt { get; set; }

    public ICollection<Device> Devices { get; set; } = new List<Device>();
}

public class Device
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string DeviceName { get; set; } = "";
    public string DeviceUniqueId { get; set; } = "";
    public string? PhoneNumber { get; set; }
    public bool IsPaired { get; set; }
    public bool IsOnline { get; set; }
    public bool IsDefault { get; set; }
    public int? BatteryLevel { get; set; }
    public string? NetworkType { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public DateTime CreatedAt { get; set; }

    public User? User { get; set; }
}

public class PairingToken
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Token { get; set; } = "";
    public DateTime ExpiresAt { get; set; }
    public bool IsUsed { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class CallCommand
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid DeviceId { get; set; }
    public string PhoneNumber { get; set; } = "";
    public string Status { get; set; } = CommandStatus.Pending;
    public string? ErrorMessage { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class SmsCommand
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid DeviceId { get; set; }
    public string RecipientNumber { get; set; } = "";
    public string MessageBody { get; set; } = "";
    public string Status { get; set; } = CommandStatus.Pending;
    public string? ErrorMessage { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class CallLogEntry
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid DeviceId { get; set; }
    public string PhoneNumber { get; set; } = "";
    public string? ContactName { get; set; }
    public string CallType { get; set; } = ""; // incoming | outgoing | missed
    public DateTime CallDateTime { get; set; }
    public int DurationSeconds { get; set; }
    public string? SimUsed { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class SmsMessage
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid DeviceId { get; set; }
    public string PhoneNumber { get; set; } = "";
    public string? ContactName { get; set; }
    public string MessageBody { get; set; } = "";
    public string Direction { get; set; } = ""; // inbound | outbound
    public string Status { get; set; } = "";    // received | sent | failed
    public bool IsRead { get; set; }
    public DateTime MessageDateTime { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AuditLog
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid? DeviceId { get; set; }
    public string Action { get; set; } = "";
    public string Details { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
