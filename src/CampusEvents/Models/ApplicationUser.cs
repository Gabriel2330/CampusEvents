using Microsoft.AspNetCore.Identity;

namespace CampusEvents.Models;

public class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = string.Empty;
    public ICollection<Event> OrganizedEvents { get; } = new List<Event>();
    public ICollection<Registration> Registrations { get; } = new List<Registration>();
}
