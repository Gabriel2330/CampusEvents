namespace CampusEvents.Services;

internal sealed class SchedulingTimeProvider(TimeProvider clock, TimeZoneInfo zone) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => clock.GetUtcNow();
    public override TimeZoneInfo LocalTimeZone => zone;
}
