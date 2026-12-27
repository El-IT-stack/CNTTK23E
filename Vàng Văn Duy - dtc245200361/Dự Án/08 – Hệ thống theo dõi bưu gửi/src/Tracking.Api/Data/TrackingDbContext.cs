using Microsoft.EntityFrameworkCore;
using Tracking.Api.Models;

namespace Tracking.Api.Data;

public sealed class TrackingDbContext(DbContextOptions<TrackingDbContext> options) : DbContext(options)
{
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<ShipmentHistory> ShipmentHistory => Set<ShipmentHistory>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Shipment>()
            .HasIndex(shipment => shipment.TrackingCode)
            .IsUnique();

        modelBuilder.Entity<UserAccount>()
            .HasIndex(user => user.Email)
            .IsUnique();

        modelBuilder.Entity<Shipment>()
            .HasOne(shipment => shipment.SenderUser)
            .WithMany(user => user.SentShipments)
            .HasForeignKey(shipment => shipment.SenderUserId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Shipment>()
            .HasOne(shipment => shipment.RecipientUser)
            .WithMany(user => user.ReceivedShipments)
            .HasForeignKey(shipment => shipment.RecipientUserId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Shipment>()
            .HasMany(shipment => shipment.History)
            .WithOne(history => history.Shipment)
            .HasForeignKey(history => history.ShipmentId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ShipmentHistory>()
            .HasIndex(history => new { history.ShipmentId, history.OccurredAt });
    }
}
