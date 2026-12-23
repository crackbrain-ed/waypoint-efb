using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Airports;
using WayPoint.Core.Lock;
using WayPoint.Core.Plans;
using WayPoint.Core.Session;

namespace WayPoint.Tests;

public sealed class AirportDirectoryTests
{
    // Invented airports in the generator's own format.
    private const string Sample = """
        # wayPoint airports from OurAirports (ourairports.com/data), Public Domain. Source date 2026-01-01. 6 airports.
        # countries
        XA	Exampleland
        XB	Ötherland
        # airports: icao iata name city country lat lon type(L large, M medium, S small, W seaplane base)
        XEXA	EXA	Example International Airport	Exampleton	XA	-35	-25	L
        XEXB		Harbour Field	Exampleton	XA	-35.1	-24.9	S
        XEXC	EXC	Sofía Vasil Field	Sofía	XB	10	20	M
        XEXD		Lakeside Seaplane Base	Lakeside	XB	11	21	W
        XEXE	EXE	Exampleton Regional	Farway	XA	12	22	M
        EXAA		Code Start Strip	Nowhere	XA	1	2	S

        """;

    internal static AirportDirectory Read(string text = Sample)
    {
        var buffer = new MemoryStream();
        using (var gz = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
            gz.Write(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\n")));
        buffer.Position = 0;
        return AirportDirectory.Read(buffer);
    }

    private static string Codes(IEnumerable<Airport> found) => string.Join(' ', found.Select(a => a.Icao));

    [Fact]
    public void The_loader_reads_the_header_countries_and_every_field()
    {
        var airports = Read();
        Assert.Equal(6, airports.Count);
        Assert.Contains("Source date 2026-01-01", airports.Source);
        var a = airports.Find("xexa")!;
        Assert.Equal(new Airport("XEXA", "EXA", "Example International Airport", "Exampleton", "XA", "Exampleland", -35, -25, 0), a);
        Assert.Null(airports.Find("XEXB")!.Iata);
        Assert.Equal("Ötherland", airports.Find("XEXC")!.CountryName);
    }

    [Fact]
    public void The_shipped_file_is_in_the_build_and_holds_real_airports()
    {
        var airports = AirportDirectory.Shipped();
        Assert.True(airports.Count > 10_000);
        Assert.Contains("OurAirports", airports.Source);
        Assert.Contains("Public Domain", airports.Source);
        Assert.Equal("LBSF", airports.Search("SOF")[0].Icao);
        Assert.Equal("Sofia", airports.Find("LBSF")!.City);
    }

    [Fact]
    public void Search_puts_the_exact_ICAO_code_first_then_the_IATA_code()
    {
        var airports = Read();
        Assert.Equal("XEXA", airports.Search("xexa")[0].Icao);
        Assert.Equal("XEXC", airports.Search("EXC")[0].Icao);
        // EXAA is a code that starts so; the IATA code EXA comes before it.
        var exa = airports.Search("exa");
        Assert.Equal("XEXA", exa[0].Icao);
        Assert.Contains(exa, a => a.Icao == "EXAA");
    }

    [Fact]
    public void Search_finds_a_name_or_a_city_that_starts_with_it_before_one_that_holds_it_larger_airports_first()
    {
        var airports = Read();
        // Exampleton is the city of two and the start of one more's name; the large one first.
        Assert.Equal("XEXA XEXE XEXB", Codes(airports.Search("Exampleton")));
        Assert.Equal("XEXB", Codes(airports.Search("harbour")));
        Assert.Equal("XEXD", Codes(airports.Search("seaplane")));
        // Contains, from three letters: "ampleton" is inside Exampleton.
        Assert.Equal("XEXA XEXE XEXB", Codes(airports.Search("ampleton")));
    }

    [Fact]
    public void Search_ignores_case_and_accents_both_ways_and_finds_a_country()
    {
        var airports = Read();
        Assert.Equal("XEXC", Codes(airports.Search("sofia")));
        Assert.Equal("XEXC", Codes(airports.Search("SOFÍA")));
        Assert.Equal("XEXC", Codes(airports.Search("vasil")));
        Assert.Equal("XEXC XEXD", Codes(airports.Search("otherland")));
    }

    [Fact]
    public void Search_gives_at_most_eight_and_nothing_for_nothing()
    {
        var many = new StringBuilder("# x\n# countries\n# airports\n");
        for (var i = 0; i < 20; i++) many.Append($"XQ{(char)('A' + i)}A\t\tSame Name {i}\tTown\tXA\t1\t2\tS\n");
        var airports = Read(many.ToString());
        Assert.Equal(8, airports.Search("same").Count);
        Assert.Empty(airports.Search(""));
        Assert.Empty(airports.Search("   "));
        Assert.Empty(airports.Search("zzzz"));
    }

    [Fact]
    public void An_unknown_code_has_no_name_and_is_never_guessed()
    {
        var airports = Read();
        Assert.Null(airports.Find("XQQQ"));
        Assert.Null(airports.Find(null));
        var names = AirportView.Names(airports, "XEXA,XQQQ, xexb ,bad!");
        Assert.Equal(["XEXA", "XEXB"], names.Keys.Order());
        Assert.Empty(AirportView.Names(null, "XEXA"));
    }

    [Fact]
    public void A_plans_name_wins_and_a_plans_airport_the_file_lacks_is_added()
    {
        var airports = Read();
        airports.Learn("XEXA", "Example Intl");
        airports.Learn("XQZZ", "Example Harbour Intl");
        airports.Learn("XEXB", "  ");
        Assert.Equal("Example Intl", airports.Find("XEXA")!.Name);
        Assert.Equal("Exampleton", airports.Find("XEXA")!.City);
        Assert.Equal("Harbour Field", airports.Find("XEXB")!.Name);
        Assert.Equal("Example Harbour Intl", airports.Find("XQZZ")!.Name);
        Assert.Equal("XQZZ", airports.Search("xqzz")[0].Icao);
        Assert.Contains("XQZZ", Codes(airports.Search("harbour")));
    }

    [Fact]
    public void Near_holds_every_airport_of_the_file_within_the_distance()
    {
        var airports = Read();
        Assert.Equal(["XEXA"], airports.Near(-35, -25, 5));
        // Between XEXA and XEXB, about 4 nm from each: both, no pick.
        Assert.Equal(["XEXA", "XEXB"], airports.Near(-35.05, -24.95, 5).Order());
        Assert.Empty(airports.Near(-30, -25, 5));
        // A plan's airport the file lacks has no position here.
        airports.Learn("XQZZ", "Example Harbour Intl");
        Assert.Equal(["XEXA"], airports.Near(-35, -25, 5));
    }

    [Fact]
    public void An_airport_placed_at_zero_zero_is_never_near()
    {
        // XEXD's 0, 0 is the file's placeholder; XEXC, a little off it, is a place.
        var airports = Read("# x\n# countries\nXA\tExampleland\n# airports\n"
            + "XEXD\t\tExample Field\tExampleton\tXA\t0\t0\tS\n"
            + "XEXC\t\tExample Strip\tExampleton\tXA\t0.01\t0\tS\n");
        Assert.Equal(["XEXC"], airports.Near(0, 0, 5));
        Assert.NotNull(airports.Find("XEXD"));
    }

    private static JsonElement Answer(object? value) => JsonSerializer.SerializeToElement(value, Snapshot.Json);
    private static string Fields(JsonElement airport) => string.Join(' ', airport.EnumerateObject().Select(p => p.Name));
    private const string Named = "icao iata name city country", Placed = Named + " lat lon";

    [Fact]
    public void Three_airports_of_the_file_answer_with_their_positions()
    {
        var names = Answer(AirportView.Names(Read(), "XEXA,XEXB,XEXC"));
        foreach (var (code, lat, lon) in new[] { ("XEXA", -35.0, -25.0), ("XEXB", -35.1, -24.9), ("XEXC", 10.0, 20.0) })
        {
            var a = names.GetProperty(code);
            Assert.Equal((lat, lon), (a.GetProperty("lat").GetDouble(), a.GetProperty("lon").GetDouble()));
        }
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("12", "")]
    [InlineData("", "22")]
    [InlineData("0", "0")]
    [InlineData("NaN", "22")]
    [InlineData("91", "22")]
    [InlineData("12", "181")]
    public void An_airport_without_a_position_answers_without_the_two_fields(string lat, string lon)
    {
        var airports = Read($"# x\n# countries\nXA\tExampleland\n# airports\nXEXD\t\tExample Field\tExampleton\tXA\t{lat}\t{lon}\tS\n");
        Assert.Equal(Named, Fields(Answer(AirportView.Names(airports, "XEXD")).GetProperty("XEXD")));
    }

    [Fact]
    public void An_airport_on_the_equator_or_the_prime_meridian_keeps_its_position()
    {
        var airports = Read("# x\n# countries\n# airports\nXEXA\t\tA\t\tXA\t0\t20\tS\nXEXB\t\tB\t\tXA\t10\t0\tS\n");
        foreach (var a in Answer(AirportView.Names(airports, "XEXA,XEXB")).EnumerateObject()) Assert.Equal(Placed, Fields(a.Value));
    }

    [Fact]
    public void A_plans_airport_the_file_lacks_answers_without_a_position_and_a_plans_name_keeps_the_files()
    {
        var airports = Read();
        airports.Learn("XQZZ", "Example Harbour Intl");
        airports.Learn("XEXA", "Example Intl");
        var names = Answer(AirportView.Names(airports, "XQZZ,XEXA"));
        Assert.Equal(Named, Fields(names.GetProperty("XQZZ")));
        Assert.Equal(-35, names.GetProperty("XEXA").GetProperty("lat").GetDouble());
    }

    [Fact]
    public void A_search_in_the_shipped_file_stays_small_and_quick()
    {
        var airports = AirportDirectory.Shipped();
        string Ask(string q) => JsonSerializer.Serialize(airports.Search(q).Select(AirportView.Of), Snapshot.Json);
        Ask("warm up");
        var clock = Stopwatch.StartNew();
        // What a hand types on the way to a city: every letter asks again.
        foreach (var q in new[] { "am", "ams", "amst", "amste", "inter", "san", "field", "zz", "united", "airport" })
        {
            var answer = Ask(q);
            Assert.InRange(JsonDocument.Parse(answer).RootElement.GetArrayLength(), 0, 8);
            Assert.InRange(answer.Length, 2, 4_000);
        }
        // Ten asks; the page waits 150 ms after a letter before each.
        Assert.InRange(clock.ElapsedMilliseconds, 0, 1_500);
    }

    [Fact]
    public async Task Both_routes_answer_the_position_and_no_other_new_field_and_a_locked_call_gets_nothing()
    {
        await using var host = await Host.Start(parted: p => p with { Airports = Read() });
        string[] paths = ["/api/airports?q=xexa", "/api/airports/names?codes=XEXA"];
        var found = JsonDocument.Parse(await host.Http.GetStringAsync(paths[0])).RootElement;
        var names = JsonDocument.Parse(await host.Http.GetStringAsync(paths[1])).RootElement;
        foreach (var a in new[] { Assert.Single(found.EnumerateArray()), names.GetProperty("XEXA") })
        {
            Assert.Equal(Placed, Fields(a));
            Assert.Equal((-35.0, -25.0), (a.GetProperty("lat").GetDouble(), a.GetProperty("lon").GetDouble()));
        }

        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(Pins.NewPin(), null, null)).Result);
        host.Lock.LockAll();
        foreach (var path in paths)
        {
            using var refused = await host.Http.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
            var text = await refused.Content.ReadAsStringAsync();
            foreach (var secret in new[] { "XEXA", "Exampleton", "\"lat\"", "\"lon\"" }) Assert.DoesNotContain(secret, text);
        }
    }

    [Fact]
    public void A_plan_reads_the_names_of_its_airports()
    {
        var airport = WayPoint.Core.Recording.SavedAirport.Read("""{"icao_code":"XEXA","pos_lat":"-35","pos_long":"-25","name":"Example Intl"}""");
        Assert.Equal("Example Intl", airport!.Name);
        Assert.Null(WayPoint.Core.Recording.SavedAirport.Read("""{"icao_code":"XEXA"}""")!.Name);
    }
}
