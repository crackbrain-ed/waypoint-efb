using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Tests.Plugins;

/// <summary>X37 on the record types, and the contracts' neutral words.</summary>
public sealed class HandOverTests
{
    private static readonly (Type Record, string[] Fields)[] HandOvers =
    [
        (typeof(PlanningHandOver), ["From", "To", "AircraftType", "Registration", "Airframe", "Callsign", "AirlineCode", "FlightNumber", "DepartsHour", "DepartsMinute", "Tag"]),
        (typeof(FilingHandOver), ["Callsign", "AircraftType", "From", "To", "Alternate", "Level", "OffBlock", "Route", "Equipment", "Transponder", "Speed", "Enroute", "Endurance", "PersonsOnBoard", "Remarks"]),
        (typeof(BookingHandOver), ["From", "To", "Registration", "Callsign", "DepartsAt", "Network"]),
        (typeof(SendingHandOver), ["Booking", "NetworkKey"]),
    ];

    private static readonly Type[] PlainTypes = [typeof(string), typeof(int?), typeof(DateTimeOffset?), typeof(TimeSpan?)];

    private static readonly Regex OfThePilot = new("member|pilot|user|account|name|mail|secret|token|key|password|cookie|session|position|lat|lon", RegexOptions.IgnoreCase);

    /// <summary>A field that is added to a hand-over is a decision about what one service may learn from another.</summary>
    [Fact]
    public void Each_hand_over_holds_the_listed_fields_and_no_other()
    {
        var types = typeof(IPlugin).Assembly.GetTypes().Where(t => t.Name.EndsWith("HandOver") && t.Namespace == typeof(IPlugin).Namespace);
        Assert.Equal(HandOvers.Select(h => h.Record.Name).Order(), types.Select(t => t.Name).Order());
        foreach (var (record, fields) in HandOvers)
        {
            Assert.True(record.IsSealed, record.Name);
            Assert.Equal(fields, record.GetProperties().Select(p => p.Name));
            // Plain values: nothing leads on to what another service answered.
            Assert.All(record.GetProperties(), p => Assert.Contains(p.PropertyType, PlainTypes));
            Assert.Equal(record == typeof(SendingHandOver) ? ["NetworkKey"] : [], record.GetProperties().Select(p => p.Name).Where(n => OfThePilot.IsMatch(n)));
        }
    }

    /// <summary>Each goes to one receiving action, so no service gets the record made for another.</summary>
    [Fact]
    public void Each_hand_over_goes_to_one_action_of_one_role()
    {
        var taken = typeof(IAct).Assembly.GetTypes().Where(t => t.IsInterface && t.IsAssignableTo(typeof(IAct))).SelectMany(t => t.GetMethods())
            .SelectMany(m => m.GetParameters()).Select(p => p.ParameterType).Where(t => t.Name.EndsWith("HandOver")).ToList();
        Assert.Equal(HandOvers.Select(h => h.Record.Name).Order(), taken.Select(t => t.Name).Order());
    }

    /// <summary>One service's own word for a thing: a contract that has one fits that service alone.</summary>
    private static readonly Regex OwnWords = new(
        @"\bcid\b|\bvid\b|static[ _]?id|request[ _]?id|\bofp\b|prefile|pirep|whazzup|datafeed|navlog|acars|phoenix|userid|\bfir\b|tracon|\bvatusa\b", RegexOptions.IgnoreCase);

    [Fact]
    public void The_contracts_use_no_service_s_own_words()
    {
        static bool Own(string text) => OwnWords.IsMatch(Regex.Replace(text, "(?<=[a-z])(?=[A-Z])", " "));
        var folder = Path.Combine(PluginScanTests.Root(), "src", "WayPoint.Core", "Plugins");
        var files = Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        Assert.Empty(files.Where(f => Own(File.ReadAllText(f))).Select(Path.GetFileName));
        Assert.All(new[] { "string Cid", "PilotCid", "string? StaticId", "the static id", "RequestId", "PrefileAsync" }, planted => Assert.True(Own(planted), planted));
    }
}
