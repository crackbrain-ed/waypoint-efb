using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>One SetupView per state of the first run and Connections. The web tests render these files.</summary>
public sealed class SetupViewTests
{
    private sealed class Memory : ISettingsStore
    {
        private SetupSettings _held = Plans.Off with { StartTools = true };
        public SetupSettings Load() => _held;
        public bool Save(SetupSettings settings) { _held = settings; return true; }
    }

    private sealed class Source : IPlanReads
    {
        public Task<PlanAnswer> ReadByIdAsync(PlannerId id, string staticId, CancellationToken ct) => throw new NotSupportedException();

        public Task<PlanAnswer> ReadLatestAsync(PlannerId id, CancellationToken ct) =>
            Task.FromResult<PlanAnswer>(Plans.Read("matching.json"));
    }

    /// <summary>An invented PC: one app on, one of the pilot's own, one the sim starts itself and one running.</summary>
    private static async Task<AppsView> Apps(SetupService setup, TimeProvider clock)
    {
        var pc = new FixedApps(WayPoint.App.Services.KnownApps);
        const string atmos = @"C:\ExampleApps\REX\Atmos.exe";
        pc.Put(atmos, "REX Atmos Core");
        pc.Listed.Add(new("REX Atmos Core", atmos, ""));
        var parts = new AppsParts(pc, pc, pc, pc, pc, pc, pc, new FixedProgramWatch(), clock);
        var apps = new AppsService(parts, setup, new FixedProgramDetector(Support.Programs));
        await apps.ScanAsync();
        await setup.ClosingAsync(true, setup.View().Version);
        await setup.StartingAsync(true, setup.View().Version);
        Assert.Equal(AppResult.Ok, await apps.ChangeAsync("volanta", new(true, AppMoment.BeforeSim, null), setup.View().Version));
        await apps.ChangeAsync("volanta", new(null, null, true), setup.View().Version);
        Assert.Equal(AppResult.Ok, await apps.ChangeAsync("rex-atmos-core", new(true, null, null), setup.View().Version));
        var own = (await apps.ChoicesAsync("installed")).Apps.Single(a => a.Name == "Example Tool").Id;
        Assert.Equal(AppResult.Ok, await apps.ChangeAsync(own, new(true, null, null), setup.View().Version));
        pc.SimList = """<?xml version="1.0"?><SimBase.Document><Launch.Addon><Name>Navmap</Name><Path>C:\ExampleApps\Little Navmap\LittleNavmap.exe</Path></Launch.Addon></SimBase.Document>""";
        await apps.ScanAsync();
        pc.Run(@"C:\ExampleApps\Discord\Discord.exe");
        return apps.View(true);
    }

    [Theory]
    [InlineData("welcome")]
    [InlineData("scenarios")]
    [InlineData("found")]
    [InlineData("identifier")]
    [InlineData("identifier-skipped")]
    [InlineData("done")]
    [InlineData("done-skipped")]
    [InlineData("connections")]
    [InlineData("connections-change")]
    [InlineData("connections-make-plan")]
    [InlineData("connections-skipped")]
    [InlineData("vatsim-found")]
    [InlineData("vatsim-identifier")]
    [InlineData("vatsim-identifier-skipped")]
    [InlineData("vatsim-done")]
    [InlineData("vatsim-done-skipped")]
    [InlineData("vatsim-connections")]
    [InlineData("vamsys-identifier")]
    [InlineData("vamsys-identifier-skipped")]
    [InlineData("vamsys-connections")]
    [InlineData("vamsys-done")]
    [InlineData("vamsys-connections-book")]
    [InlineData("vamsys-connections-pegasus")]
    [InlineData("apps")]
    public async Task The_setup_view_matches_the_file(string file)
    {
        // "vatsim-…" is the same step of the first run with the VATSIM scenario chosen and vPilot and Pegasus ticked.
        var airline = file.StartsWith("vamsys-", StringComparison.Ordinal);
        var vatsim = airline || file.StartsWith("vatsim-", StringComparison.Ordinal);
        var name = airline ? file["vamsys-".Length..] : vatsim ? file["vatsim-".Length..] : file;
        var clock = new ManualClock();
        var setup = new SetupService(new Memory(), new PlanReader(new Source()), new FixedProgramDetector(Support.Programs), clock);
        var skipped = name.EndsWith("skipped", StringComparison.Ordinal);
        if (name is not "welcome") await setup.ScenariosAsync(
            airline ? [Tools.VamsysVatsim, Tools.VamsysOffline, Tools.JustFly] : vatsim ? [Tools.SimBriefVatsim, Tools.SimBriefOffline, Tools.JustFly] : [Tools.SimBriefOffline, Tools.JustFly], setup.View().Version);
        if (name is not ("welcome" or "scenarios" or "found"))
        {
            await setup.ToolsAsync(
                vatsim ? ["msfs2024", "gsx", "any2gsx", "activeSky", "vpilot", "pegasus"] : ["msfs2024", "gsx", "any2gsx", "activeSky"], setup.View().Version);
            if (skipped && !vatsim) await setup.SkipSimBriefAsync(setup.View().Version);
            else await setup.SimBriefAsync("example-pilot", setup.View().Version, ReadReason.FirstRunProof, default);
            if (vatsim && skipped) await setup.SkipVatsimAsync(setup.View().Version);
            else if (vatsim) await setup.VatsimAsync("9000001", setup.View().Version);
            if (airline && skipped) await setup.SkipAirlineAsync(setup.View().Version);
            else if (airline) await setup.AirlineAsync("airline.example", setup.View().Version);
        }
        if (name.StartsWith("done", StringComparison.Ordinal) || name.StartsWith("connections", StringComparison.Ordinal) || name == "apps")
            await setup.DoneAsync(false, setup.View().Version);
        if (name == "connections-make-plan") await setup.MakePlanAsync(true, setup.View().Version);
        if (name == "connections-book") await setup.BookForMeAsync(true, setup.View().Version);
        if (name == "connections-pegasus")
        {
            await setup.TrackerAsync(true, setup.View().Version);
            await setup.TrackerSubmitAsync(true, setup.View().Version);
        }
        var view = setup.View();
        if (name == "apps") view = view with { Apps = await Apps(setup, clock) };
        // As the server sends them: with the apps in their place.
        if (name == "apps") view = view with { Flows = setup.Flows(AppsFacts.None with { Apps = setup.Settings.Apps! }) };
        if (name == "apps") view = view with { Version = setup.View().Version, Closing = setup.View().Closing };
        var node = JsonSerializer.SerializeToNode(view, Snapshot.Json)!;
        // Random per save, so the file carries a fixed text.
        node["version"] = "example-version";
        StageSnapshotTests.Matches("setup", file, node);
    }
}
