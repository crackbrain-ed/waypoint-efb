using WayPoint.Core.Network;
using WayPoint.Core.NetworkClient;

namespace WayPoint.Tests;

public sealed class VPilotHandlingTests
{
    private static readonly VPilotState Off = new VPilotState.Disconnected();
    private static readonly VPilotState On = new VPilotState.Connected("XAMPLE1", "XTWN");

    private static VPilotFacts Ready() => new(true, Off, true, "XAMPLE1", "XTWN", false, true, true, true, true, false, false, true, false);

    private static VPilotFacts Parked() => Ready() with { Link = On, BeforeOffBlocks = false, OnStand = true, ParkedEnginesOff = true };

    private TimeSpan _at;
    private readonly VPilotHandling _handling = new("f", false, false, Support.Client);

    private VPilotCommand? Look(VPilotFacts facts, double after = 1)
    {
        _at += TimeSpan.FromSeconds(after);
        return _handling.Step(facts, _at);
    }

    /// <summary>One look to begin the countdown, then one a second until it gives its command.</summary>
    private VPilotCommand? Count(VPilotFacts facts, int looks = 11)
    {
        VPilotCommand? given = null;
        for (var i = 0; i < looks; i++) given ??= Look(facts);
        return given;
    }

    [Fact]
    public void Connect_is_one_command_at_the_end_of_ten_seconds()
    {
        Assert.Null(Count(Ready(), 10));
        Assert.Equal(new VPilotCountdown(true, 1, 1, "XAMPLE1"), _handling.Counting);
        Assert.Equal(new VPilotCommand(true, "XAMPLE1", "XTWN"), Look(Ready()));
        Assert.Null(_handling.Counting);
        Assert.True(_handling.ConnectUsed);
        Assert.Null(Count(Ready(), 60));
    }

    [Fact]
    public void A_long_gap_between_looks_adds_two_seconds_at_most()
    {
        Look(Ready());
        Assert.Null(Look(Ready(), 60));
        Assert.Equal(8, _handling.Counting!.SecondsLeft);
    }

    [Theory]
    [InlineData("stopped")]
    [InlineData("off")]
    [InlineData("other")]
    [InlineData("gone")]
    public void The_countdown_says_that_it_disconnects_and_only_while_it_will(string end)
    {
        Look(Parked());
        Assert.Equal("wayPoint disconnects you from VATSIM. Press Stop to stay online.", _handling.Words.Disconnect);
        if (end == "stopped") Assert.True(_handling.Stop(_handling.Counting!.Round));
        Look(end switch
        {
            "off" => Parked() with { Link = Off },
            "other" => Parked() with { Link = new VPilotState.Connected("OTHER1", "XTWN") },
            "gone" => Parked() with { Link = new VPilotState.None() },
            _ => Parked(),
        });
        Assert.DoesNotContain("disconnects you", _handling.Words.Disconnect ?? "");
    }

    public static TheoryData<string> Missing() => new()
    {
        "switch", "plugin", "old", "connectedOther", "filing", "callsign", "type", "online", "sim", "airport", "air", "offBlocks",
        "screen", "skipped",
    };

    private static VPilotFacts Without(string what) => what switch
    {
        "switch" => Ready() with { On = false },
        "plugin" => Ready() with { Link = new VPilotState.None() },
        "old" => Ready() with { Link = new VPilotState.Old() },
        "connectedOther" => Ready() with { Link = new VPilotState.Connected("OTHER1", "XTWN") },
        "filing" => Ready() with { FilingAgrees = false },
        "callsign" => Ready() with { Callsign = null },
        "type" => Ready() with { Type = null },
        "online" => Ready() with { OnlineInFeed = true },
        "sim" => Ready() with { SimRunning = false },
        "airport" => Ready() with { AtOrigin = false },
        "air" => Ready() with { OnGround = false },
        "offBlocks" => Ready() with { BeforeOffBlocks = false },
        "screen" => Ready() with { ScreenSeen = false },
        _ => Ready() with { ConnectSkipped = true },
    };

    [Theory]
    [MemberData(nameof(Missing))]
    public void Without_any_one_condition_nothing_counts_and_losing_it_withdraws_the_countdown(string what)
    {
        Assert.Null(Count(Without(what), 30));
        Assert.Null(_handling.Counting);
        Count(Ready(), 5);
        Assert.Null(Look(Without(what)));
        Assert.Null(_handling.Counting);
        // Only a sim that is gone comes back without the pilot, whatever the line says.
        Assert.Equal(what == "sim", _handling.Words.ConnectWorks);
        // It starts again in full.
        Look(Ready());
        Assert.Equal((2, 10), (_handling.Counting!.Round, _handling.Counting.SecondsLeft));
    }

    [Fact]
    public void Stop_is_final_and_only_for_the_countdown_shown()
    {
        Count(Ready(), 3);
        Assert.False(_handling.Stop(7));
        Assert.True(_handling.Stop(1));
        Assert.False(_handling.Stop(1));
        Assert.Null(Count(Ready(), 60));
        Assert.Null(_handling.Counting);
        Assert.Equal("Stopped. Connect in vPilot with this callsign and type.", _handling.Words.Connect);
    }

    [Theory]
    [InlineData(VPilotAnswer.AlreadyConnected, "vPilot says it is already connected: look in vPilot.")]
    [InlineData(VPilotAnswer.Failed, "vPilot did not connect. Connect there, or press Try again.")]
    [InlineData(VPilotAnswer.NoAnswer, "vPilot didn't answer. If it isn't connected, connect there.")]
    public void A_refusal_or_silence_is_said_and_nothing_is_tried_again(VPilotAnswer answer, string said)
    {
        Count(Ready());
        _handling.Answered(true, answer);
        Assert.Null(Count(Ready(), 60));
        Assert.Equal(said, _handling.Words.Connect);
    }

    [Fact]
    public void After_an_away_a_refused_connect_is_said_as_the_ask_says_it() =>
        Assert.Equal("vPilot did not connect. Connect there.", Support.Client.AnswerLine(VPilotAnswer.Failed));

    [Theory]
    [InlineData(true, "wayPoint can't save the flight, so it did not connect. Connect in vPilot.")]
    [InlineData(false, "wayPoint can't save the flight, so it did not disconnect. Disconnect in vPilot.")]
    public void A_command_that_could_not_be_saved_is_not_said_to_have_failed_in_vPilot(bool connect, string said)
    {
        var facts = connect ? Ready() : Parked();
        Assert.NotNull(Count(facts));
        _handling.NotRecorded(connect);
        Look(facts);
        Assert.Equal(said, connect ? _handling.Words.Connect : _handling.Words.Disconnect);
    }

    [Fact]
    public void A_callsign_another_pilot_has_holds_the_countdown_until_it_is_free()
    {
        var taken = Ready() with { Use = CallsignUse.Taken };
        Assert.Null(Count(taken, 30));
        Assert.Null(_handling.Counting);
        Assert.True(_handling.Held);
        Look(taken with { Link = new VPilotState.None() });
        Assert.False(_handling.Held);
        Look(Ready());
        Assert.False(_handling.Held);
        Assert.NotNull(_handling.Counting);
        // Taken again while it counts: it is withdrawn, and starts in full.
        Look(taken);
        Assert.Null(_handling.Counting);
        Assert.Equal(new VPilotCommand(true, "XAMPLE1", "XTWN"), Count(Ready()));
    }

    [Fact]
    public void Connect_anyway_counts_down_once_whatever_the_feed_says()
    {
        Assert.False(_handling.ConnectAnyway());
        var taken = Ready() with { Use = CallsignUse.Taken };
        Look(taken);
        Assert.True(_handling.ConnectAnyway());
        Assert.False(_handling.Held);
        Assert.NotNull(Count(taken));
        _handling.Answered(true, VPilotAnswer.Failed);
        Assert.Null(Count(taken, 60));
        Assert.False(_handling.ConnectAnyway());
        Assert.Equal("vPilot did not connect. Connect there, or press Try again.", _handling.Words.Connect);
    }

    [Fact]
    public void A_callsign_that_cannot_be_told_is_said_and_holds_nothing()
    {
        Look(Ready() with { Use = CallsignUse.CantTell });
        Assert.Equal("Not known if XAMPLE1 is free. Press Stop to connect yourself.", _handling.Words.Connect);
        Assert.NotNull(Count(Ready() with { Use = CallsignUse.CantTell }));
    }

    [Fact]
    public void Each_wait_has_its_end()
    {
        Count(Ready());
        _handling.Answered(true, VPilotAnswer.Taken);
        Look(Ready(), 29);
        Assert.Equal("wayPoint asked vPilot to connect.", _handling.Words.Connect);
        Look(Ready(), 2);
        Assert.Contains("Not known if vPilot connected", _handling.Words.Connect);
        // A late event still counts, and then the feed has three minutes.
        Look(Ready() with { Link = On });
        Assert.Contains("waiting for VATSIM", _handling.Words.Connect);
        Look(Ready() with { Link = On }, 180);
        Assert.Equal("Not known if you are on VATSIM: look in vPilot.", _handling.Words.Connect);
    }

    [Theory]
    [InlineData("XAMPLE1", "XTWN", null)]
    [InlineData("XAMPLE1", null, "as an observer")]
    [InlineData("OTHER1", "XTWN", "connected as OTHER1, not XAMPLE1")]
    public void A_connection_the_pilot_made_starts_no_countdown(string callsign, string? type, string? said)
    {
        Assert.Null(Count(Ready() with { Link = new VPilotState.Connected(callsign, type) }));
        Assert.Null(_handling.Counting);
        if (said is null) Assert.Null(_handling.Words.Connect);
        else Assert.Contains(said, _handling.Words.Connect);
    }

    [Theory]
    [InlineData("none", "isn't in vPilot")]
    [InlineData("old", "older wayPoint plugin")]
    public void A_missing_or_old_plugin_is_said(string link, string said)
    {
        Look(Ready() with { Link = link == "old" ? new VPilotState.Old() : new VPilotState.None() });
        Assert.Contains(said, _handling.Words.Connect);
    }

    [Fact]
    public void A_connect_held_back_because_the_aircraft_may_have_left_its_stand_says_so()
    {
        const string line = "The flight has left its stand, so wayPoint does not connect for you. Connect in vPilot.";
        Look(Ready());
        Assert.NotEqual(line, _handling.Words.Connect);
        Look(Ready() with { BeforeOffBlocks = false });
        Assert.Equal(line, _handling.Words.Connect);
        Look(Ready() with { BeforeOffBlocks = false, LostSight = true });
        Assert.Equal("wayPoint does not connect for you: connect in vPilot. MSFS loaded the flight again, or wayPoint lost sight of the aircraft.", _handling.Words.Connect);
        Look(Ready() with { BeforeOffBlocks = false, Link = On });
        Assert.Null(_handling.Words.Connect);
        var used = new VPilotHandling("f", true, false, Support.Client);
        used.Step(Ready() with { BeforeOffBlocks = false }, _at);
        Assert.NotEqual(line, used.Words.Connect);
    }

    [Fact]
    public void Disconnect_is_one_command_once_parked_with_the_engines_off()
    {
        Assert.Equal(new VPilotCommand(false), Count(Parked()));
        Assert.True(_handling.HoldsDisconnect);
        Look(Parked());
        Assert.True(_handling.HoldsDisconnect);
        Look(Parked() with { Link = Off });
        Assert.True(_handling.Disconnected);
        Assert.False(_handling.HoldsDisconnect);
        Assert.Null(Count(Parked(), 60));
    }

    [Theory]
    [InlineData(VPilotAnswer.Failed, "vPilot did not disconnect. Disconnect there.")]
    [InlineData(VPilotAnswer.AlreadyConnected, "vPilot did not disconnect. Disconnect there.")]
    [InlineData(VPilotAnswer.NoAnswer, "vPilot didn't answer. Look there.")]
    [InlineData(null, "Not known if vPilot disconnected. Look there.")]
    public void A_disconnect_that_did_not_happen_or_is_not_known_says_which(VPilotAnswer? answer, string said)
    {
        Assert.NotNull(Count(Parked()));
        if (answer is { } its) _handling.Answered(false, its);
        else Look(Parked(), 31);
        Assert.Equal(said, _handling.Words.Disconnect);
        Assert.Null(Count(Parked(), 60));
    }

    /// <summary>The same silence on the way back to a lost network, where no ask stands beside it.</summary>
    [Fact]
    public void Silence_on_the_way_back_says_where_to_look() =>
        Assert.Equal("vPilot didn't answer. Look there.", new WayPoint.Core.NetworkClient.ClientNames("vPilot", "VATSIM").AnswerLine(VPilotAnswer.NoAnswer));

    [Theory]
    [InlineData("flying")]
    [InlineData("engines")]
    [InlineData("other")]
    [InlineData("observer")]
    [InlineData("skipped")]
    [InlineData("screen")]
    public void No_disconnect_while_anything_is_missing(string what)
    {
        var facts = what switch
        {
            "flying" => Parked() with { OnStand = false },
            "engines" => Parked() with { ParkedEnginesOff = false },
            "other" => Parked() with { Link = new VPilotState.Connected("OTHER1", "XTWN") },
            "observer" => Parked() with { Link = new VPilotState.Connected("XAMPLE1", null) },
            "skipped" => Parked() with { DisconnectSkipped = true },
            _ => Parked() with { ScreenSeen = false },
        };
        Assert.Null(Count(facts, 30));
        Assert.Null(_handling.Counting);
    }

    [Fact]
    public void A_step_used_before_a_restart_is_not_made_again()
    {
        var handling = new VPilotHandling("f", true, true, Support.Client);
        for (var i = 0; i < 30; i++) Assert.Null(handling.Step(i < 15 ? Ready() : Parked(), TimeSpan.FromSeconds(i)));
        Assert.Null(handling.Counting);
    }
}
