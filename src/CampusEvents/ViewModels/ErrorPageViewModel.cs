namespace CampusEvents.ViewModels;

public class ErrorPageViewModel
{
    public required string Message { get; init; }
    public string ReturnController { get; init; } = "Events";
    public string ReturnAction { get; init; } = "Index";
    public string ReturnLabel { get; init; } = "Return to Events";
}
