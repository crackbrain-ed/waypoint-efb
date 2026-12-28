namespace WayPoint.Tests;

/// <summary>K1.1, the airline flight off the network and the flight without a plan.</summary>
public sealed class PinnedFlightOfflineTests
{
    [Theory]
    [MemberData(nameof(PinnedFlightTests.Lane), 1, MemberType = typeof(PinnedFlightTests))]
    public async Task The_example_flight_says_what_it_said(string scenario)
    {
        await using var run = await PinnedRun.Start(PinnedRun.Everything);
        await PinnedFlightTests.Pinned(run, scenario);
    }
}

/// <summary>K1.1, the scenarios no other class names.</summary>
public sealed class PinnedFlightSimBriefTests
{
    [Theory]
    [MemberData(nameof(PinnedFlightTests.Lane), 2, MemberType = typeof(PinnedFlightTests))]
    public async Task The_example_flight_says_what_it_said(string scenario)
    {
        await using var run = await PinnedRun.Start(PinnedRun.Everything);
        await PinnedFlightTests.Pinned(run, scenario);
    }
}
