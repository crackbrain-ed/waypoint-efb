using System.Net;
using System.Text.Json;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Plans;
using WayPoint.Core.Reset;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Tests.Plugins;

namespace WayPoint.Tests;

/// <summary>The SimBrief profiles offered for an aircraft: read from SimBrief's list, kept a day, remembered per aircraft.</summary>
public sealed class SimBriefProfilesTests : IDisposable
{
    private sealed class Source : IProfileSource
    {
        public string? Text = File.ReadAllText(ExampleList);
        public int Reads;
        public Task<ProfilesRead> ReadAsync(CancellationToken ct) { Reads++; return SimBriefPlugged.Listed(Text); }
    }

    private static string ExampleList => Path.Combine(AppContext.BaseDirectory, "fixtures", "simbrief", "airframes.json");

    private readonly TempFolder _folder = new();
    private readonly Source _source = new();
    private readonly ManualClock _clock = new();
    private readonly List<string> _log = [];

    public void Dispose() => _folder.Dispose();

    private ProfileShelf Shelf() => new(_source, _folder.Path, "simbrief", _clock, _log.Add);
    private string Cache => Path.Combine(_folder.Path, "simbrief-profiles.json");

    private static IReadOnlyList<AirframeProfile> Example => SimBriefPlugged.Listed(File.ReadAllText(ExampleList)).GetAwaiter().GetResult().All!;

    [Fact]
    public void Profiles_for_MSFS_and_those_that_name_no_sim_are_offered_the_other_sims_and_the_default_are_not()
    {
        var offered = AirframeProfile.For(Example, "XTWN");
        Assert.Equal(["10_1001", "10_1002", "12_1006"], offered.Select(p => p.Id));
        Assert.Contains(offered, p => p.Name == "Example Twin, high gross weight");
        Assert.Empty(AirframeProfile.For(Example, "XONE"));
        Assert.Empty(AirframeProfile.For(Example, "XNIL"));
    }

    [Fact]
    public void A_profile_under_another_SimBrief_type_is_found_by_both_names()
    {
        // SimBrief's type XJTF is for aircraft whose ICAO type is XJTL.
        Assert.Equal(["30_3001"], AirframeProfile.For(Example, "XJTF").Select(p => p.Id));
        var jets = AirframeProfile.For(Example, "XJTL");
        Assert.Equal(19, jets.Count);
        Assert.Contains(jets, p => p.Id == "30_3001");
    }

    [Fact]
    public async Task A_press_reads_a_young_list_again_and_one_that_fails_keeps_the_copy_and_its_time()
    {
        var shelf = Shelf();
        var read = (await shelf.ReadAsync(default)).ReadAt;
        _clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal((read, 1), ((await shelf.ReadAsync(default)).ReadAt, _source.Reads));
        var again = await shelf.ReadAsync(default, again: true);
        Assert.Equal((_clock.GetUtcNow(), true, 2), (again.ReadAt, again.Answered, _source.Reads));
        _source.Text = null;
        _clock.Advance(TimeSpan.FromMinutes(5));
        var failed = await shelf.ReadAsync(default, again: true);
        Assert.Equal((again.ReadAt, false, again.All.Count, 3), (failed.ReadAt, failed.Answered, failed.All.Count, _source.Reads));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"XTWN":{"airframes":5}}""")]
    public async Task A_broken_list_is_no_list(string text)
    {
        Assert.Null((await SimBriefPlugged.Listed(text)).All);
        _source.Text = text;
        var kept = await Shelf().ReadAsync(default);
        Assert.Null(kept.ReadAt);
        Assert.Empty(kept.All);
        Assert.False(File.Exists(Cache));
    }

    [Fact]
    public async Task It_is_fetched_once_a_day_and_a_restart_uses_the_copy()
    {
        var shelf = Shelf();
        Assert.NotNull((await shelf.ReadAsync(default)).ReadAt);
        await shelf.ReadAsync(default);
        _clock.Advance(TimeSpan.FromHours(23));
        Assert.NotEmpty((await Shelf().ReadAsync(default)).All);
        Assert.Equal(1, _source.Reads);
        _clock.Advance(TimeSpan.FromHours(2));
        await Shelf().ReadAsync(default);
        Assert.Equal(2, _source.Reads);
    }

    [Fact]
    public async Task Without_an_answer_the_old_copy_serves_and_the_next_try_waits()
    {
        await Shelf().ReadAsync(default);
        _clock.Advance(TimeSpan.FromDays(3));
        foreach (var bad in new[] { null, "<html>" })
        {
            _source.Text = bad;
            var shelf = Shelf();
            var before = _source.Reads;
            var kept = await shelf.ReadAsync(default);
            Assert.Equal((true, 22), (kept.ReadAt is not null, kept.All.Count));
            await shelf.ReadAsync(default);
            Assert.Equal(before + 1, _source.Reads);
            _clock.Advance(ProfileShelf.RetryAfter);
            await shelf.ReadAsync(default);
            Assert.Equal(before + 2, _source.Reads);
        }
    }

    [Fact]
    public async Task Without_an_answer_and_without_a_copy_it_cannot_be_read()
    {
        _source.Text = null;
        Assert.Null((await Shelf().ReadAsync(default)).ReadAt);
        // A damaged copy is no copy.
        File.WriteAllText(Cache, "{\"at\":\"2026-01-10T10:00:00Z\",\"profiles\":[{\"id\":\"../x\"}]}");
        Assert.Null((await Shelf().ReadAsync(default)).ReadAt);
    }

    private static StartRemembered Sent(string registration, string type, string? profile) =>
        new(new(registration, type), "XMP1", null) { Profile = profile };

    [Fact]
    public void The_choice_is_kept_per_registration_and_the_type_answers_for_a_new_one()
    {
        var file = new AircraftMemoryFile(_folder.Path, _log.Add);
        file.Update(Sent("X-EXMP", "XTWN", "10_1001"));
        file.Update(Sent("X-EXMQ", "XTWN", AircraftMemory.DefaultProfile));
        // A Start that had no list to choose from leaves both alone.
        file.Update(Sent("X-EXMP", "XTWN", null));
        var memory = file.Load()!;
        Assert.Equal("10_1001", memory.ProfileFor("X-EXMP", "XTWN"));
        Assert.Equal(AircraftMemory.DefaultProfile, memory.ProfileFor("X-EXMQ", "XTWN"));
        Assert.Equal(AircraftMemory.DefaultProfile, memory.ProfileFor("X-NEWT", "XTWN"));
        Assert.Null(memory.ProfileFor("X-NEWT", "XONE"));
    }

    [Fact]
    public void A_file_of_an_older_wayPoint_is_read_and_one_without_profiles_is_written_as_before()
    {
        var path = Path.Combine(_folder.Path, "aircraft.json");
        File.WriteAllText(path, """{"callsign":"XMP1","typeByRegistration":{"X-EXMP":"XTWN"},"typeByModel":{}}""");
        var file = new AircraftMemoryFile(_folder.Path, _log.Add);
        Assert.Equal("XTWN", file.Load()!.TypeByRegistration["X-EXMP"]);
        Assert.Null(file.Load()!.ProfileFor("X-EXMP", "XTWN"));
        file.Update(Sent("X-EXMQ", "XONE", null));
        Assert.DoesNotContain("profile", File.ReadAllText(path), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_reset_of_the_settings_forgets_the_choices_the_list_and_the_saved_airframes_and_keeps_the_aircraft()
    {
        var file = new AircraftMemoryFile(_folder.Path, _log.Add);
        file.Update(Sent("X-EXMP", "XTWN", "10_1001"));
        await Shelf().ReadAsync(default);
        new SavedAirframesFile(_folder.Path, "simbrief", _log.Add).Save("example-pilot", [new("9_9", "My twin")]);
        Assert.Empty(new FolderReset(_folder.Path).Run(ResetKind.Settings).Failed);
        Assert.Null(file.Load()!.ProfileFor("X-EXMP", "XTWN"));
        Assert.Equal("XTWN", file.Load()!.TypeByRegistration["X-EXMP"]);
        Assert.Equal(["aircraft.json"], Directory.EnumerateFiles(_folder.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void Saved_airframes_belong_to_one_pilot()
    {
        var file = new SavedAirframesFile(_folder.Path, "simbrief", _log.Add);
        file.Save("example-pilot", [new("9_9", "My twin")]);
        Assert.Equal("9_9", Assert.Single(file.Load("example-pilot")).Value);
        Assert.Empty(file.Load("another-pilot"));
        Assert.Empty(file.Load(null));
        file.Save("example-pilot", []);
        Assert.False(File.Exists(Path.Combine(_folder.Path, "simbrief-airframes.json")));
    }

    // In the program.

    private static async Task<JsonElement> Offered(Host host, string type, string registration)
    {
        using var answer = await host.Http.GetAsync($"/api/simbrief/profiles?type={type}&registration={registration}");
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        return JsonDocument.Parse(await answer.Content.ReadAsStringAsync()).RootElement;
    }

    private static object Request(string registration, string? airframe, bool keep = true) => new
    {
        scenario = Tools.SimBriefOffline, from = "XEXA", to = "XEXB", registration, aircraftType = "XTWN", callsign = "XMP123",
        departureTime = "11:00", airframe, keepProfile = keep,
    };

    [Fact]
    public async Task The_chosen_profile_is_sent_as_the_type_named_on_the_flight_and_offered_again()
    {
        using var folder = new TempFolder();
        var pages = new ScriptedPages();
        await using (var host = await Host.Start(new QuietSource(), folder: folder, pages: pages))
        {
            await host.SetUp();
            var offered = await Offered(host, "XTWN", "X-EXMP");
            Assert.Equal(("ready", 3), (offered.GetProperty("state").GetString(), offered.GetProperty("listed").GetArrayLength()));
            var state = await host.Ok("/api/flights", Request("X-EXMP", "10_1001"));
            Assert.Contains("type=10_1001&", pages.Window.Request.Start.Query);
            Assert.Equal("Example Works Twin (MSFS) - Passenger", state.GetProperty("flight").GetProperty("simBriefProfile").GetString());
            Assert.Equal(CommandResult.Ok, (await host.Cancel(state.GetProperty("flight").GetProperty("id").GetString()!)).Result);
        }
        await using var again = await Host.Start(new QuietSource(), folder: folder, pages: pages);
        foreach (var registration in new[] { "X-EXMP", "X-NEWT" })
            Assert.Equal("10_1001", (await Offered(again, "XTWN", registration)).GetProperty("remembered").GetString());
        // Nothing chosen: the plain type, as ever.
        var plain = await again.Ok("/api/flights", Request("X-EXMP", null));
        Assert.Contains("type=XTWN&", pages.Window.Request.Start.Query);
        Assert.False(plain.GetProperty("flight").TryGetProperty("simBriefProfile", out _));
    }

    [Fact]
    public async Task The_pilots_own_airframes_are_read_while_the_window_is_open_and_kept_until_the_name_changes()
    {
        using var folder = new TempFolder();
        var pages = new ScriptedPages();
        await using (var host = await Host.Start(new QuietSource(), folder: folder, pages: pages))
        {
            await host.SetUp();
            await host.Ok("/api/flights", Request("X-EXMP", null));
            // SimBrief's page lists the public ones among them.
            pages.Window.Airframes.AddRange([("10_1001", "Example Works Twin (MSFS) - Passenger"), ("77_7", "My own twin X-SAVD XTWN")]);
            await host.Until(_ => File.Exists(Path.Combine(folder.Path, "replay", "simbrief-airframes.json")));
            var saved = Assert.Single((await Offered(host, "XTWN", "X-EXMP")).GetProperty("saved").EnumerateArray());
            Assert.Equal("77_7", saved.GetProperty("id").GetString());
        }
        await using var again = await Host.Start(new QuietSource(), folder: folder, pages: pages);
        Assert.Single((await Offered(again, "XTWN", "X-EXMP")).GetProperty("saved").EnumerateArray());
        // A question may come before what is told behind the change: here that is never told.
        again.Airframes.Changed = () => { };
        await again.Setup("simbrief", new { value = "another-pilot", from = "connections" });
        Assert.Empty((await Offered(again, "XTWN", "X-EXMP")).GetProperty("saved").EnumerateArray());
        Assert.False(File.Exists(Path.Combine(folder.Path, "replay", "simbrief-airframes.json")));
    }

    [Fact]
    public async Task A_type_that_is_none_is_refused()
    {
        await using var host = await Host.Start(new QuietSource(), pages: new ScriptedPages());
        using var answer = await host.Http.GetAsync("/api/simbrief/profiles?type=../x");
        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
    }
}
