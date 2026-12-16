using Checkout.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Checkout.Data;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<TicketType> TicketTypes => Set<TicketType>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<EventStaff> EventStaff => Set<EventStaff>();
    public DbSet<EventComment> EventComments => Set<EventComment>();
    public DbSet<EventLike> EventLikes => Set<EventLike>();
    public DbSet<OrganizerFollow> OrganizerFollows => Set<OrganizerFollow>();
    public DbSet<WaitingList> WaitingLists => Set<WaitingList>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        });

        b.Entity<Category>(e =>
        {
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100);
        });

        b.Entity<Event>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.Status, x.StartTime });
        });

        b.Entity<TicketType>(e =>
        {
            e.Property(x => x.Price).HasPrecision(18, 0);
            e.ToTable(t => t.HasCheckConstraint("CK_TicketTypes_Stock",
                "[AvailableQuantity] >= 0 AND [AvailableQuantity] <= [TotalQuantity]"));
        });

        b.Entity<Order>(e =>
        {
            e.Property(x => x.TotalAmount).HasPrecision(18, 0);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.OrderCode).IsUnique();
            e.HasIndex(x => x.BuyerId).IsUnique().HasFilter("[Status] = 'PendingPayment'");
            e.HasIndex(x => new { x.Status, x.ExpiresAt });
            e.HasIndex(x => x.EventId);
        });

        b.Entity<OrderItem>(e => e.Property(x => x.UnitPrice).HasPrecision(18, 0));

        b.Entity<Ticket>(e =>
        {
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.TicketCode).IsUnique();
            e.HasIndex(x => x.OrderId);
        });

        b.Entity<EventStaff>(e => e.HasKey(x => new { x.EventId, x.StaffId }));

        b.Entity<EventLike>(e => e.HasKey(x => new { x.UserId, x.EventId }));

        b.Entity<OrganizerFollow>(e =>
        {
            e.HasKey(x => new { x.FollowerId, x.OrganizerId });
            e.HasOne(x => x.Follower).WithMany().HasForeignKey(x => x.FollowerId);
            e.HasOne(x => x.Organizer).WithMany().HasForeignKey(x => x.OrganizerId);
            e.ToTable(t => t.HasCheckConstraint("CK_OrganizerFollows_NotSelf", "[FollowerId] <> [OrganizerId]"));
        });

        b.Entity<WaitingList>(e => e.HasIndex(x => new { x.TicketTypeId, x.UserId }).IsUnique());

        b.Entity<EventComment>(e => e.HasIndex(x => x.EventId));

        b.Entity<PaymentTransaction>(e =>
        {
            e.Property(x => x.Amount).HasPrecision(18, 0);
            e.Property(x => x.Provider).HasMaxLength(30);
            e.Property(x => x.TxnRef).HasMaxLength(100);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => new { x.Provider, x.TxnRef, x.Type }).IsUnique();
            e.HasIndex(x => x.OrderId);
        });

        // Restrict mọi khóa ngoại để tránh lỗi multiple cascade paths
        foreach (var fk in b.Model.GetEntityTypes().SelectMany(t => t.GetForeignKeys()))
            fk.DeleteBehavior = DeleteBehavior.Restrict;
    }
}