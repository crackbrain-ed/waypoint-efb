using WayPoint.Core.Closing;
using WayPoint.Core.Insights;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>The pilot corrects how a finished flight ended: beside what was seen, for words and counts, and nothing acts on it.</summary>
public sealed class EndCorrectionTests : EndRunsSetUp
{
    private string _id = "";
    private SavedState Kept => _store.Load(_id)!.State;
    private DebriefView Told => _session.Debrief(_id, _now).Debrief!;
    private InsightsView Book => _session.Insights(_now, TimeZoneInfo.Utc).View!;
    private CommandResult Correct(EndAs? end, string? airport = null, ReportIs? report = null) => _session.CorrectEnd(_id, new(end, airport, report), _now);

    /// <summary>Back at XEXA instead of XEXB, and answered with no report.</summary>
    private void Return()
    {
        Fly("returned-flight");
        _id = Id;
        Look(3, AtItsEnd);
        Assert.Equal(CommandResult.Ok, _session.AnswerEnd(_id, EndSaid.NoReport, _now));
    }

    private void PutAway()
    {
        Assert.Equal(CommandResult.Ok, _session.Done(_id, _now));
        Restart();
        Assert.Null(_session.FlightId);
    }

    [Theory, InlineData(true), InlineData(false)]
    public void What_was_seen_and_what_the_pilot_said_are_both_kept(bool held)
    {
        Return();
        if (!held) PutAway();
        var (end, report) = (Kept.End!, Kept.Report!);
        Assert.Equal((EndKind.Returned, "XEXA", ReportIs.None), (end.Kind, end.Airport, report.Is));
        Assert.Equal((EndKind.Returned, "XEXA"), (Book.Logbook.Single().Ended!.Kind, Book.Logbook.Single().LandedAt));
        Assert.Equal(CommandResult.Ok, Correct(EndAs.Arrived, report: ReportIs.Sent));
        Both(_store);

        Restart();
        Both(_store);
        Assert.Equal(BackupResult.Made, new StoreBackup(_folder.Db, new ManualClock(), _ => long.MaxValue, _ => { }, rules: RealSources.Rules).Make(() => false));
        using (var copy = FlightStore.Open(Directory.GetFiles(Path.Combine(_folder.Path, "backups")).Single())) Both(copy);

        // Every page tells the same end.
        Assert.Equal((null, "XEXB", new EndSeen(EndKind.Returned, "XEXA", ReportIs.None, SaidBy.Pilot)), (Told.Ended, Told.End!.To, Told.End.Seen));
        Assert.Equal((EndKind.Arrived, "XEXB", ReportIs.Sent), (Told.End.Said!.Kind, Told.End.Said.Airport, Told.End.Said.Report));
        var row = Book.Logbook.Single();
        Assert.Equal(("XEXB", null), (row.To, row.Ended));
        Assert.Contains(Book.Airports.Airports, a => a.Code == "XEXB");
        Assert.Null(Now.Recent!.Single().Ended);

        Assert.Equal(CommandResult.Ok, _session.CorrectEnd(_id, null, _now));
        Assert.Equal((null, end, report), (Kept.Corrected, Kept.End, Kept.Report));
        Assert.Equal((EndKind.Returned, null), (Told.Ended!.Kind, Told.End!.Said));
        Assert.Equal(EndKind.Returned, Book.Logbook.Single().Ended!.Kind);

        void Both(FlightStore store)
        {
            var state = store.Load(_id)!.State;
            Assert.Equal((end, report), (state.End, state.Report));
            Assert.Equal(new EndCorrection(EndKind.Arrived, "XEXB", ReportIs.Sent, state.Corrected!.At), state.Corrected);
        }
    }

    [Fact]
    public void A_correction_to_arrived_starts_nothing()
    {
        Fly("returned-flight");
        _id = Id;
        // The question is the way while it is open, also folded and also after "Send it".
        Refused();
        Assert.Equal(CommandResult.Ok, _session.EndLater(_id));
        Refused();
        Assert.Equal(CommandResult.Ok, _session.AnswerEnd(_id, EndSaid.SendIt, _now));
        Refused();
        Assert.Equal((0, 0), (_acts.Count, Closed(60)));

        // Put away with the client on and the apps open: neither is touched, before a restart and after it.
        Assert.Equal(CommandResult.Ok, _session.Done(_id, _now, without: true));
        Look(60, AtItsEnd);
        var before = (_acts.Count, _session.EndWaits, _session.ReportSettled, Now.Flight?.EndOpen, Asks());
        Assert.Equal(CommandResult.Ok, Correct(EndAs.Arrived, report: ReportIs.Sent));
        Look(90, AtItsEnd);
        Assert.Equal(before, (_acts.Count, _session.EndWaits, _session.ReportSettled, Now.Flight?.EndOpen, Asks()));
        Restart();
        Look(90, AtItsEnd);
        Assert.Equal((before.Count, null), (_acts.Count, _session.FlightId));

        void Refused()
        {
            Assert.Null(_session.Debrief(_id, _now).Debrief?.End);
            Assert.Equal(CommandResult.AnswerFirst, Correct(EndAs.Arrived));
            Look(60, AtItsEnd);
            Assert.Equal((0, null, true), (_acts.Count, Kept.Corrected, _session.EndWaits));
        }

        string Asks() => string.Join(",", (Now.Flight?.Asks ?? []).Select(a => $"{a.Id} {a.State}"));

        int Closed(int seconds)
        {
            var (closing, asked) = (new ToolClosing(), 0);
            for (var i = 0; i < seconds; i++)
                asked += closing.Step(new([ProgramId.ActiveSky], true, false, _session.OffBlocksUnfinished(), new Dictionary<string, bool?> { [ProgramId.ActiveSky] = true }, new Dictionary<string, ClosingWait?>())
                    { SimLinked = false, EndWaits = _session.EndWaits, AtGate = _session.KeptAtGate }, _now.AddSeconds(i) - T0).Count();
            return asked;
        }
    }

    [Theory]
    [InlineData(EndAs.Diverted, "XEXC", EndKind.Diverted, "XEXC")]
    // The airport decides, as where wayPoint judges it.
    [InlineData(EndAs.Diverted, "XEXB", EndKind.Arrived, "XEXB")]
    [InlineData(EndAs.Stopped, "XEXC", EndKind.StoppedAfterLanding, "XEXC")]
    [InlineData(EndAs.Stopped, null, EndKind.StoppedAfterLanding, "XEXA")]
    // As it was seen: nothing is corrected.
    [InlineData(EndAs.Returned, null, null, null)]
    [InlineData(EndAs.Diverted, "XEXA", null, null)]
    public void The_airport_goes_with_the_end(EndAs end, string? airport, EndKind? kind, string? at)
    {
        Return();
        Assert.Equal(CommandResult.Ok, Correct(end, airport));
        Assert.Equal((kind, at), (Kept.Corrected?.Kind, Kept.Corrected?.Airport));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("XEX")]
    [InlineData("xexc")]
    [InlineData("X1XC")]
    [InlineData("XEXC\n")]
    public void Only_a_real_code_is_an_airport(string? code)
    {
        Return();
        Assert.Equal(CommandResult.BadCode, Correct(EndAs.Diverted, code));
        Assert.Equal((CommandResult.NoFlight, null), (_session.CorrectEnd("another", new(EndAs.Arrived, null, null), _now), Kept.Corrected));
    }

    [Fact]
    public void A_report_still_to_be_answered_is_not_corrected()
    {
        Fly("returned-flight-second", trackedLate: true);
        _id = Id;
        Look(3, AtItsEnd);
        Assert.Equal(CommandResult.Ok, _session.Start(Plans.Start(Tools.VamsysVatsim), _now));
        Assert.Equal((_id, null), (Now.UnsentReportFlight, _store.Load(_id)!.State.Corrected));
        Assert.False(Told.End!.ReportToo);
        Assert.Equal((CommandResult.AnswerFirst, null), (Correct(null, report: ReportIs.None), Kept.Corrected));
        Assert.Equal(CommandResult.Ok, _session.ReportSent(_id, _now));
        Assert.True(Told.End!.ReportToo);
    }

    [Fact]
    public void The_next_start_goes_from_where_the_pilot_says_it_landed()
    {
        Return();
        PutAway();
        Assert.Equal("XEXA", Now.Offer!.From!.Icao);
        Assert.Equal(CommandResult.Ok, Correct(EndAs.Arrived));
        Assert.Equal("XEXB", Now.Offer!.From!.Icao);
    }

    [Fact]
    public void A_flight_counts_as_it_was_corrected()
    {
        Return();
        PutAway();
        Assert.Equal(CommandResult.Ok, Correct(EndAs.Stopped));
        Assert.Equal((1, true), (_store.LoadCompleted("real").Count, _store.LoadCompleted("real").Single().Stopped));
        Assert.Equal((0, 1), (Book.Logbook.Count, Book.Stopped!.Count));

        // Stopped as it was seen, and arrived as the pilot says.
        var flight = _store.Load(_id)!;
        flight.Status = FlightStatus.Incomplete;
        (flight.State.Corrected, flight.State.End) = (null, flight.State.End! with { Kind = EndKind.StoppedInFlight, Airport = null });
        _store.Save(new(flight, [], [], []));
        Restart();
        Assert.Empty(Book.Logbook);
        Assert.Equal(CommandResult.Ok, Correct(EndAs.Arrived));
        Assert.Equal(("XEXB", false), (Book.Logbook.Single().To, _store.LoadCompleted("real").Single().Stopped));
        Assert.Equal((FlightStatus.Completed, null), (Now.Recent!.Single().Status, Now.Recent!.Single().Ended));
        Assert.Equal(FlightStatus.Incomplete, _store.Load(_id)!.Status);
    }
}
