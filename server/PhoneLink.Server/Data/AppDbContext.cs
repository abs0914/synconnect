using Microsoft.EntityFrameworkCore;
using PhoneLink.Server.Models;

namespace PhoneLink.Server.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Device> Devices => Set<Device>();
    public DbSet<PairingToken> PairingTokens => Set<PairingToken>();
    public DbSet<CallCommand> CallCommands => Set<CallCommand>();
    public DbSet<SmsCommand> SmsCommands => Set<SmsCommand>();
    public DbSet<CallLogEntry> CallLogs => Set<CallLogEntry>();
    public DbSet<SmsMessage> SmsMessages => Set<SmsMessage>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.FullName).HasMaxLength(200);
            e.Property(x => x.Role).HasMaxLength(20);
        });

        b.Entity<Device>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.DeviceUniqueId }).IsUnique();
            e.Property(x => x.DeviceName).HasMaxLength(200);
            e.Property(x => x.DeviceUniqueId).HasMaxLength(200);
            e.Property(x => x.PhoneNumber).HasMaxLength(32);
            e.HasOne(x => x.User).WithMany(u => u.Devices).HasForeignKey(x => x.UserId);
        });

        b.Entity<PairingToken>(e =>
        {
            e.HasIndex(x => x.Token).IsUnique();
            e.Property(x => x.Token).HasMaxLength(128);
        });

        b.Entity<CallCommand>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.Property(x => x.PhoneNumber).HasMaxLength(32);
            e.Property(x => x.Status).HasMaxLength(20);
        });

        b.Entity<SmsCommand>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.Property(x => x.RecipientNumber).HasMaxLength(32);
            e.Property(x => x.Status).HasMaxLength(20);
        });

        b.Entity<CallLogEntry>(e =>
        {
            // Dedupe key for repeated syncs from the device.
            e.HasIndex(x => new { x.DeviceId, x.PhoneNumber, x.CallDateTime, x.CallType }).IsUnique();
            e.Property(x => x.PhoneNumber).HasMaxLength(32);
            e.Property(x => x.CallType).HasMaxLength(16);
        });

        b.Entity<SmsMessage>(e =>
        {
            e.HasIndex(x => new { x.DeviceId, x.PhoneNumber, x.MessageDateTime, x.Direction }).IsUnique();
            e.Property(x => x.PhoneNumber).HasMaxLength(32);
            e.Property(x => x.Direction).HasMaxLength(10);
            e.Property(x => x.Status).HasMaxLength(20);
        });

        b.Entity<AuditLog>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.Property(x => x.Action).HasMaxLength(64);
        });
    }
}
