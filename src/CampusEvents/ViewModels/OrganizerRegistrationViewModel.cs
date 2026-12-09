namespace CampusEvents.ViewModels;

public record OrganizerRegistrationViewModel(
    int EventId, string EventTitle, int Capacity, IReadOnlyList<OrganizerRegistrationParticipantViewModel> Participants)
{
    public int CurrentRegistrationCount => Participants.Count;
    public int RemainingCapacity => Math.Max(0, Capacity - CurrentRegistrationCount);
}
