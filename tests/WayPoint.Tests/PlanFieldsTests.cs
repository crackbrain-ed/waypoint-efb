using WayPoint.Core.Plans;
using WayPoint.Core.Session;

namespace WayPoint.Tests;

public class PlanFieldsTests
{
    [Fact]
    public void The_address_holds_the_same_pairs_as_the_fields_and_reads_as_before()
    {
        var full = new FlightValues(
            V("XEXA"), V("XEXB"), V("XTWN"), V("X-EXMP"), V("XMP"), V("123"), V("XMP123"), V("2026-01-10T09:05:00Z"), V("offline"));
        Assert.Equal("https://dispatch.simbrief.com/options/custom?orig=XEXA&dest=XEXB&type=XTWN&reg=X-EXMP&airline=XMP&fltnum=123&callsign=XMP123&deph=09&depm=05&static_id=wp-1",
            SimBriefAddress.Prefill(full, "wp-1").AbsoluteUri);
        Assert.Equal(SimBriefAddress.Names, SimBriefAddress.Sent(full, "wp-1").Select(f => f.Name));

        var partial = full with { AircraftType = V(null), DepartureTime = V(null) };
        var sent = SimBriefAddress.Sent(partial, "wp-1");
        Assert.Equal(SimBriefAddress.Prefill(partial, "wp-1").Query.TrimStart('?'), string.Join('&', sent.Select(f => $"{f.Name}={f.Sent}")));
        Assert.DoesNotContain(sent, f => f.Name is "type" or "deph" or "depm");

        static FlightValue V(string? v) => new(v, ValueSource.Pilot, null);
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
        Assert.Equal(matches, new PlanField(name, name, sent).Matches(shown));
}
