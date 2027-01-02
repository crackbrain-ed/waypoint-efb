using WayPoint.Plugins.VPilot;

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

    [Fact]
    public void A_connect_carries_a_SELCAL_only_as_a_fourth_word()
    {
        Assert.Equal("connect 2 WPT101 XTWN", VPilotProtocol.Connect(2, "WPT101", "XTWN"));
        Assert.Null(VPilotProtocol.FromCore("connect 2 WPT101 XTWN")!.Selcal);
        var m = VPilotProtocol.FromCore(VPilotProtocol.Connect(2, "WPT101", "XTWN", "ABCD"))!;
        Assert.Equal(("WPT101", "XTWN", "ABCD"), (m.Callsign, m.Type, m.Selcal));
        foreach (var bad in new[] { "ABC", "ABCDE", "ABCT", "abcd", "" }) Assert.Null(VPilotProtocol.FromCore("connect 2 WPT101 XTWN " + bad));
    }

    [Fact]
    public void Only_wayPoint_asks_to_listen()
    {
        var m = VPilotProtocol.FromCore(VPilotProtocol.Listen())!;
        Assert.Equal(("listen", 3), (m.Kind, m.Number));
        Assert.Null(VPilotProtocol.FromPlugin(VPilotProtocol.Listen()));
    }

    [Theory]
    [InlineData("WPT101, contact me on 120.805")]
    [InlineData("100% sure? \u00e4\u00f6\u00fc \u041f\u0440\u0438 \u98de\u884c \ud83d\udeeb")]
    public void A_message_comes_back_as_it_was_sent(string text)
    {
        var line = VPilotProtocol.Private(" eddf_app ", text)!;
        Assert.Equal(2, line.Count(c => c == ' '));
        var pm = VPilotProtocol.FromPlugin(line)!;
        Assert.Equal(("pm", "EDDF_APP", (int?)null, text), (pm.Kind, pm.Callsign, pm.Frequency, pm.Text));
        var radio = VPilotProtocol.FromPlugin(VPilotProtocol.Radio("WPT101", [20805, 21500], "EDDF_APP", "wpt101 " + text)!)!;
        Assert.Equal(("radio", "EDDF_APP", (int?)20805, "wpt101 " + text), (radio.Kind, radio.Callsign, radio.Frequency, radio.Text));
        var selcal = VPilotProtocol.FromPlugin(VPilotProtocol.Selcal([], "EDDF_CTR")!)!;
        Assert.Equal(("selcal", "EDDF_CTR", (int?)null, (string?)null), (selcal.Kind, selcal.Callsign, selcal.Frequency, selcal.Text));
    }

    [Theory]
    [InlineData('A')]
    [InlineData('\u98de')]
    public void A_longer_text_is_cut_to_280_characters_and_still_fits_its_line(char c)
    {
        var line = VPilotProtocol.Private("ABCDEFGHIJKLMNOP_APP", new string(c, 400))!;
        Assert.True(line.Length <= VPilotProtocol.LongestMessage);
        Assert.Equal(new string(c, 280), VPilotProtocol.FromPlugin(line)!.Text);
        // Never through the middle of a character of two halves.
        Assert.Equal(new string('A', 279), VPilotProtocol.FromPlugin(VPilotProtocol.Private("EDDF_APP", new string('A', 279) + "\ud83d\udeeb")!)!.Text);
    }

    [Fact]
    public void Line_breaks_and_what_XML_can_not_hold_arrive_as_spaces() =>
        Assert.Equal("a b c d", VPilotProtocol.FromPlugin(VPilotProtocol.Private("EDDF_APP", "a\nb\u0001c\uffffd")!)!.Text);

    [Theory]
    [InlineData("EDDF_DEL", true)]
    [InlineData("EDDF_GND", true)]
    [InlineData("EDDF_TWR", true)]
    [InlineData("EDDF_N_APP", true)]
    [InlineData("EDDF_DEP", true)]
    [InlineData("EDGG_CTR", true)]
    [InlineData("XAMP_FSS", true)]
    [InlineData("XAMP_SUP", true)]
    [InlineData("WPT102", false)]
    [InlineData("EDDF_OBS", false)]
    [InlineData("EDDF_ATIS", false)]
    [InlineData("SERVER", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_a_station_s_messages_leave_vPilot(string? from, bool passes)
    {
        Assert.Equal(passes, VPilotProtocol.Private(from, "Hello") is not null);
        Assert.Equal(passes, VPilotProtocol.Radio("WPT101", [20805], from, "WPT101 hello") is not null);
    }

    [Theory]
    [InlineData("WPT102", true)]
    [InlineData(" wpt102 ", true)]
    [InlineData("XXABC", true)]
    [InlineData("X-ABCD", true)]
    [InlineData("XAMP_OBS", true)]
    [InlineData("XTWN_TWR", false)]
    [InlineData("SERVER", false)]
    [InlineData("VATSIM", false)]
    [InlineData("WPT 102", false)]
    [InlineData("<B>102", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Another_pilot_s_message_has_a_line_of_its_own_and_no_server_s_or_station_s_has_it(string? from, bool passes)
    {
        var line = VPilotProtocol.Pilot(from, "Hello <b>there</b>");
        Assert.Equal(passes, line is not null);
        if (!passes) return;
        var m = VPilotProtocol.FromPlugin(line!)!;
        Assert.Equal(("pilot", from!.Trim().ToUpperInvariant(), "Hello <b>there</b>"), (m.Kind, m.Callsign, m.Text));
    }

    [Theory]
    [InlineData("WPT101, turn left", true)]
    [InlineData("Turn left,wpt101.", true)]
    [InlineData("WPT1012 turn left", false)]
    [InlineData("XWPT101 turn left", false)]
    [InlineData("Good evening", false)]
    [InlineData("", false)]
    public void A_text_on_frequency_passes_only_with_the_callsign_as_a_whole_word(string text, bool passes)
    {
        Assert.Equal(passes, VPilotProtocol.Radio("WPT101", [20805], "EDDF_TWR", text) is not null);
        Assert.Null(VPilotProtocol.Radio(null, [20805], "EDDF_TWR", text));
    }

    [Theory]
    [InlineData("pm WPT102 Hello")]
    [InlineData("pm EDDF_APP ")]
    [InlineData("pm EDDF_APP Hello there")]
    [InlineData("pm EDDF_APP %")]
    [InlineData("pm EDDF_APP %4")]
    [InlineData("pm EDDF_APP %ZZ")]
    [InlineData("pilot EDDF_APP Hello")]
    [InlineData("pilot SERVER Hello")]
    [InlineData("radio EDDF_APP 120.805 Hello")]
    [InlineData("radio EDDF_APP Hello")]
    [InlineData("selcal EDDF_CTR")]
    public void A_message_line_not_as_the_plugin_writes_it_is_malformed(string line) => Assert.Null(VPilotProtocol.FromPlugin(line));
}
