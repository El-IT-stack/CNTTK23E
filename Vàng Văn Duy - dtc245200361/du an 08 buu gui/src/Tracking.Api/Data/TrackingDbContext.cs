using Microsoft.EntityFrameworkCore;
using Tracking.Api.Models;

namespace Tracking.Api.Data;

public sealed class TrackingDbContext(DbContextOptions<TrackingDbContext> options) : DbContext(options)
{
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<ShipmentHistory> ShipmentHistory => Set<ShipmentHistory>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Shipment>()
            .HasIndex(shipment => shipment.TrackingCode)
            .IsUnique();

        modelBuilder.Entity<Shipment>()
            .HasMany(shipment => shipment.History)
            .WithOne(history => history.Shipment)
            .HasForeignKey(history => history.ShipmentId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ShipmentHistory>()
            .HasIndex(history => new { history.ShipmentId, history.OccurredAt });
    }
}
