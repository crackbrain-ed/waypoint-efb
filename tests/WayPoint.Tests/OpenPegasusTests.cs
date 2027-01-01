using System.Net;
using System.Text.Json;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Starting;
using WayPoint.Plugins.Pegasus;

namespace WayPoint.Tests;

public sealed class OpenPegasusTests
{
    [Fact]
    public async Task Open_Pegasus_brings_its_window_or_starts_it()
    {
        await using var run = await HandledRun.Start();
        var flown = await run.Fly(() => run.Host.Latest.Tracker is not null);
        var (status, _) = await run.Host.Post($"/api/flights/{flown.Id}/pegasus/open");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal([ProgramId.Pegasus], run.Host.Front.Asked);

        run.Host.Front.Result = FrontResult.NotFound;
        var (refused, body) = await run.Host.Post($"/api/flights/{flown.Id}/pegasus/open");
        Assert.Equal((HttpStatusCode.Conflict, "tool-not-found"), (refused, body.Code()));
        Assert.Equal("wayPoint can't find Pegasus on this PC. Start it yourself.", body.GetProperty("error").GetProperty("message").GetString());

        // Running with its window in the tray: the pilot hears where to open it, and nothing is started.
        run.Host.Front.Result = FrontResult.Hidden;
        var (hidden, hiddenBody) = await run.Host.Post($"/api/flights/{flown.Id}/pegasus/open");
        Assert.Equal((HttpStatusCode.Conflict, "tool-hidden"), (hidden, hiddenBody.Code()));
        Assert.Contains("Pegasus's window is hidden: open it from its tray icon.", hiddenBody.ToString());

        run.Host.Front.Result = FrontResult.Failed;
        var (failed, failedBody) = await run.Host.Post($"/api/flights/{flown.Id}/pegasus/open");
        Assert.Equal((HttpStatusCode.Conflict, "tool-not-started"), (failed, failedBody.Code()));
        Assert.Equal("Pegasus didn't start. Start it yourself.", failedBody.GetProperty("error").GetProperty("message").GetString());
    }

    [Fact]
    public async Task Send_it_at_the_question_of_the_end_brings_the_window_and_presses_nothing_in_it()
    {
        await using var run = await HandledRun.Start();
        var slewed = false;
        var flown = await run.Fly(() =>
        {
            if (!slewed && run.Host.Latest.Stage.Id == WayPoint.Core.Stages.FlightStage.Climb)
            {
                var air = Support.Example().Signals().OfType<WayPoint.Core.Sim.SimSampled>().First(s => s.At >= run.Source.Hand.GetUtcNow());
                slewed = run.Source.Sink.Result.TryWrite(air with { Sample = air.Sample with { Slew = true } });
            }
            return run.Host.Latest.Flight?.EndQuestion is not null;
        });
        Assert.Equal((EndWhy.Slewed, "Pegasus"), (run.Host.Latest.Flight!.EndQuestion!.Why, run.Host.Latest.Flight.EndQuestion.Tracker));
        var before = run.Window.Attempts.Count;
        await run.Host.Ok($"/api/flights/{flown.Id}/end-question/send");
        Assert.Equal([ProgramId.Pegasus], run.Host.Front.Asked);
        await run.Run(90);
        Assert.NotNull(run.Host.Latest.Flight!.EndQuestion!.SendItAt);
        Assert.Equal((0, before), (run.Pressed.Count, run.Window.Attempts.Count));
    }

    [Fact]
    public async Task Start_it_now_pressed_twice_starts_the_tracker_once_and_after_a_failure_again()
    {
        await using var run = await HandledRun.Start("no-flight-view");
        run.Watch.States[ProgramId.Pegasus] = false;
        bool Asks() => run.Host.Latest.Flight?.Asks.Any(a => a.Line == "Pegasus is not running.") == true;
        // A press is answered before its state is told: one more command, and that state is in.
        async Task<bool> AsksNow() { await run.Host.Command((_, _) => true); return Asks(); }
        var flown = await run.FlyTo(Asks, out _, everySecond: true);
        Assert.True(Asks());
        var open = $"/api/flights/{flown.Id}/pegasus/open";
        run.Host.Front.Result = FrontResult.Failed;
        Assert.Equal(HttpStatusCode.Conflict, (await run.Host.Post(open)).Status);
        Assert.True(await AsksNow());
        run.Host.Front.Result = FrontResult.Started;
        Assert.Equal(HttpStatusCode.OK, (await run.Host.Post(open)).Status);
        Assert.Equal(HttpStatusCode.OK, (await run.Host.Post(open)).Status);
        Assert.False(await AsksNow());
        Assert.Equal([ProgramId.Pegasus, ProgramId.Pegasus], run.Host.Front.Asked);
    }

    [Fact]
    public async Task Open_Pegasus_for_another_flight_is_refused_and_changes_nothing()
    {
        await using var run = await HandledRun.Start();
        await run.Fly(() => run.Host.Latest.Tracker is not null);
        var (status, body) = await run.Host.Post("/api/flights/not-this-one/pegasus/open");
        Assert.Equal((HttpStatusCode.NotFound, "no-flight"), (status, body.Code()));
        Assert.Empty(run.Host.Front.Asked);
    }

    private const string Left = "example-9";

    /// <summary>A start with the reminder of a flight of an earlier run in this tracker's file.</summary>
    private static async Task<Host> Reminded(TempFolder folder, string file = "pegasus-report.json", PluginRegistry? plugins = null)
    {
        // An example run keeps its files in a folder of their own.
        var kept = Directory.CreateDirectory(Path.Combine(folder.Path, "replay")).FullName;
        File.WriteAllText(Path.Combine(kept, file), $$"""{"flightId":"{{Left}}","callsign":"XAMPLE9","left":true}""");
        var host = await Host.Start(new QuietSource(), folder: folder, plugins: plugins);
        await VamsysRunTests.SetUp(host);
        return host;
    }

    private static string? Opens(JsonElement state) => state.TryGetProperty("unsentReportTracker", out var its) ? its.GetString() : null;

    /// <summary>C3-R1 and C3-R3: the tracker of the reminder comes forward once, and no other id opens anything.</summary>
    [Fact]
    public async Task The_reminder_opens_its_tracker_and_no_other_id_does()
    {
        using var folder = new TempFolder();
        await using var host = await Reminded(folder);
        Assert.Equal(ProgramId.Pegasus, Opens(await host.State()));
        foreach (var id in new[] { "made-up", "example-8" })
        {
            var (status, body) = await host.Post($"/api/flights/{id}/pegasus/open");
            Assert.Equal((HttpStatusCode.NotFound, "no-flight"), (status, body.Code()));
        }
        Assert.Empty(host.Front.Asked);
        Assert.Equal(HttpStatusCode.OK, (await host.Post($"/api/flights/{Left}/pegasus/open")).Status);
        Assert.Equal([ProgramId.Pegasus], host.Front.Asked);
        // Looking answers nothing: the reminder stands until the pilot says so.
        Assert.Equal(ProgramId.Pegasus, Opens(await host.State()));
    }

    /// <summary>C3-R2: after a switch of tracker the one that has the report comes forward, not today's.</summary>
    [Fact]
    public async Task The_reminder_opens_the_tracker_that_had_its_report()
    {
        const string Another = Tools.ActiveSky;
        var its = new PegasusPlugin().Manifest;
        IPlugin other = Plugins.Whatever.Make(its with
        {
            Id = Another, Name = "Other Tracker", Routes = [], Settings = [], ReportFile = "other-report.json",
            Program = its.Program! with { Process = "OtherExample", Called = "Other", Record = new(RecordBy.UserKey, "Other-Example") },
        }, _ => null);
        using var folder = new TempFolder();
        await using var host = await Reminded(folder, "other-report.json",
            Registries.Start([.. WayPoint.Plugins.BuiltIn.All.Where(make => make().Manifest.Id is not Another), () => other], _ => { }));
        Assert.Equal(Another, Opens(await host.State()));
        Assert.Equal(HttpStatusCode.OK, (await host.Post($"/api/flights/{Left}/pegasus/open")).Status);
        Assert.Equal([Another], host.Front.Asked);
        // Today's switched off, the one that has the report still comes, and a refusal names that one.
        await host.Setup("tools", new { ticked = new[] { ProgramId.Msfs2024, Another } });
        Assert.Equal(Another, Opens(await host.State()));
        Assert.Equal(HttpStatusCode.OK, (await host.Post($"/api/flights/{Left}/pegasus/open")).Status);
        Assert.Equal([Another, Another], host.Front.Asked);
        host.Front.Result = FrontResult.Hidden;
        Assert.Contains("Other's window is hidden", (await host.Post($"/api/flights/{Left}/pegasus/open")).Body.ToString());
        // Another flight's id gets no further than before.
        Assert.Equal("not-in-use", (await host.Post("/api/flights/example-8/pegasus/open")).Body.Code());
        Assert.Equal(3, host.Front.Asked.Count);
        // Switched off, there is nothing to open, and today's is not taken for it.
        await host.Setup("tools", new { ticked = new[] { ProgramId.Msfs2024, ProgramId.Pegasus } });
        Assert.Null(Opens(await host.State()));
        Assert.Equal(CommandResult.ToolNotFound, (await host.Worker.OpenTrackerAsync(Left)).Result);
        Assert.Equal(3, host.Front.Asked.Count);
    }

    [Fact]
    public async Task With_its_plugin_off_the_reminder_stands_and_opens_nothing()
    {
        using var folder = new TempFolder();
        await using var host = await Reminded(folder);
        await host.Setup("tools", new { ticked = new[] { ProgramId.Msfs2024 } });
        var state = await host.State();
        Assert.Equal((Left, null), (state.GetProperty("unsentReportFlight").GetString(), Opens(state)));
        Assert.Equal(HttpStatusCode.Conflict, (await host.Post($"/api/flights/{Left}/pegasus/open")).Status);
        Assert.Empty(host.Front.Asked);
    }

    /// <summary>C3-R4: what ends the reminder between the two looks ends the press before anything is brought. A Dispatch does not end it.</summary>
    [Theory]
    [InlineData("sent")]
    [InlineData("start")]
    public async Task Only_a_reminder_that_stands_opens_its_tracker_once_the_press_is_on_its_way(string how)
    {
        using var folder = new TempFolder();
        await using var host = await Reminded(folder);
        using var gate = new ManualResetEventSlim();
        // The session is held, so the three wait in this order: the first look, what ends the reminder, and then the second look.
        var held = host.Command((_, _) => gate.Wait(TimeSpan.FromSeconds(20)));
        var open = host.Worker.OpenTrackerAsync(Left);
        var ends = host.Command((s, now) => how == "sent" ? s.ReportSent(Left, now) : s.Start(Plans.Start(Tools.SimBriefOffline), now));
        gate.Set();
        Assert.True(await held);
        Assert.Equal(CommandResult.Ok, await ends);
        Assert.Equal(how == "sent" ? CommandResult.NoFlight : CommandResult.Ok, (await open).Result);
        Assert.Equal(how == "sent" ? [] : [ProgramId.Pegasus], host.Front.Asked);
    }

    /// <summary>C3-R3: in the run that flew it, with everything of the handling on: brought once, and nothing pressed before or after.</summary>
    [Fact]
    public async Task Opening_the_tracker_from_the_reminder_presses_nothing_in_it()
    {
        await using var run = await HandledRun.Start("flight-end", page: false);
        var flown = await run.Fly(() => run.Host.Latest.Flight?.Report is not null);
        await run.Host.Ok($"/api/flights/{flown.Id}/next", new { disconnect = false });
        run.OpenAPage();
        Assert.Equal(HttpStatusCode.OK, (await run.Host.Post($"/api/flights/{flown.Id}/pegasus/open")).Status);
        await run.Run(60);
        Assert.Equal([ProgramId.Pegasus], run.Host.Front.Asked);
        Assert.Empty(run.Script.Presses);
        Assert.Empty(run.Window.Prepared);
        // After "It's sent" the same flight, still held, opens nothing any more.
        await run.Host.Ok($"/api/flights/{flown.Id}/report/sent");
        Assert.Equal(HttpStatusCode.NotFound, (await run.Host.Post($"/api/flights/{flown.Id}/pegasus/open")).Status);
        Assert.Single(run.Host.Front.Asked);
    }
}
