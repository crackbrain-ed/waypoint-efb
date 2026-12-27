using WayPoint.Core.Plugins;
using System.Text.Json.Nodes;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>K1.1: the setup view and the lines of Flows for every scenario, as a page gets them, from a first start to everything on.</summary>
public sealed class PinnedSetupTests
{
    /// <summary>Invented. Only its last four may ever be seen.</summary>
    internal const string Key = "11111111-2222-3333-4444-5555aaaabbbb|MarkerKeyThatIsInNoPinMARKER9999";

    [Fact]
    public async Task A_first_start() => await Check("setup-first", null, _ => Task.CompletedTask);

    [Fact]
    public async Task Everything_off() => await Check("setup-off", PinnedRun.Everything with
    {
        StartTools = false, CloseTools = false, BriefFigures = false, ChartsButton = false, KeepAwake = false, AppVersions = false, CloseToTray = false, StartWithWindows = true,
        Notifications = new(false, false, false, false, false, false, false, false, false, Sound: false),
    }, _ => Task.CompletedTask);

    [Fact]
    public async Task Everything_on_with_a_key_and_an_app_of_the_pilots() => await Check("setup-on", PinnedRun.Everything with
    {
        MakePlan = true, BookForMe = true, FileForMe = true, ConnectForMe = true, HandleTracker = true, SubmitReport = true, BackUp = true,
        KeepOnTop = true, CreditCeiling = 1234, BriefFigures = true,
    }, run => run.AddApps());

    private static async Task Check(string name, SetupSettings? settings, Func<PinnedRun, Task> before)
    {
        await using var run = await PinnedRun.Start(settings, new MemoryKeys(name == "setup-on" ? SecretKey.Parse(Key) : null));
        await before(run);
        PinnedFile.Check(name, Masked(await run.Get("/api/setup")));
    }

    /// <summary>The version is drawn at random with every save. The identifiers are "set", as a pin names none.</summary>
    internal static JsonNode Masked(JsonNode setup)
    {
        setup["version"] = "drawn at random";
        foreach (var secret in new[] { "identifier", "vatsimId", "airlineSite" }) setup[secret] = setup[secret] is null ? "not set" : "set";
        // The start options of an added app are shown on the PC alone; the pin says only that they are.
        foreach (var app in (setup["apps"]?["groups"]?.AsArray() ?? []).SelectMany(g => g!["apps"]!.AsArray()))
            if (app!["options"] is { } options) app["options"] = options.GetValue<string>().Length > 0 ? "set" : "not set";
        return setup;
    }
}
