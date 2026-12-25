using System.Text.RegularExpressions;
using WayPoint.Core.Airports;

namespace WayPoint.Tests;

/// <summary>
/// The page's table of drawn cities (src/web/src/ui/lib/skyline.ts, plan 1.0.12 V2, risk 2): every airport in it is in the
/// shipped airport directory, named for that city and close to it. A field that only borrows the name keeps the airfield.
/// </summary>
public sealed partial class SkylineTableTests
{
    // Each drawn city: the word the directory names it by, and its centre.
    private static readonly Dictionary<string, (string Name, double Lat, double Lon)> Cities = new()
    {
        ["sofia"] = ("Sofia", 42.6977, 23.3219),
        ["frankfurt"] = ("Frankfurt", 50.1109, 8.6821),
        ["cologne"] = ("Cologne", 50.9375, 6.9603),
        ["athens"] = ("Athens", 37.9838, 23.7275),
    };

    private const double MaxKm = 35;

    [GeneratedRegex(@"^  ([A-Z]{4}): 'sky-([a-z]+)',\r?$", RegexOptions.Multiline)]
    private static partial Regex Row();

    [GeneratedRegex(@"SKYLINES[^=]*= Object\.freeze\(\{(?<rows>[^}]*)\}\)")]
    private static partial Regex Table();

    private static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        return root!.FullName;
    }

    private static List<(string Code, string City)> Rows()
    {
        var text = File.ReadAllText(Path.Combine(Root(), "src", "web", "src", "ui", "lib", "skyline.ts"));
        var table = Table().Match(text);
        Assert.True(table.Success, "the table is in skyline.ts");
        var body = table.Groups["rows"].Value;
        var rows = Row().Matches(body).Select(m => (m.Groups[1].Value, m.Groups[2].Value)).ToList();
        // Every line of the table is read: none is skipped by a different spelling.
        Assert.Equal(body.Split('\n').Count(l => l.Trim().Length > 0), rows.Count);
        return rows;
    }

    private static double Km(double lat1, double lon1, double lat2, double lon2)
    {
        static double Rad(double d) => d * Math.PI / 180;
        var a = Math.Pow(Math.Sin(Rad(lat2 - lat1) / 2), 2) + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Pow(Math.Sin(Rad(lon2 - lon1) / 2), 2);
        return 2 * 6371 * Math.Asin(Math.Sqrt(a));
    }

    [Fact]
    public void Every_airport_of_the_table_is_in_the_shipped_directory_with_its_city()
    {
        var airports = AirportDirectory.Shipped();
        var rows = Rows();
        Assert.NotEmpty(rows);
        Assert.Equal(rows.Count, rows.Select(r => r.Code).Distinct().Count());
        foreach (var (code, city) in rows)
        {
            Assert.True(Cities.TryGetValue(city, out var c), $"{code}: {city} is a drawn city");
            var airport = airports.Find(code);
            Assert.True(airport is not null, $"{code} is in the shipped directory");
            Assert.True($"{airport!.City} {airport.Name}".Contains(c.Name, StringComparison.OrdinalIgnoreCase),
                $"{code}: the directory names it for {c.Name} ({airport.City}, {airport.Name})");
            Assert.True(airport.Lat is not null && airport.Lon is not null, $"{code} has a place");
            var km = Km(c.Lat, c.Lon, airport.Lat!.Value, airport.Lon!.Value);
            Assert.True(km <= MaxKm, $"{code} is {km:0} km from {c.Name}");
        }
    }

    [Fact]
    public void Every_drawn_city_has_an_airport_and_a_drawing()
    {
        var rows = Rows();
        var drawings = File.ReadAllText(Path.Combine(Root(), "design-system", "skylines.js"));
        foreach (var city in Cities.Keys)
        {
            Assert.Contains(rows, r => r.City == city);
            Assert.Contains($"S.{city} =", drawings);
        }
    }

    [Fact]
    public void A_field_that_only_borrows_the_name_is_far_from_the_city()
    {
        // Frankfurt-Hahn is named for Frankfurt in the directory, about 100 km away: the check above would refuse it.
        var hahn = AirportDirectory.Shipped().Find("EDFH");
        Assert.NotNull(hahn);
        var f = Cities["frankfurt"];
        Assert.True(Km(f.Lat, f.Lon, hahn.Lat!.Value, hahn.Lon!.Value) > MaxKm);
        Assert.DoesNotContain(Rows(), r => r.Code == "EDFH");
    }
}
