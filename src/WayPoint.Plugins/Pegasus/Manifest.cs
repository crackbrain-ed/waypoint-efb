using System.Collections.Immutable;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Pegasus;

/// <summary>
/// Pegasus follows a vAMSYS flight and sends its report. It says what it does in a log of its own, one file a day, and
/// shows the flight in its window; both are read. What is pressed there is pressed with its own buttons. It holds a flight until
/// it starts anew, so it is not closed before the report is sent.
/// </summary>
public sealed class PegasusPlugin : IPlugin, IFlightTracker, IStartsFlights, ICompletesFlights, ISubmitsReports, IClosingGuard
{
    private IPluginHost? _host;

    public PluginManifest Manifest { get; } = new("pegasus", "vAMSYS Pegasus", PluginKind.App, "1.0.18", PluginManifest.CurrentContract, "pulse", "rose",
        "wayPoint starts it after MSFS is ready.")
    {
        WhenOff = "Not started and not read. wayPoint presses nothing in it and sends no report.",
        Capabilities = [Capability.InstallRead, Capability.FilesRead, Capability.ProgramStart, Capability.ProgramClose,
            Capability.WindowRead, Capability.WindowPress, Capability.TrackerStart, Capability.TrackerComplete, Capability.TrackerSubmit],
        Program = new("Pegasus")
        {
            Called = "Pegasus", Start = new(AfterSim: true, 20), Close = 50,
            Record = new(RecordBy.UserKey, "vAMSYS-Pegasus"), IconIsFile = true,
            // Never the file of the same name in the install folder itself: that one is only a launcher.
            Files = [new(FolderRoot.Install, ["current"])],
            // Its logs: beside the program, else where its maker says they are.
            Reads = [new(FolderRoot.Install, ["Logs"]), new(FolderRoot.LocalData, ["vAMSYS-Pegasus", "Logs"])],
            DailyLog = "pegasus",
        },
        Window = PegasusNames.Shipped.Window,
        ReportFile = "pegasus-report.json",
        // It is the airline's own: there is no page for everybody.
        Help = new(["Pegasus comes from your airline: get it from its download page or Discord.", "Once it is installed, wayPoint finds it by itself."],
            "Can't find it? Ask in your airline's Discord: each airline gives its own download."),
        Routes =
        [
            new("handle", RouteMethod.Post, "/api/setup/pegasus"),
            new("submit", RouteMethod.Post, "/api/setup/pegasus/submit"),
            new("leave", RouteMethod.Post, "/api/flights/{id}/pegasus/leave"),
            new("open", RouteMethod.Post, "/api/flights/{id}/pegasus/open"),
            new("sendReport", RouteMethod.Post, "/api/flights/{id}/report/send"),
            new("reportSent", RouteMethod.Post, "/api/flights/{id}/report/sent"),
        ],
        Settings =
        [
            new("startClose", SettingKind.Info, "Started and closed by wayPoint") { Words = "see Flows", Link = "flows" },
            new("handle", SettingKind.Info, "wayPoint handles it")
            {
                Help = "On: wayPoint starts the flight in Pegasus, completes it on stand and submits the report. Off: you do these in Pegasus.",
                Saved = "handlePegasus", SavedBy = "handle", Use = SettingUse.Handle, Link = "flows",
            },
            new("submit", SettingKind.Info, "Flight report") { Saved = "submitReport", SavedBy = "submit", Use = SettingUse.Submit, Under = "handle", Link = "flows" },
        ],
    };

    public void Start(IPluginHost host) => _host = host;

    private PegasusWindow Window => new(PegasusNames.Shipped, _host!.Get<IOwnWindowReader>(), _host.Get<IOwnWindowPresser>());

    public Answer<ImmutableList<TrackerSign>> Hear(ImmutableList<string> lines) =>
        Answer.Of(lines.Select(LogLine.Sign).OfType<TrackerSign>().ToImmutableList());

    public async Task<Answer<TrackerLook>> LookAsync(TrackedFlight? flight, CancellationToken ct)
    {
        var read = await Window.LookAsync(flight, ct);
        return read.Is(out var look) ? Answer.Of(PegasusShapes.Told(look)) : Answer.CantTell<TrackerLook>(read.CantTell ?? "no answer");
    }

    public Task<Answer<ActState>> StartAsync(TrackerPress press, CancellationToken ct) => PressAsync(press, ct);
    public Task<Answer<ActState>> CompleteAsync(TrackerPress press, CancellationToken ct) => PressAsync(press, ct);
    public Task<Answer<ActState>> SubmitAsync(TrackerPress press, CancellationToken ct) => PressAsync(press, ct);

    private async Task<Answer<ActState>> PressAsync(TrackerPress press, CancellationToken ct)
    {
        var made = await Window.PressAsync(press, ct);
        return made.Known ? Answer.Of(ActState.Done) : Answer.CantTell<ActState>(made.CantTell ?? "no answer");
    }

    public async Task<Answer<ClosingWait>> WaitAsync(bool reportProven, CancellationToken ct)
    {
        var held = new HeldFlight();
        var read = await _host!.Get<IRootedFiles>().LinesBackAsync(held.Take, ct);
        return read.Known ? Answer.Of(held.Wait(reportProven)) : Answer.CantTell<ClosingWait>(read.CantTell ?? "no answer");
    }
}
