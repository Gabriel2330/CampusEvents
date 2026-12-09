using CampusEvents.Models;

namespace CampusEvents.ViewModels;

public record EventDetailsViewModel(
    Event EventItem, int CurrentRegistrationCount, int RemainingCapacity, bool IsCurrentUserRegistered);
