using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

internal sealed class StartupHook
{
    public static void Initialize() => DiagnosticListener.AllListeners.Subscribe(new HostListener());

    private sealed class HostListener : IObserver<DiagnosticListener>
    {
        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == "Microsoft.Extensions.Hosting")
                listener.Subscribe(new ClockInjector());
        }
        public void OnCompleted() { }
        public void OnError(Exception error) { }
    }

    private sealed class ClockInjector : IObserver<KeyValuePair<string, object?>>
    {
        public void OnNext(KeyValuePair<string, object?> notification)
        {
            if (notification is { Key: "HostBuilding", Value: IHostBuilder builder })
                builder.ConfigureServices(services => services.AddSingleton<TimeProvider>(new EdgeClock()));
        }
        public void OnCompleted() { }
        public void OnError(Exception error) { }
    }

    private sealed class EdgeClock : TimeProvider
    {
        private readonly DateTimeOffset fixedNow = DateTimeOffset.Parse(
            Environment.GetEnvironmentVariable("LESSON08_FIXED_CLOCK")!, CultureInfo.InvariantCulture);
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.CreateCustomTimeZone("Fixture UTC-04", TimeSpan.FromHours(-4), "UTC-04", "UTC-04");
        public override DateTimeOffset GetUtcNow() => fixedNow.ToUniversalTime();
    }
}