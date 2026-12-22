using WayPoint.Tests.Plugins;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

public sealed class StartOfferTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 10, 10, 0, 0, TimeSpan.Zero);
    private static readonly AircraftTypes Table = Plugins.SimBriefPlugged.Types;
    private static readonly AircraftModel Neo = new("XTW_NEO", null, "XTWN");
    private static readonly AircraftModel Tagged = new("XTW_2X", "XTW", null);

    private static InstalledLivery L(string r, AircraftModel m) => new(r, m);
    private static InstalledAircraft Installed(params InstalledLivery[] l) => new(ScanState.Read, l);

    [Fact]
    public void The_earlier_source_wins()
    {
        var loaded = new AircraftText("ATCCOM.AC_MODEL_XTWN.0.text", null, "X-EXMP", null, null);
        var offer = StartOffer.Build(loaded, Installed(L("X-EXMQ", Tagged), L("X-EXMP", Neo)), AircraftMemory.Empty, Table, Now, new("X-EXMP", "A320"));
        Assert.Equal(["X-EXMP", "X-EXMQ"], offer.Aircraft.Select(a => a.Registration));
        Assert.Equal(("sim", "XTWN", "found"), (offer.Aircraft[0].Source, offer.Aircraft[0].AircraftType, offer.Aircraft[0].TypeFrom));
    }

    [Fact]
    public void A_type_the_earlier_cant_tell_is_filled_from_the_later()
    {
        var loaded = new AircraftText(null, null, "X-EXMP", null, null);
        var offer = StartOffer.Build(loaded, Installed(L("X-EXMP", Neo)), AircraftMemory.Empty, Table, Now, null);
        var one = Assert.Single(offer.Aircraft);
        Assert.Equal(("sim", "XTWN", "found"), (one.Source, one.AircraftType, one.TypeFrom));
    }

    [Fact]
    public void A_loaded_aircraft_without_a_registration_is_not_offered()
    {
        var memory = AircraftMemory.Empty with { Callsign = "XMP1" };
        var offer = StartOffer.Build(new(null, null, " ", null, null), Installed(L("X-EXMP", Neo)), memory, Table, Now, new("X-EXML", "A320"));
        Assert.Equal([("X-EXML", "last", "A320", "remembered"), ("X-EXMP", "livery", "XTWN", "found")],
            offer.Aircraft.Select(a => (a.Registration, a.Source, a.AircraftType!, a.TypeFrom!)));
        Assert.Equal(("XMP1", ScanState.Read), (offer.Callsign, offer.Scan));
        Assert.Equal(new DateTimeOffset(2026, 1, 10, 10, 40, 0, TimeSpan.Zero), offer.DepartureTime);
        Assert.Equal(Table.Codes, offer.Types);
    }

    [Theory]
    [InlineData("A320")]
    [InlineData(null)]
    public void The_sim_then_the_last_flown_then_known_types_then_the_rest_each_once(string? simAndLastType)
    {
        // X-EXMY and X-EXMZ have no type wayPoint can tell; the two on top stay there whether theirs can be told or not.
        var unknown = Tagged with { RequiredTags = "OTHER" };
        var installed = Installed(L("X-EXMZ", unknown), L("x-exmd", Neo), L("X-EXMB", Neo), L("X-EXMY", unknown), L("X-EXMS", unknown), L("X-EXML", unknown));
        var offer = StartOffer.Build(new(null, null, "X-EXMS", null, null), installed,
            AircraftMemory.Empty, Table, Now, new("X-EXML", simAndLastType));
        Assert.Equal(["X-EXMS", "X-EXML", "X-EXMB", "x-exmd", "X-EXMY", "X-EXMZ"], offer.Aircraft.Select(a => a.Registration));
    }

    [Fact]
    public void Names_come_along_the_first_one_of_a_registration_winning()
    {
        var installed = Installed(L("X-EXMP", Neo), L("X-EXMP", Neo) with { Livery = "Blue", Airline = "Example Airways" },
            L("X-EXMP", Neo) with { Livery = "Red", Airline = "Other" });
        var one = Assert.Single(StartOffer.Build(new(null, null, "X-EXMP", null, null), installed, AircraftMemory.Empty, Table, Now, null).Aircraft);
        Assert.Equal(("Blue", "Example Airways"), (one.Livery, one.Airline));
    }

    [Fact]
    public void A_remembered_type_comes_by_registration_then_by_model()
    {
        var key = StartRemembered.KeyOf(Tagged);
        var memory = AircraftMemory.Empty with
        {
            TypeByRegistration = new Dictionary<string, string> { ["X-EXMQ"] = "A321" },
            TypeByModel = new Dictionary<string, string> { [key] = "A319" },
        };
        var offer = StartOffer.Build(null, Installed(L("X-EXMQ", Tagged), L("X-EXMS", Tagged), L("X-EXMT", Tagged with { RequiredTags = "OTHER" })), memory, Table, Now, null);
        Assert.Equal([("A321", "remembered"), ("A319", "remembered"), (null, null)], offer.Aircraft.Select(a => (a.AircraftType, a.TypeFrom)));
    }

    [Fact]
    public void The_liverys_airline_code_and_the_airlines_flown_for_come_along()
    {
        var flown = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase) { ["X-EXMQ"] = ["XMP"] };
        var installed = Installed(L("X-EXMP", Neo) with { AirlineCode = "XMP" }, L("X-EXMQ", Neo), L("X-EXMR", Neo) with { AirlineCode = "XMP" },
            L("X-EXMR", Neo) with { AirlineCode = "YMP" });
        var offer = StartOffer.Build(null, installed, AircraftMemory.Empty, Table, Now, null, flown);
        // X-EXMR has two liveries of different airlines: can't tell.
        Assert.Equal([("X-EXMP", "XMP", null), ("X-EXMQ", null, "XMP"), ("X-EXMR", null, null)],
            offer.Aircraft.Select(a => (a.Registration, a.AirlineCode, a.FlownFor?.Single())));
    }

    [Fact]
    public void Nothing_found_gives_an_empty_list_with_the_scan_state()
    {
        var offer = StartOffer.Build(null, InstalledAircraft.Of(ScanState.NotFound), AircraftMemory.Empty, Table, Now, null);
        Assert.Equal((ScanState.NotFound, 0), (offer.Scan, offer.Aircraft.Count));
    }
}
