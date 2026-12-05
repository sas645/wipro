using CourierTrack.Application.Abstractions;
using CourierTrack.Domain;
using CourierTrack.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace CourierTrack.Infrastructure.Data;

public class CourierDbContext(DbContextOptions<CourierDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Hub> Hubs => Set<Hub>();
    public DbSet<Route> Routes => Set<Route>();
    public DbSet<RouteStop> RouteStops => Set<RouteStop>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<Parcel> Parcels => Set<Parcel>();
    public DbSet<ScanEvent> ScanEvents => Set<ScanEvent>();
    public DbSet<DeliveryAttempt> DeliveryAttempts => Set<DeliveryAttempt>();
    public DbSet<ShipmentStatusHistory> ShipmentStatusHistory => Set<ShipmentStatusHistory>();

    /// <summary>Keyless entity mapped to the SQL view <c>vw_FailedDeliveryReport</c>.</summary>
    public DbSet<FailedDeliveryView> FailedDeliveryReport => Set<FailedDeliveryView>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<AppUser>(e =>
        {
            e.ToTable("Users");
            e.Property(x => x.FullName).HasMaxLength(120).IsRequired();
            e.Property(x => x.Email).HasMaxLength(160).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(15);
            e.Property(x => x.PasswordHash).HasMaxLength(256);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.Email).IsUnique();
            e.HasOne(x => x.Hub).WithMany().HasForeignKey(x => x.HubId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Hub>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(10).IsRequired();
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.City).HasMaxLength(60).IsRequired();
            e.Property(x => x.State).HasMaxLength(60);
            e.Property(x => x.Pincode).HasMaxLength(6).IsFixedLength();
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.Pincode);
            e.HasIndex(x => x.City);
        });

        b.Entity<Route>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
        });

        // Many-to-many Route <-> Hub with payload (Sequence)
        b.Entity<RouteStop>(e =>
        {
            e.HasKey(x => new { x.RouteId, x.HubId });
            e.HasOne(x => x.Route).WithMany(r => r.Stops).HasForeignKey(x => x.RouteId);
            e.HasOne(x => x.Hub).WithMany(h => h.RouteStops).HasForeignKey(x => x.HubId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.RouteId, x.Sequence }).IsUnique();
        });

        b.Entity<Shipment>(e =>
        {
            e.Property(x => x.AwbNumber).HasMaxLength(12).IsRequired();
            e.HasIndex(x => x.AwbNumber).IsUnique();               // search column
            e.HasIndex(x => x.ReceiverPhone);                      // search column
            e.HasIndex(x => new { x.Status, x.CurrentHubId });     // ops dashboards
            e.HasIndex(x => x.CustomerId);
            foreach (var p in new[] { nameof(Shipment.SenderName), nameof(Shipment.ReceiverName) })
                e.Property(p).HasMaxLength(120).IsRequired();
            foreach (var p in new[] { nameof(Shipment.SenderPhone), nameof(Shipment.ReceiverPhone) })
                e.Property(p).HasMaxLength(15).IsRequired();
            foreach (var p in new[] { nameof(Shipment.SenderAddress), nameof(Shipment.ReceiverAddress) })
                e.Property(p).HasMaxLength(300).IsRequired();
            foreach (var p in new[] { nameof(Shipment.SenderPincode), nameof(Shipment.ReceiverPincode) })
                e.Property(p).HasMaxLength(6).IsFixedLength().IsRequired();
            e.Property(x => x.Status).HasConversion<int>();
            e.Property(x => x.ServiceLevel).HasConversion<int>();
            e.Property(x => x.RescheduledSlot).HasConversion<int?>();
            e.Property(x => x.DeclaredValue).HasPrecision(12, 2);
            e.Property(x => x.Price).HasPrecision(10, 2);
            e.Property(x => x.ChargeableWeightKg).HasPrecision(8, 2);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne(x => x.Customer).WithMany(u => u.Shipments).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.OriginHub).WithMany().HasForeignKey(x => x.OriginHubId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DestinationHub).WithMany().HasForeignKey(x => x.DestinationHubId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CurrentHub).WithMany().HasForeignKey(x => x.CurrentHubId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Route).WithMany(r => r.Shipments).HasForeignKey(x => x.RouteId).OnDelete(DeleteBehavior.SetNull);
            // The status-audit trigger requires EF to not use OUTPUT clause on this table.
            e.ToTable(t => t.HasTrigger("trg_Shipments_StatusAudit"));
        });

        b.Entity<Parcel>(e =>
        {
            e.Property(x => x.ParcelNumber).HasMaxLength(16).IsRequired();
            e.Property(x => x.Description).HasMaxLength(200);
            e.HasIndex(x => x.ParcelNumber).IsUnique();
            foreach (var p in new[] { nameof(Parcel.WeightKg), nameof(Parcel.LengthCm), nameof(Parcel.WidthCm), nameof(Parcel.HeightCm) })
                e.Property(p).HasPrecision(8, 2);
            e.HasOne(x => x.Shipment).WithMany(s => s.Parcels).HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ScanEvent>(e =>
        {
            e.Property(x => x.ScanType).HasConversion<int>();
            e.Property(x => x.Remarks).HasMaxLength(250);
            e.HasIndex(x => new { x.HubId, x.ScannedAt });
            e.HasOne(x => x.Parcel).WithMany(p => p.ScanEvents).HasForeignKey(x => x.ParcelId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Hub).WithMany(h => h.ScanEvents).HasForeignKey(x => x.HubId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ScannedBy).WithMany().HasForeignKey(x => x.ScannedById).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<DeliveryAttempt>(e =>
        {
            e.Property(x => x.Outcome).HasConversion<int>();
            e.Property(x => x.FailureReason).HasConversion<int?>();
            e.Property(x => x.Notes).HasMaxLength(300);
            e.Property(x => x.ProofPhotoUrl).HasMaxLength(500);
            e.HasIndex(x => new { x.Outcome, x.AttemptedAt });
            e.HasOne(x => x.Shipment).WithMany(s => s.DeliveryAttempts).HasForeignKey(x => x.ShipmentId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Agent).WithMany().HasForeignKey(x => x.AgentId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<ShipmentStatusHistory>(e =>
        {
            e.ToTable("ShipmentStatusHistory");
            e.Property(x => x.OldStatus).HasConversion<int?>();
            e.Property(x => x.NewStatus).HasConversion<int>();
            e.HasIndex(x => x.ShipmentId);
        });

        b.Entity<FailedDeliveryView>(e =>
        {
            e.HasNoKey();
            e.ToView("vw_FailedDeliveryReport");
        });
    }
}

public class FailedDeliveryView
{
    public string AwbNumber { get; set; } = "";
    public string ReceiverName { get; set; } = "";
    public string ReceiverPhone { get; set; } = "";
    public int HubId { get; set; }
    public string HubCode { get; set; } = "";
    public string HubCity { get; set; } = "";
    public int AttemptNumber { get; set; }
    public DateTime AttemptedAt { get; set; }
    public FailureReason FailureReason { get; set; }
    public string? AgentName { get; set; }
    public string? Notes { get; set; }
}
