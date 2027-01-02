using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Tracking;
using WayPoint.Plugins.Pegasus;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>What became of a flight's report is one stored value.</summary>
public sealed class FlightReportTests : ReportKeptSetUp
{
    private FlightReport Value(string id) => _store.Load(id)!.State.Report!;
    private void Shows(PegasusLook look) => Turns(look, 5);

    [Theory]
    [InlineData("the line alone", ReportIs.MayBeSent)]
    [InlineData("the line alone, and nothing looks at the window", ReportIs.MayBeSent)]
    [InlineData("the flight still in the window", ReportIs.MayBeSent)]
    [InlineData("the window can't be read", ReportIs.MayBeSent)]
    [InlineData("another window, empty", ReportIs.MayBeSent)]
    [InlineData("the window, empty, and no line", ReportIs.NotSent)]
    [InlineData("the line, then the window, empty", ReportIs.Sent)]
    public void Sent_needs_the_logs_line_and_its_window_with_no_flight_left(string shown, ReportIs value)
    {
        // The pilot presses Submit.
        _setup = _setup with { SubmitReport = false, HandleTracker = !shown.EndsWith("looks at the window", StringComparison.Ordinal) };
        var id = Fly();
        Shows(End());
        Assert.Equal(ReportIs.NotSent, Value(id).Is);
        if (!shown.EndsWith("no line", StringComparison.Ordinal)) Log(TrackerSign.ReportSending);
        if (!shown.StartsWith("the line alone", StringComparison.Ordinal)) Turns(shown switch
        {
            "the flight still in the window" => End(), "another window, empty" => Looks.Empty with { Window = "w2" },
            "the window can't be read" => new PegasusLook(WindowReach.CantRead), _ => Looks.Empty,
        }, 45);
        // The line alone asks nothing. A flight that stays in the window does, and so does a report without a line.
        Second();
        var asks = shown is "the flight still in the window" or "the window, empty, and no line";
        void Holds()
        {
            Assert.Equal(value, Value(id).Is);
            Assert.Equal((asks, asks), (Snap().Flight?.Report is not null, File.Exists(Kept)));
            if (asks) Assert.Equal(CommandResult.ReportOpen, _session.Done(id, At(_now)));
        }
        Holds();
        if (!asks)
        {
            Assert.Equal((CommandResult.Ok, null), (_session.Done(id, At(_now)), Snap().UnsentReport));
            Restart();
            Assert.Equal((null, false), (Snap().Flight, File.Exists(Kept)));
            Assert.Equal(value, Value(id).Is);
            return;
        }
        Restart();
        Holds();
        Assert.Equal((id, true), (Snap().Flight!.Id, Snap().Flight!.Report!.MayBeSent));
    }

    /// <summary>It is neither sent nor still to be sent, wherever that is told; and only the log says otherwise after it.</summary>
    [Theory]
    [InlineData("Finish without it")]
    [InlineData("Not this time")]
    public void No_report_leaves_nothing_to_remember_or_to_send(string press)
    {
        var id = Fly();
        Assert.Equal(CommandResult.Ok, press == "Not this time" ? _session.SkipAsk(id, AskId.TrackerComplete, At(_now)) : _session.Done(id, At(_now), without: true));
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal((ReportIs.None, SaidBy.Pilot, false), (Value(id).Is, Value(id).By, Value(id).MayBeOut));
            Assert.Null(Snap().UnsentReport);
            Assert.Null(Snap().Flight?.Report);
            Assert.Equal(i == 0 || press == "Not this time" ? "skipped" : null, Snap().Flight?.Asks.SingleOrDefault(a => a.Id == "completePegasus")?.State);
            Assert.False(File.Exists(Kept));
            Assert.Equal(CommandResult.AskClosed, _session.ReportSent(id, At(_now)));
            if (i == 0) Restart();
        }
    }

    [Fact]
    public void After_No_report_only_the_log_says_that_one_was_sent()
    {
        _setup = _setup with { SubmitReport = false };
        var id = Fly();
        Shows(End());
        Assert.Equal(CommandResult.Ok, _session.SkipAsk(id, AskId.TrackerComplete, At(_now)));
        Shows(Looks.Empty);
        Assert.Equal(ReportIs.None, Value(id).Is);
        Log(TrackerSign.ReportSending);
        Assert.Equal((ReportIs.MayBeSent, true), (Value(id).Is, Snap().Flight!.Report is null));
        Shows(Looks.Empty);
        Assert.Equal((ReportIs.Sent, SaidBy.TrackerLog), (Value(id).Is, Value(id).By));
    }

    [Theory]
    [InlineData(ReportIs.None, false, ReportIs.Sent, SaidBy.Pilot, ReportIs.None)]
    [InlineData(ReportIs.None, false, ReportIs.MayBeSent, SaidBy.TrackerLog, ReportIs.MayBeSent)]
    [InlineData(ReportIs.None, true, ReportIs.MayBeSent, SaidBy.TrackerLog, ReportIs.None)]
    [InlineData(ReportIs.None, true, ReportIs.Sent, SaidBy.TrackerLog, ReportIs.Sent)]
    [InlineData(ReportIs.Sent, false, ReportIs.None, SaidBy.Pilot, ReportIs.Sent)]
    [InlineData(ReportIs.Sent, false, ReportIs.MayBeSent, SaidBy.TrackerLog, ReportIs.Sent)]
    [InlineData(ReportIs.MayBeSent, true, ReportIs.None, SaidBy.WayPoint, ReportIs.MayBeSent)]
    [InlineData(ReportIs.MayBeSent, true, ReportIs.None, SaidBy.Pilot, ReportIs.None)]
    [InlineData(ReportIs.MayBeSent, true, ReportIs.NotSent, SaidBy.WayPoint, ReportIs.MayBeSent)]
    public void What_says_less_than_is_known_changes_nothing(ReportIs was, bool tried, ReportIs said, SaidBy by, ReportIs value)
    {
        var next = FlightReport.Next(new(was, SaidBy.Pilot, At(1), tried), said, by, At(2));
        Assert.Equal((value, value != was), (next.Is, next.At == At(2)));
        // That it was tried is kept through whatever is said after.
        Assert.Equal(was != ReportIs.None || tried || value != ReportIs.None, next.MayBeOut);
    }

    /// <summary>The file has wayPoint's own Submit before it is pressed, also when nothing comes of it.</summary>
    [Theory]
    [InlineData(null, ReportIs.MayBeSent)]
    [InlineData(PressResult.CantTell, ReportIs.MayBeSent)]
    [InlineData(PressResult.NotPressed, ReportIs.NotSent)]
    public void A_Submit_that_a_restart_cuts_off_may_have_sent_the_report(PressResult? answer, ReportIs value)
    {
        var id = Fly();
        Log(TrackerSign.Completed);
        Assert.Equal(TrackerStep.Complete, Turns(End()));
        Assert.Equal(TrackerStep.Submit, Given(Looks.Summary));
        Assert.Equal(ReportIs.MayBeSent, Value(id).Is);
        // Another wayPoint waits for it also where the pilot switches the handling off meanwhile.
        _setup = _setup with { HandleTracker = false };
        Assert.True(_session.TrackerAwaited(TimeSpan.FromSeconds(_now)));
        _setup = _setup with { HandleTracker = true };
        Assert.False(Snap().Flight!.Report!.MayBeSent);
        if (answer is { } given) _session.TrackerAnswered(id, TrackerStep.Submit, new(given), TimeSpan.FromSeconds(_now));
        // The file is written every few seconds.
        for (var i = 0; i < 15; i++) Second();
        Assert.Equal(value, Value(id).Is);
        // The file has no answer to a press, so after a restart it may have been made.
        Restart();
        Assert.Equal(ReportIs.MayBeSent, Value(id).Is);
        Assert.Equal((id, true), (Snap().Flight!.Id, Snap().Flight!.Report!.MayBeSent));
        // Without the handling nobody looks at the window: the value alone tells.
        _setup = _setup with { HandleTracker = false };
        Log();
        Assert.True(Snap().Flight!.Report!.MayBeSent);
        Assert.Equal(CommandResult.Ok, _session.ReportSent(id, At(_now)));
        Assert.Equal(ReportIs.Sent, Value(id).Is);
    }

    /// <summary>A press that is given, with its answer still to come.</summary>
    private TrackerStep? Given(PegasusLook look)
    {
        for (var i = 0; i < 30; i++)
        {
            Second();
            if (_session.TrackerTurn(At(_now), TimeSpan.FromSeconds(_now), true, true, look.Told(), _session.TrackerLogNow()) is { } press) return press.Step;
        }
        return null;
    }

    private void Answer(string id, TrackerStep step, PressResult result) =>
        _session.TrackerAnswered(id, step, new(result), TimeSpan.FromSeconds(_now));

    /// <summary>The page stays as it was before the press, so its button could be pressed again.</summary>
    [Theory]
    [InlineData(TrackerStep.Complete, "late")]
    [InlineData(TrackerStep.Complete, "lost")]
    [InlineData(TrackerStep.Complete, "Pegasus restarted")]
    [InlineData(TrackerStep.Complete, "cut off")]
    [InlineData(TrackerStep.Submit, "late")]
    [InlineData(TrackerStep.Submit, "lost")]
    [InlineData(TrackerStep.Submit, "Pegasus restarted")]
    [InlineData(TrackerStep.Submit, "cut off")]
    public void Whatever_becomes_of_the_answer_the_end_is_pressed_once(TrackerStep step, string answer)
    {
        var id = Fly();
        Log(TrackerSign.Completed);
        if (step == TrackerStep.Submit) Assert.Equal(TrackerStep.Complete, Turns(End()));
        var page = step == TrackerStep.Submit ? Looks.Summary : End();
        Assert.Equal(step, Given(page));
        if (answer == "cut off")
        {
            Restart();
            SimAgain();
            Log(TrackerSign.Completed);
        }
        else
        {
            // As long as a PC sleeps.
            if (answer == "late") _now += 7200;
            Answer(id, step, answer == "lost" ? PressResult.CantTell : PressResult.Pressed);
        }
        if (answer == "Pegasus restarted") page = page with { Window = "w2" };
        Assert.Null(Turns(page, 90));
        Assert.Equal(CommandResult.ReportYours, _session.SendReport(id, At(_now)));
        Assert.Null(Turns(page));
        Assert.Equal((false, step == TrackerStep.Submit), (Snap().Flight!.Report!.CanSend, Value(id).Is == ReportIs.MayBeSent));
        Assert.Contains("before you press anything", Snap().Flight!.Asks.Single(a => a.Id == "completePegasus").Line);
    }

    [Theory]
    [InlineData(TrackerStep.Complete, "press Complete Flight, then Submit in Pegasus.")]
    [InlineData(TrackerStep.Submit, "press Submit in Pegasus.")]
    public void A_press_the_file_does_not_take_is_the_pilots(TrackerStep step, string line)
    {
        var breakable = new SessionRestartTests.Breakable(_store);
        _session = Open(breakable);
        var id = Fly();
        Log(TrackerSign.Completed);
        if (step == TrackerStep.Submit) Assert.Equal(TrackerStep.Complete, Turns(End()));
        breakable.SaveFails = true;
        var page = step == TrackerStep.Submit ? Looks.Summary : End();
        Assert.Null(Given(page));
        Assert.Equal(ReportIs.NotSent, Value(id).Is);
        Assert.Equal($"wayPoint needs you: {line}", Snap().Flight!.Asks.Single(a => a.Id == "completePegasus").Line);
        breakable.SaveFails = false;
        Assert.Null(Given(page));
    }

    [Theory]
    [InlineData("seen", false, ReportIs.Sent, SaidBy.TrackerLog)]
    [InlineData("done", false, ReportIs.Sent, SaidBy.Pilot)]
    [InlineData("skipped", false, ReportIs.None, SaidBy.Pilot)]
    [InlineData(null, false, ReportIs.NotSent, SaidBy.WayPoint)]
    [InlineData(null, true, ReportIs.Sent, SaidBy.Pilot)]
    public void An_older_flight_reads_as_it_did(string? closed, bool said, ReportIs value, SaidBy by)
    {
        var flight = new StoredFlight { Id = "example-1", Status = FlightStatus.Completed, Source = "real", StartedAt = At(0), EndedAt = At(90) };
        var ask = new AskRow("completePegasus", "seen", At(80), closed is null ? null : At(85), closed, null);
        Assert.Null(FlightReport.Of(flight, _ => []));
        if (said) flight.State.Booking = System.Text.Json.JsonSerializer.Deserialize<BookingRecord>("""{"Number":"900001","ReportSaid":true}""");
        var read = FlightReport.Of(flight, _ => [ask])!;
        Assert.Equal((value, by), (read.Is, read.By));
        Assert.DoesNotContain("\"Report\"", System.Text.Json.JsonSerializer.Serialize(new SavedState()));
        // What the flight itself says comes before its rows.
        flight.State.Report = new(ReportIs.None, SaidBy.Pilot, At(95));
        Assert.Equal(ReportIs.None, FlightReport.Of(flight, _ => [ask])!.Is);
    }
}
