using WayPoint.Core.NetworkClient;
using WayPoint.Core.Notifications;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>Other pilots' private messages, by the session.</summary>
public sealed partial class PlanSessionTests
{
    private bool Writes(string from, string text, MessageKind kind = MessageKind.Pilot) => _session.MessageArrived(new(kind, from, null, text), At(_t));

    private List<FlightAlert> Written() => [.. (Flight(_t).Alerts ?? []).Where(a => a.Kind == ToastKind.PilotMessage)];

    /// <summary>So many seconds at the stand, or wherever the aircraft is, with the client's turn in each.</summary>
    private void Passes(int seconds)
    {
        for (var i = 0; i < seconds; i++)
        {
            _t++;
            VPilot(Connected);
        }
    }

    [Fact]
    public void Another_pilot_s_message_is_told_with_its_callsign_and_is_no_call_of_ATC()
    {
        Online();
        Assert.True(Writes("WPT102", "hello"));
        var told = Assert.Single(Written());
        Assert.Equal(("WPT102", "hello", false), (told.Title, told.Body, told.Loud));
        Assert.Null(Flight(_t).Messages);
        // Who has a station's name is one, as the network says.
        Assert.True(Writes("XTWN_TWR", "hello", MessageKind.Private));
        Assert.Equal("XTWN_TWR is calling you", Flight(_t).Alerts!.Single(a => a.Kind == ToastKind.AtcMessage).Title);
        Passes(601);
        Assert.Empty(Written());
    }

    [Theory]
    [InlineData("a\u202e\u200bb\u2028c\td", "ab c d")]
    [InlineData("<script>x</script> https://example.com", "<script>x</script> https://example.com")]
    [InlineData(" \u200b\u0001 ", null)]
    public void Another_pilot_s_words_stand_on_one_line_and_turn_no_writing_round(string text, string? told)
    {
        Online();
        Assert.Equal(told is not null, Writes("WPT102", text));
        Assert.Equal(told, Written().SingleOrDefault()?.Body);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void In_the_silence_pilots_wait_and_each_is_told_after_it_with_its_time(bool emergency)
    {
        var id = Online();
        VPilot(Connected);
        Taxi();
        Climb();
        if (emergency)
        {
            Go(150, t => Air(8000, t));
            Assert.Equal(CommandResult.Ok, _session.Emergency(id, true, At(_t)));
        }
        Assert.True(Flight(_t).Quiet);
        var at = At(_t).UtcDateTime;
        foreach (var (from, text) in new[] { ("WPT102", "first"), ("WPT103", "other"), ("WPT102", "newest") }) Assert.True(Writes(from, text));
        Assert.True(Writes("EDDF_APP", "call me", MessageKind.Private));
        VPilot(Connected);
        Assert.Equal(ToastKind.AtcMessage, Assert.Single(Flight(_t).Alerts!).Kind);
        if (emergency) _session.Emergency(id, false, At(_t));
        HashSet<(string, string)> told = [];
        for (var i = 0; i < 400; i++)
        {
            Go(1, t => Air(8000, t));
            VPilot(Connected);
            var now = Written();
            if (Flight(_t).Quiet) Assert.Empty(now);
            told.UnionWith(now.Select(a => (a.Title, a.Body)));
        }
        Assert.Equal([($"WPT102 at {at:HH:mm}Z", "newest"), ($"WPT103 at {at:HH:mm}Z", "other")], told.Order());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(50)]
    public void A_flood_is_at_most_ten_notifications_in_ten_minutes_and_the_newest_text_comes(int pilots)
    {
        Online();
        var (rules, shown) = (new ToastRules(), new List<Toast>());
        void Look() => shown.AddRange(rules.Look(_session.Snapshot(At(_t)), new(), inFront: false).OfType<ToastChange.Show>().Select(c => c.Toast).Where(t => t.Kind == ToastKind.PilotMessage));
        Look();
        for (var i = 0; i < 600; i++)
        {
            Writes($"WPT{100 + i % pilots}", $"text {i}");
            Look();
            Assert.Equal(Written().Count, Written().Select(a => a.Title[..6]).Distinct().Count());
            Passes(1);
        }
        Assert.Equal(10, shown.Count);
        if (pilots > 1) return;
        Passes(60);
        Look();
        Assert.Equal("text 599", shown[^1].Body);
    }

    [Fact]
    public void Two_texts_of_one_pilot_within_a_minute_are_two_notifications_a_minute_apart()
    {
        Online();
        Writes("WPT102", "first");
        Passes(30);
        Writes("WPT102", "newest");
        Passes(29);
        Assert.Equal("first", Assert.Single(Written()).Body);
        Passes(1);
        Assert.Equal("newest", Assert.Single(Written()).Body);
    }

    [Fact]
    public void Locked_they_are_counted_without_words_and_after_the_unlock_each_is_told_the_oldest_first()
    {
        var id = Online();
        int Waiting() => WayPoint.Core.Lock.OpenAsks.Messages(_session.Snapshot(At(_t)));
        Writes("WPT101", "read");
        Passes(20);
        _session.Locked = () => true;
        Assert.Equal(0, Waiting());
        var at = At(_t).UtcDateTime;
        for (var i = 2; i <= 12; i++)
        {
            Writes($"WPT{100 + i}", $"text {i}");
            Passes(20);
        }
        Passes(700);
        Writes("WPT105", "newest");
        Passes(1);
        Assert.Equal(10, Waiting());
        Assert.All(Written(), a => Assert.Equal(("", ""), (a.Title, a.Body)));
        _session.Locked = () => false;
        List<(int At, string Title, string Body)> told = [];
        for (var i = 0; i < 300; i++)
        {
            Passes(1);
            foreach (var a in Written().Where(a => a.Body.Length > 0 && !told.Exists(t => t.Title == a.Title))) told.Add((i, a.Title, a.Body));
            // What is not told yet stays through "Clear", which takes the others.
            if (i == 30) Assert.Equal((CommandResult.Ok, 0), (_session.ClearMessages(id), Written().Count));
        }
        string Came(int i) => $"WPT{100 + i} at {at.AddSeconds((i - 2) * 20):HH:mm}Z";
        Assert.Equal([.. new[] { 3, 4, 6, 7, 8, 9, 10, 11, 12 }.Select((n, i) => (i * 20, Came(n), $"text {n}")), (180, told[^1].Title, "newest")], told);
        Assert.StartsWith("WPT105 at ", told[^1].Title);
        Assert.Equal(0, Waiting());
    }

    [Fact]
    public void With_another_flight_the_texts_are_gone()
    {
        var id = Online();
        _session.Locked = () => true;
        Writes("WPT102", "counted");
        Writes("WPT103", "waits");
        Assert.Equal(CommandResult.Ok, _session.End(id, At(_t)));
        Assert.Equal(CommandResult.Ok, _session.Start(OnVatsim, At(_t)));
        _session.Locked = () => false;
        Assert.True(Writes("WPT104", "now"));
        Passes(120);
        Assert.Equal("now", Assert.Single(Written()).Body);
    }

    [Fact]
    public void Switched_off_nothing_is_told_and_nothing_is_kept()
    {
        Online();
        Assert.True(Writes("WPT102", "shown"));
        Assert.True(Writes("WPT103", "waits"));
        var on = _setup;
        _setup = _setup with { Notifications = new NotificationSettings(PilotMessages: false) };
        Passes(1);
        Assert.Empty(Written());
        Assert.False(Writes("WPT104", "hello"));
        _setup = on;
        Passes(120);
        Assert.Empty(Written());
    }
}
