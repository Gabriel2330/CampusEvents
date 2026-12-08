using CampusEvents.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Event> Events => Set<Event>();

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
            category.Property(x => x.Name).IsRequired();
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
    }
}
