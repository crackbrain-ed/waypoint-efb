using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Tests.Plugins;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>What the flight's network says of itself decides whether the pilot may step away, and its client is the only one asked.</summary>
public sealed partial class PlanSessionTests
{
    private void WithNetwork(StepAway? stepAway, params string[] clients)
    {
        var made = TestPlugin.Started([new MadeNetwork("vatsim", stepAway, clients), new WayPoint.Plugins.VPilot.VPilotPlugin()]).Registry;
        _session = New(_store, plugins: made);
    }

    [Fact]
    public void A_network_that_does_not_allow_leaving_offers_no_step_away_and_nothing_is_sent()
    {
        WithNetwork(null, "vpilot");
        Cruise();
        Assert.False(Flight(_t).CanStepAway);
        Assert.Equal(CommandResult.AwayOver, Press(AwayPress.Leave));
        Second(3);
        Assert.Null(Step);
        Assert.Empty(_asked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_a_client_the_network_names_is_connected(bool named)
    {
        WithNetwork(new(null), named ? ["vpilot"] : []);
        var id = Online();
        _setup = _setup with { ConnectForMe = true };
        Assert.Equal(named, _session.RolesOf(id) is not null);
        Assert.Null(_session.RolesOf("another flight"));
    }

    [Fact]
    public void A_message_from_nobody_who_controls_is_not_shown()
    {
        Online();
        Assert.False(_session.MessageArrived(Hello with { From = "EDDF_ATIS" }, At(_t)));
        Assert.False(_session.MessageArrived(Hello with { From = "WPT102" }, At(_t)));
        Assert.True(_session.MessageArrived(Hello, At(_t)));
        Assert.True(_session.MessageArrived(Hello with { From = "XAMPLE_SUP" }, At(_t)));
    }
}
