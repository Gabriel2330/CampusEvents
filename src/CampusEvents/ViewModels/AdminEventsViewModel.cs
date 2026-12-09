using CampusEvents.Models;

namespace CampusEvents.ViewModels;

public record AdminEventsViewModel(
    IReadOnlyList<AdminEventRow> Events,
    int TotalCount,
    int CurrentPage,
    int PageSize,
    int TotalPages,
    IReadOnlyList<int> PageSizeOptions);

public record AdminEventRow(
    int Id, string Title, string OrganizerName, string CategoryName, EventStatus Status,
    string Location, DateTime StartDateTime, int CurrentRegistrationCount);
