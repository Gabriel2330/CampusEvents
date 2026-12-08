using CampusEvents.Models;

namespace CampusEvents.ViewModels;

public class EventSearchViewModel
{
    public IReadOnlyList<Event> Events { get; init; } = [];
    public IReadOnlyList<Category> Categories { get; init; } = [];
    public string? Search { get; init; }
    public int? CategoryId { get; init; }
    public int PageSize { get; init; }
    public IReadOnlyList<int> AllowedPageSizes { get; init; } = [];
    public int TotalResults { get; init; }
    public int CurrentPage { get; init; }
    public int TotalPages { get; init; }
    public int FirstResult { get; init; }
    public int LastResult { get; init; }
}
