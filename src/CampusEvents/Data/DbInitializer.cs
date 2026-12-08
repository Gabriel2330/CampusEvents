using CampusEvents.Models;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Data;

public static class DbInitializer
{
    internal const string OrganizerId = "seed-organizer-001";
    internal const string OrganizerDisplayName = "Campus Events Office";

    public static async Task SeedAsync(ApplicationDbContext db, TimeProvider timeProvider)
    {
        const string organizerId = OrganizerId;
        var now = timeProvider.GetLocalNow().DateTime;

        await using var transaction = await db.Database.BeginTransactionAsync();

        await AcquireSeedLockAsync(db);

        var organizer = await db.Users.FindAsync(organizerId);
        if (organizer is null)
        {
            organizer = new ApplicationUser { Id = organizerId, DisplayName = OrganizerDisplayName };
            db.Users.Add(organizer);
        }

        var categories = new Dictionary<string, Category>();
        foreach (var name in new[] { "Academic", "Social", "Career" })
        {
            var category = await db.Categories.OrderBy(x => x.Id).FirstOrDefaultAsync(x => x.Name == name);
            if (category is null)
            {
                category = new Category { Name = name };
                db.Categories.Add(category);
            }

            categories.Add(name, category);
        }

        var examples = new (string Title, EventStatus Status, int Days, int Hour, int DurationHours,
            int Capacity, string Category, string Location, string Description)[]
        {
            ("Library Research Night", EventStatus.Published, 30, 18, 2, 60, "Academic",
                "Campus Library", "An evening of library research and study."),
            ("Career Networking Lunch", EventStatus.Published, 50, 12, 2, 120, "Career",
                "Student Center", "A lunch for students to meet career professionals."),
            ("Study Skills Workshop", EventStatus.Published, 60, 16, 1, 40, "Academic",
                "Campus Library", "Practice time management, active recall, and planning a study schedule."),
            ("Welcome Mixer Planning Draft", EventStatus.Draft, 70, 15, 2, 80, "Social",
                "Student Center", "A planning draft for the campus welcome mixer."),
            ("Outdoor Movie Night", EventStatus.Cancelled, 90, 20, 3, 200, "Social",
                "Campus Lawn", "An outdoor film screening."),
            ("Alumni Panel Archive", EventStatus.Published, -10, 13, 2, 100, "Career",
                "Campus Auditorium", "An alumni panel on career paths.")
        };

        foreach (var example in examples)
        {
            if (await db.Events.AnyAsync(x => x.OrganizerId == organizerId && x.Title == example.Title))
            {
                continue;
            }

            var start = now.Date.AddDays(example.Days).AddHours(example.Hour);
            db.Events.Add(new Event
            {
                Title = example.Title,
                Description = example.Description,
                Location = example.Location,
                StartDateTime = start,
                EndDateTime = start.AddHours(example.DurationHours),
                Capacity = example.Capacity,
                Status = example.Status,
                CreatedAt = now,
                Category = categories[example.Category],
                Organizer = organizer
            });
        }

        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    internal static Task AcquireSeedLockAsync(ApplicationDbContext db) => db.Database.ExecuteSqlRawAsync("""
        DECLARE @result int;
        EXEC @result = sys.sp_getapplock
            @Resource = N'CampusEvents.DevelopmentSeed',
            @LockMode = 'Exclusive',
            @LockOwner = 'Transaction';
        IF @result < 0
            THROW 50000, 'Could not acquire the CampusEvents seed lock.', 1;
        """);
}
