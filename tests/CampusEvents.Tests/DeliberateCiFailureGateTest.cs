namespace CampusEvents.Tests;

public sealed class DeliberateCiFailureGateTest
{
    [Fact]
    public void DeliberateFailure_ProvesReleasePublicationIsGated()
    {
        Assert.True(false, "Deliberate CI failure-gate exercise; remove after capturing TRX evidence.");
    }
}
