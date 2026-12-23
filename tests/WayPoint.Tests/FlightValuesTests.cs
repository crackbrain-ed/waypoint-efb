using WayPoint.Core.Aircraft;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public class FlightValuesTests
{
    private static readonly StartInfo Typed = new(Tools.SimBriefVatsim, "XEXA", "XEXB", T0);
    private static readonly AircraftText Sim = new("ATCCOM.AC_MODEL_XTWN.0.text", "EXAMPLE", "X-EXMP", "XMP", "123");
    private static PlanSummary Plan => Plans.Read("matching.json").Plan;

    private static IEnumerable<FlightValue> Slots(FlightValues v) =>
        [v.Departure, v.Destination, v.AircraftType, v.Registration, v.Airline, v.FlightNumber, v.Callsign, v.DepartureTime, v.Network];

    [Fact]
    public void Every_slot_has_a_value_and_a_source_or_a_reason()
    {
        foreach (var v in new[] { FlightValues.Resolve(null, null, null), FlightValues.Resolve(Typed, Sim, Plan), FlightValues.Resolve(Typed, new(null, null, "", "Example Airways", "x"), Plan) })
            Assert.All(Slots(v), s => Assert.True((s.Value is not null && s.Source is not null && s.Reason is null)
                || (s.Value is null && s.Source is null && s.Reason is not null)));
    }

    [Fact]
    public void The_sim_comes_before_the_plan()
    {
        var v = FlightValues.Resolve(Typed, Sim, Plan);
        Assert.Equal(("XTWN", ValueSource.Sim), (v.AircraftType.Value, v.AircraftType.Source));
        Assert.Equal(("X-EXMP", ValueSource.Sim), (v.Registration.Value, v.Registration.Source));
        Assert.Equal(("XMP", "123"), (v.Airline.Value, v.FlightNumber.Value));
        Assert.Equal(("XMP123", ValueSource.Sim), (v.Callsign.Value, v.Callsign.Source));
        Assert.Equal(("XEXA", ValueSource.Pilot), (v.Departure.Value, v.Departure.Source));
    }

    [Fact]
    public void The_plan_fills_what_the_sim_cant_tell_with_the_sims_reason_when_neither_has_it()
    {
        var v = FlightValues.Resolve(Typed, new(null, null, "", "Example Airways", null), Plan);
        Assert.Equal(("XX-EXA", ValueSource.Plan), (v.Registration.Value, v.Registration.Source));
        Assert.Equal(("XMP", ValueSource.Plan), (v.Airline.Value, v.Airline.Source));
        Assert.Equal(("XAMPLE1", ValueSource.Plan), (v.Callsign.Value, v.Callsign.Source));

        var none = FlightValues.Resolve(Typed, new(null, null, "", "Example Airways", "12345"), null);
        Assert.Equal(("empty", "notUsable", "notUsable", "notRead"), (none.Registration.Reason, none.Airline.Reason, none.FlightNumber.Reason, none.Callsign.Reason));
        Assert.Equal("notRead", none.AircraftType.Reason);
    }

    [Fact]
    public void A_callsign_is_never_built_from_mixed_sources()
    {
        var v = FlightValues.Resolve(Typed, new(null, null, null, "XMP", null), Plan);
        Assert.Equal(("XAMPLE1", ValueSource.Plan), (v.Callsign.Value, v.Callsign.Source));
        Assert.Equal(("XMP", ValueSource.Sim), (v.Airline.Value, v.Airline.Source));
    }

    [Fact]
    public void The_departure_time_is_the_plans()
    {
        Assert.Equal("noSource", FlightValues.Resolve(Typed, Sim, null).DepartureTime.Reason);
        var time = FlightValues.Resolve(Typed, Sim, Plan).DepartureTime;
        Assert.Equal(("2026-01-10T10:03:00Z", ValueSource.Plan), (time.Value, time.Source));
    }

    [Fact]
    public void The_network_follows_the_scenario()
    {
        Assert.Equal("vatsim", FlightValues.Resolve(Typed, null, null, null, Roles.Of(Typed.Scenario)).Network.Value);
        Assert.Equal("offline", FlightValues.Resolve(Typed with { Scenario = Tools.SimBriefOffline }, null, null, null, Roles.Of(Tools.SimBriefOffline)).Network.Value);
        Assert.Equal("vatsim", FlightValues.Resolve(Typed with { Scenario = Tools.VamsysVatsim }, null, null, null, Roles.Of(Tools.VamsysVatsim)).Network.Value);
        Assert.Equal("offline", FlightValues.Resolve(Typed with { Scenario = Tools.VamsysOffline }, null, null, null, Roles.Of(Tools.VamsysOffline)).Network.Value);
        Assert.Equal("notChosen", FlightValues.Resolve(Typed with { Scenario = Tools.JustFly, To = null }, null, null, null, Roles.Of(Tools.JustFly)).Network.Reason);
        Assert.Equal(("notTyped", "notChosen"), (FlightValues.Resolve(null, null, null).Departure.Reason, FlightValues.Resolve(null, null, null).Network.Reason));
    }

    [Fact]
    public void Fill_keeps_what_is_known()
    {
        var known = FlightValues.Resolve(Typed, Sim, null);
        var other = FlightValues.Resolve(Typed, new(null, null, "Y-OTHR", "ABC", "9"), Plan);
        var late = FlightValues.Resolve(Typed, null, null).Fill(other);
        Assert.Equal("Y-OTHR", late.Registration.Value);
        var filled = known.Fill(other);
        Assert.Equal(("X-EXMP", "XMP123"), (filled.Registration.Value, filled.Callsign.Value));
        Assert.Equal("2026-01-10T10:03:00Z", filled.DepartureTime.Value);
    }

    private static readonly FlightPick Pick = new("X-EXMP", "XTWN", null, new DateTimeOffset(2026, 1, 10, 11, 0, 0, TimeSpan.Zero));

    [Fact]
    public void A_loaded_aircraft_that_is_not_the_picked_one_gives_nothing()
    {
        foreach (var other in new AircraftText?[] { Sim with { Id = "Y-OTHR" }, Sim with { Id = null }, null })
        {
            var v = FlightValues.Resolve(Typed, other, Plan, Pick);
            Assert.NotEqual(ValueSource.Sim, v.Airline.Source);
            Assert.NotEqual(ValueSource.Sim, v.FlightNumber.Source);
            Assert.Equal(ValueSource.Plan, v.Airline.Source);
        }
        Assert.Equal(AircraftText.NotUsable, FlightValues.Resolve(Typed, Sim with { Id = "Y-OTHR" }, null, Pick).Airline.Reason);
        Assert.Equal(FlightValues.NotRead, FlightValues.Resolve(Typed, null, null, Pick).Airline.Reason);
        var same = FlightValues.Resolve(Typed, Sim with { Id = "x-exmp" }, null, Pick);
        Assert.Equal(("XMP", ValueSource.Sim), (same.Airline.Value, same.Airline.Source));
    }

    [Fact]
    public void The_pick_comes_before_the_sim_and_the_plan()
    {
        var v = FlightValues.Resolve(Typed, Sim with { Id = "Y-OTHR" }, Plan, Pick with { Callsign = "ABC12" });
        Assert.Equal(("X-EXMP", "XTWN", "ABC12", "ABC", "12"), (v.Registration.Value, v.AircraftType.Value, v.Callsign.Value, v.Airline.Value, v.FlightNumber.Value));
        Assert.All(new[] { v.Registration, v.AircraftType, v.Callsign, v.Airline, v.FlightNumber, v.DepartureTime }, s => Assert.Equal(ValueSource.Pilot, s.Source));
        Assert.Equal("2026-01-10T11:00:00Z", v.DepartureTime.Value);
        Assert.All(Slots(FlightValues.Resolve(Typed, Sim, Plan, Pick)), s => Assert.True((s.Value is null) == (s.Reason is not null)));
    }
}
