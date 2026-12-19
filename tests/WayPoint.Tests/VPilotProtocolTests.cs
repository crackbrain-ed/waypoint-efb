using WayPoint.Core.VPilot;

namespace WayPoint.Tests;

public sealed class VPilotProtocolTests
{
    [Theory]
    [InlineData("hello 1", "hello", 1, null, null, null)]
    [InlineData("connected XAMPLE1 XTWN", "connected", 0, "XAMPLE1", "XTWN", null)]
    [InlineData("connected XAMPLE1 -", "connected", 0, "XAMPLE1", null, null)]
    [InlineData("disconnected", "disconnected", 0, null, null, null)]
    [InlineData("taken 3", "taken", 3, null, null, null)]
    [InlineData("refused 4 simNotReady", "refused", 4, null, null, "simNotReady")]
    public void A_plugin_line_is_read(string line, string kind, int number, string? callsign, string? type, string? why)
    {
        var m = VPilotProtocol.FromPlugin(line)!;
        Assert.Equal((kind, number, callsign, type, why), (m.Kind, m.Number, m.Callsign, m.Type, m.Why));
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("hello 0")]
    [InlineData("hello one")]
    [InlineData("connected X XTWN")]
    [InlineData("connected xample1 XTWN")]
    [InlineData("connected XAMPLE1 TOOLONG")]
    [InlineData("connected XAMPLE1")]
    [InlineData("disconnected now")]
    [InlineData("taken -1")]
    [InlineData("refused 1 because")]
    [InlineData("connect 1 XAMPLE1 XTWN")]
    [InlineData("connected XAMPLE1 XTWN\n")]
    public void Anything_else_from_the_plugin_is_malformed(string line) => Assert.Null(VPilotProtocol.FromPlugin(line));

    [Fact]
    public void Commands_are_read_back_as_written_and_only_whole()
    {
        var m = VPilotProtocol.FromCore(VPilotProtocol.Connect(2, "XAMPLE1", "XTWN"))!;
        Assert.Equal(("connect", 2, "XAMPLE1", "XTWN"), (m.Kind, m.Number, m.Callsign, m.Type));
        Assert.Equal("disconnect", VPilotProtocol.FromCore(VPilotProtocol.Disconnect(3))!.Kind);
        Assert.Null(VPilotProtocol.FromCore("connect 1 XAMPLE1"));
        Assert.Null(VPilotProtocol.FromCore("connect 1 XAMPLE1 -"));
        Assert.Null(VPilotProtocol.FromCore("taken 1"));
        Assert.Null(VPilotProtocol.FromCore("disconnect " + new string('1', 200)));
    }
}
