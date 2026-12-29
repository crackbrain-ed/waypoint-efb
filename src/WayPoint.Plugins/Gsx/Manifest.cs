using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins.Gsx;

public sealed class GsxPlugin : IPlugin, IGroundHandling
{
    public PluginManifest Manifest { get; } = new("gsx", "GSX", PluginKind.App, "1.0.17", PluginManifest.CurrentContract, "truck", "sand",
        "Boarding, refuelling and pushback progress.")
    {
        WhenOff = "Not read and not started. Its values say so.",
        Capabilities = [Capability.SimRead, Capability.InstallRead, Capability.ProgramClose],
        Program = new("couatl64_MSFS2024")
        {
            Close = 20,
            Key = new(RegistryRoot.Machine, @"SOFTWARE\WOW6432Node\Fsdreamteam\GSX Pro"), Via = "starts with the sim",
            // Its record is its maker's installer's, which has other add-ons too: it says where the file is, not that GSX is there.
            Record = new(RecordBy.NameStart, "FSDreamTeam Universal Installer"), Files = [new(FolderRoot.Install, ["couatl64"])],
        },
        Variables =
        [
            new("refuel", "L:FSDT_GSX_REFUELING_STATE", "number", 0, 65535) { FixtureField = "gsxRefuel" },
            new("boarding", "L:FSDT_GSX_BOARDING_STATE", "number", 0, 65535) { FixtureField = "gsxBoarding" },
            new("boarded", "L:FSDT_GSX_NUMPASSENGERS_BOARDING_TOTAL", "number", 0, 65535) { FixtureField = "gsxBoarded" },
            // The cargo while boarding runs: expected, not seen live yet.
            new("cargo", "L:FSDT_GSX_BOARDING_CARGO_PERCENT", "number", 0, 100) { FixtureField = "gsxCargo" },
            new("catering", "L:FSDT_GSX_CATERING_STATE", "number", 0, 65535) { FixtureField = "gsxCatering" },
            // It goes from running back to not called and was never seen to say "done".
            new("pushback", "L:FSDT_GSX_DEPARTURE_STATE", "number", 0, 65535) { FixtureField = "gsxPushback" },
        ],
    };

    /// <summary>An absent variable reads 0: that is no state, and no percent.</summary>
    public Answer<HandlingStatus> Read(OwnValues own)
    {
        var boarding = State(own.Whole("boarding"));
        return Answer.Of(new HandlingStatus(State(own.Whole("refuel")), boarding)
        {
            Boarded = own.Whole("boarded") is >= 0 and var boarded ? boarded : null,
            CargoPercent = boarding == HandlingState.Running && own.Whole("cargo") is >= 1 and <= 100 and var cargo ? cargo : null,
            Catering = State(own.Whole("catering")),
            Pushback = State(own.Whole("pushback")),
        });
    }

    private static HandlingState? State(int? number) => number switch
    {
        1 => HandlingState.NotCalled,
        2 => HandlingState.NotAvailable,
        3 => HandlingState.Bypassed,
        4 => HandlingState.Called,
        5 => HandlingState.Running,
        6 => HandlingState.Done,
        _ => null,
    };
}
