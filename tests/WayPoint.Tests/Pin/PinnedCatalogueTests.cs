using WayPoint.Core.Plugins;
using System.Text.Json.Nodes;
using WayPoint.Core.RealWorld;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>K2b: the catalogue of the plugins as a page on this PC gets it, at a first start and with everything on.</summary>
public sealed class PinnedCatalogueTests
{
    [Fact]
    public async Task A_first_start() => await Check("catalogue-first", null);

    [Fact]
    public async Task Everything_on_with_a_key() => await Check("catalogue-on", PinnedRun.Everything with
    {
        MakePlan = true, BookForMe = true, FileForMe = true, ConnectForMe = true, HandleTracker = true, SubmitReport = true, CreditCeiling = 1234,
    });

    private static async Task Check(string name, SetupSettings? settings)
    {
        await using var run = await PinnedRun.Start(settings, new MemoryKeys(settings is null ? null : SecretKey.Parse(PinnedSetupTests.Key)));
        var answer = await run.Get("/api/plugins");
        // The identifiers are "set", as a pin names none.
        foreach (var setting in answer["plugins"]!.AsArray().SelectMany(p => p!["settings"]?.AsArray() ?? []))
            if (setting!["kind"]!.GetValue<string>() == "account" && setting["value"] is not null) setting["value"] = "set";
        // A plugin's own version goes up with each release: held to its manifest here, and to one number in the file.
        foreach (var plugin in answer["plugins"]!.AsArray())
        {
            Assert.Equal(Support.BuiltIns().Find(plugin!["id"]!.GetValue<string>())!.Manifest!.Version, plugin["version"]!.GetValue<string>());
            plugin["version"] = "1.0.0";
        }
        PinnedFile.Check(name, answer);
    }
}
