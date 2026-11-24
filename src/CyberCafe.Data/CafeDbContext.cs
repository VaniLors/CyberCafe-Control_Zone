using CyberCafe.Domain;
using Microsoft.EntityFrameworkCore;

namespace CyberCafe.Data;

public class CafeDbContext : DbContext
{
    public CafeDbContext(DbContextOptions<CafeDbContext> options) : base(options)
    {
    }

    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<RatePlan> RatePlans => Set<RatePlan>();
    public DbSet<Resource> Resources => Set<Resource>();
    public DbSet<CafeSession> Sessions => Set<CafeSession>();
    public DbSet<Shift> Shifts => Set<Shift>();
    public DbSet<Sale> Sales => Set<Sale>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<CashMovement> CashMovements => Set<CashMovement>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder
            .Properties<DateTimeOffset>()
            .HaveConversion<DateTimeOffsetToUtcTicksConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Employee>(e =>
        {
            e.Property(x => x.DisplayName).HasMaxLength(80).IsRequired();
            e.Property(x => x.PhotoSource).HasMaxLength(400);
            e.HasIndex(x => x.DisplayName).IsUnique();
        });

        modelBuilder.Entity<RatePlan>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.Property(x => x.PricePerHour).HasColumnType("TEXT");
        });

        modelBuilder.Entity<Resource>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(20).IsRequired();
            e.Property(x => x.Name).HasMaxLength(80).IsRequired();
            e.Property(x => x.IpAddress).HasMaxLength(45);
            e.Property(x => x.MacAddress).HasMaxLength(32);
            e.Property(x => x.Notes).HasMaxLength(300);

            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => new { x.Type, x.SortOrder });

            e.HasOne(x => x.RatePlan)
                .WithMany()
                .HasForeignKey(x => x.RatePlanId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CafeSession>(e =>
        {
            e.Property(x => x.RatePlanName).HasMaxLength(80);
            e.Property(x => x.PricePerHour).HasColumnType("TEXT");
            e.Property(x => x.PrepaidAmount).HasColumnType("TEXT");
            e.Property(x => x.EndReason).HasMaxLength(200);
            e.Property(x => x.Notes).HasMaxLength(300);

            e.HasIndex(x => new { x.ResourceId, x.Status });
            e.HasIndex(x => new { x.ShiftId, x.Status });
            e.HasIndex(x => x.StartedAt);

            // Un recurso no puede tener dos sesiones activas al mismo tiempo.
            e.HasIndex(x => x.ResourceId)
                .HasFilter("\"Status\" = 0")
                .IsUnique();

            e.HasOne(x => x.Resource)
                .WithMany(x => x.Sessions)
                .HasForeignKey(x => x.ResourceId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Employee)
                .WithMany()
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Shift)
                .WithMany()
                .HasForeignKey(x => x.ShiftId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Shift>(e =>
        {
            e.Property(x => x.OpeningCash).HasColumnType("TEXT");
            e.Property(x => x.CountedCash).HasColumnType("TEXT");
            e.Property(x => x.ExpectedCash).HasColumnType("TEXT");
            e.Property(x => x.Difference).HasColumnType("TEXT");
            e.Property(x => x.InitialProductCounts).HasColumnType("TEXT");
            e.Property(x => x.Notes).HasMaxLength(300);

            e.HasIndex(x => new { x.EmployeeId, x.Status });
            e.HasIndex(x => x.OpenedAt);

            e.HasOne(x => x.Employee)
                .WithMany(x => x.Shifts)
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Sale>(e =>
        {
            e.Property(x => x.Description).HasMaxLength(200).IsRequired();
            e.Property(x => x.UnitPrice).HasColumnType("TEXT");
            e.Property(x => x.Total).HasColumnType("TEXT");
            e.Property(x => x.VoidReason).HasMaxLength(200);

            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => new { x.ShiftId, x.IsVoided });
            e.HasIndex(x => x.SessionId);

            e.HasOne(x => x.Shift)
                .WithMany(x => x.Sales)
                .HasForeignKey(x => x.ShiftId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Employee)
                .WithMany()
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Session)
                .WithMany(x => x.Sales)
                .HasForeignKey(x => x.SessionId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Product)
                .WithMany()
                .HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Product>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Price).HasColumnType("TEXT");
            e.Property(x => x.Cost).HasColumnType("TEXT");
            e.Property(x => x.ImageSource).HasMaxLength(400);
            e.HasIndex(x => new { x.Category, x.SortOrder });
        });

        modelBuilder.Entity<CashMovement>(e =>
        {
            e.Property(x => x.Amount).HasColumnType("TEXT");
            e.Property(x => x.Description).HasMaxLength(200);

            e.HasOne(x => x.Shift)
                .WithMany(x => x.Movements)
                .HasForeignKey(x => x.ShiftId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasOne(x => x.Employee)
                .WithMany()
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AppSetting>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(100);
            e.Property(x => x.Value).HasMaxLength(2000);
        });

        modelBuilder.Entity<AuditEntry>(e =>
        {
            e.Property(x => x.Action).HasMaxLength(80).IsRequired();
            e.Property(x => x.Details).HasMaxLength(1000);
            e.HasIndex(x => x.At);
        });
    }
}
