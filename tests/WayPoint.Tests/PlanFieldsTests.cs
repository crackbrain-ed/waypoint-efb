using WayPoint.Core.Plans;
using WayPoint.Core.Session;
using WayPoint.Tests.Plugins;

namespace WayPoint.Tests;

public class PlanFieldsTests
{
    [Fact]
    public void The_address_holds_the_same_pairs_as_the_fields_and_reads_as_before()
    {
        var full = new FlightValues(
            V("XEXA"), V("XEXB"), V("XTWN"), V("X-EXMP"), V("XMP"), V("123"), V("XMP123"), V("2026-01-10T09:05:00Z"), V("offline"));
        Assert.Equal("https://dispatch.simbrief.com/options/custom?orig=XEXA&dest=XEXB&type=XTWN&reg=X-EXMP&airline=XMP&fltnum=123&callsign=XMP123&deph=09&depm=05&static_id=wp-1",
            SimBriefPlugged.Prefill(full, "wp-1").AbsoluteUri);
        Assert.Equal(SimBriefAddress.Names, SimBriefPlugged.Making.Sent(full, "wp-1").Select(f => f.Name));

        var partial = full with { AircraftType = V(null), DepartureTime = V(null) };
        var sent = SimBriefPlugged.Making.Sent(partial, "wp-1");
        Assert.Equal(SimBriefPlugged.Prefill(partial, "wp-1").Query.TrimStart('?'), string.Join('&', sent.Select(f => $"{f.Name}={f.Sent}")));
        Assert.DoesNotContain(sent, f => f.Name is "type" or "deph" or "depm");

    }

    private static readonly FlightValues Whole = new(
        V("XEXA"), V("XEXB"), V("XTWN"), V("X-EXMP"), V("XMP"), V("123"), V("XMP123"), V("2026-01-10T09:05:00Z"), V("offline"));

    private static FlightValue V(string? v) => new(v, ValueSource.Pilot, null);

    /// <summary>What comes of the plugin's declaration beside what the core made itself in 1.0.12, with and without each value.</summary>
    [Fact]
    public void Every_address_and_every_field_is_what_the_core_made_itself()
    {
        FlightValues[] all =
        [
            Whole, Whole with { AircraftType = V(null) }, Whole with { Registration = V("A B&C+é") }, Whole with { Airline = V(null), FlightNumber = V(null) },
            Whole with { Callsign = V("XMP 12&static_id=x") }, Whole with { DepartureTime = V(null) }, Whole with { DepartureTime = V("not a time") },
            Whole with { DepartureTime = V("2026-01-10T01:05:00+02:00") }, Whole with { Destination = V(null) },
        ];
        foreach (var values in all)
            foreach (var airframe in new[] { null, "1000_2000" })
            {
                // Whose word a value is was not kept by the old one; it goes to no page.
                Assert.Equal(SimBriefAddress.Sent(values, "wp_1", airframe), SimBriefPlugged.Making.Sent(values, "wp_1", airframe).Select(f => f with { Source = null }));
                Assert.Equal(SimBriefAddress.Prefill(values, "wp_1", airframe).AbsoluteUri, SimBriefPlugged.Prefill(values, "wp_1", airframe).AbsoluteUri);
            }
        Assert.Equal(SimBriefAddress.StaticId("0e8a8522-d191-4760-9d0a-123456789abc"), PlanTag.Of("0e8a8522-d191-4760-9d0a-123456789abc"));
    }

    [Theory]
    [InlineData("orig", "XEXA", " xexa ", true)]
    [InlineData("reg", "X-EXMP", "XEXMP", false)]
    [InlineData("callsign", "XMP123", "XMP124", false)]
    [InlineData("deph", "09", "9", true)]
    [InlineData("depm", "05", "5", true)]
    [InlineData("deph", "09", "+9", false)]
    [InlineData("depm", "05", "", false)]
    [InlineData("static_id", "wp-1", "WP-1", false)]
    [InlineData("static_id", "wp-1", " wp-1", false)]
    [InlineData("static_id", "wp-1", "wp-1", true)]
    public void A_shown_value_matches(string name, string sent, string shown, bool matches) =>
        Assert.Equal(matches, new PlanField(name, name, sent, SimBriefPlugged.Making.Sent(Whole, "wp-1").Single(f => f.Name == name).Holds).Matches(shown));
}
