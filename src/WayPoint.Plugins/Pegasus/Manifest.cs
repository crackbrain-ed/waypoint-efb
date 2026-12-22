using System.Collections.Immutable;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Pegasus;

/// <summary>
/// Pegasus follows a vAMSYS flight and sends its report. It says what it does in a log of its own, one file a day, and only
/// that is read. It holds a flight until it starts anew, so it is not closed before the report is sent.
/// </summary>
public sealed class PegasusPlugin : IPlugin, IFlightTracker, IClosingGuard
{
    private IPluginHost? _host;

    public PluginManifest Manifest { get; } = new("pegasus", "vAMSYS Pegasus", PluginKind.App, "1.0.13", PluginManifest.CurrentContract, "pulse", "rose",
        "Started for you after MSFS is ready.")
    {
        Capabilities = [Capability.InstallRead, Capability.FilesRead, Capability.ProgramStart, Capability.ProgramClose],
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
                Saved = "handlePegasus", Link = "flows",
            },
            new("submit", SettingKind.Info, "Flight report") { Saved = "submitReport", Link = "flows" },
        ],
    };

    public void Start(IPluginHost host) => _host = host;

    public Answer<ImmutableList<TrackerSign>> Hear(ImmutableList<string> lines) =>
        Answer.Of(lines.Select(LogLine.Sign).OfType<TrackerSign>().ToImmutableList());

    public async Task<Answer<ClosingWait>> WaitAsync(bool reportProven, CancellationToken ct)
    {
        var held = new HeldFlight();
        var read = await _host!.Get<IRootedFiles>().LinesBackAsync(held.Take, ct);
        return read.Known ? Answer.Of(held.Wait(reportProven)) : Answer.CantTell<ClosingWait>(read.CantTell ?? "no answer");
    }
}
