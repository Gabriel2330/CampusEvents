using CampusEvents.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public const string CategoryNameCollation = "SQL_Latin1_General_CP1_CI_AS";

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Registration> Registrations => Set<Registration>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ApplicationUser>(user =>
        {
            user.ToTable("AspNetUsers");
            user.Property(x => x.Id).HasMaxLength(450);
            user.Property(x => x.DisplayName).IsRequired();
        });

        modelBuilder.Entity<Category>(category =>
        {
            category.Property(x => x.Name).IsRequired().HasMaxLength(100).UseCollation(CategoryNameCollation);
            category.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<Event>(campusEvent =>
        {
            campusEvent.ToTable("Events", table =>
            {
                table.HasCheckConstraint("CK_Events_StartBeforeEnd", "[StartDateTime] < [EndDateTime]");
                table.HasCheckConstraint("CK_Events_CapacityPositive", "[Capacity] > 0");
            });

            campusEvent.Property(x => x.Title).IsRequired();
            campusEvent.Property(x => x.Description).IsRequired();
            campusEvent.Property(x => x.Location).IsRequired();
            campusEvent.Property(x => x.OrganizerId).HasMaxLength(450).IsRequired();

            campusEvent.HasOne(x => x.Category)
                .WithMany(x => x.Events)
                .HasForeignKey(x => x.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            campusEvent.HasOne(x => x.Organizer)
                .WithMany(x => x.OrganizedEvents)
                .HasForeignKey(x => x.OrganizerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Registration>(registration =>
        {
            registration.HasOne(row => row.Event).WithMany(item => item.Registrations)
                .HasForeignKey(row => row.EventId).OnDelete(DeleteBehavior.Restrict);
            registration.HasOne(row => row.User).WithMany(user => user.Registrations)
                .HasForeignKey(row => row.UserId).OnDelete(DeleteBehavior.Restrict);
            registration.HasIndex(row => row.EventId);
            registration.HasIndex(row => new { row.UserId, row.EventId }).IsUnique();
        });
    }
}
