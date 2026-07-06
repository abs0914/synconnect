namespace PhoneLink.Server.Dtos;

// ---- Auth ----
public record RegisterRequest(string FullName, string Email, string Password);
public record LoginRequest(string Email, string Password);
public record AuthResponse(string Token, Guid UserId, string FullName, string Email, string Role);

// ---- Pairing ----
public record CreateTokenResponse(string Token, DateTime ExpiresAt, string QrPngBase64, string QrPayload);
public record VerifyTokenRequest(string Token, string DeviceName, string DeviceUniqueId, string? PhoneNumber);
public record VerifyTokenResponse(string DeviceToken, Guid DeviceId, string AccountEmail, string AccountName);

// ---- Device ----
public record HeartbeatRequest(int? BatteryLevel, string? NetworkType, string? PhoneNumber);
public record UpdateStatusRequest(string? PhoneNumber, string? DeviceName);
public record CallLogSyncItem(string PhoneNumber, string? ContactName, string CallType,
    DateTime CallDateTime, int DurationSeconds, string? SimUsed);
public record SyncCallLogsRequest(List<CallLogSyncItem> Items);
public record SmsSyncItem(string PhoneNumber, string? ContactName, string MessageBody,
    string Direction, DateTime MessageDateTime, bool IsRead);
public record SyncSmsRequest(List<SmsSyncItem> Items);

// ---- Commands ----
public record CreateCallCommandRequest(string PhoneNumber, Guid? DeviceId);
public record CreateSmsCommandRequest(string RecipientNumber, string MessageBody, Guid? DeviceId);
public record UpdateCommandStatusRequest(Guid CommandId, string Status, string? ErrorMessage);

public record DeviceDto(Guid Id, string DeviceName, string? PhoneNumber, bool IsPaired, bool IsOnline,
    bool IsDefault, int? BatteryLevel, string? NetworkType, DateTime? LastSeenAt, DateTime CreatedAt);
