using System.Drawing;
using System.Drawing.Imaging;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Lock;
using WayPoint.Core.Plans;
using WayPoint.Core.Recording;
using WayPoint.Core.Session;
using WayPoint.Core.Setup;
using WayPoint.Core.Stages;
using WayPoint.Core.Replay;
using WayPoint.Core.Sim;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

/// <summary>A flight that climbed long enough for its stage to be known, then lost the sim.</summary>
internal sealed class LostInClimb : ISimSource
{
    public SimSourceKind Kind => SimSourceKind.Replay;
    public TimeProvider Clock => TimeProvider.System;

    public async Task RunAsync(System.Threading.Channels.ChannelWriter<SimSignal> sink, CancellationToken ct)
    {
        var start = Clock.GetUtcNow().AddSeconds(-90);
        sink.TryWrite(new SimConnected(start, "Example sim"));
        for (var t = 0; t < 80; t++) sink.TryWrite(new SimSampled(start.AddSeconds(t), Air(2000 + t * 35, t)));
        sink.TryWrite(new SimClosed(start.AddSeconds(80)));
        await Task.Delay(Timeout.Infinite, ct);
    }
}

public sealed class WallpaperTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private static byte[] Jpeg(int width = 64, int height = 40)
    {
        using var picture = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using (var canvas = Graphics.FromImage(picture)) canvas.Clear(Color.Teal);
        using var stream = new MemoryStream();
        picture.Save(stream, ImageFormat.Jpeg);
        return stream.ToArray();
    }

    private string Folder => Path.Combine(_folder.Path, "wallpapers");
    private string[] Files => Directory.Exists(Folder) ? Directory.GetFiles(Folder).Select(f => Path.GetFileName(f)).Order().ToArray() : [];
    private WallpaperStore Pictures() => new(_folder.Path, null);

    private SetupService Service(ISettingsStore? settings = null, WallpaperStore? pictures = null) =>
        new(settings ?? new JsonSettingsStore(_folder.Path, _ => { }), new PlanReader(new NoSimBrief(), _ => { }),
            new FixedProgramDetector(Support.Programs)) { Wallpapers = pictures ?? Pictures() };

    private sealed class Failing : ISettingsStore
    {
        public bool Fail;
        private SetupSettings _held = SetupSettings.Empty;
        public SetupSettings Load() => _held;
        public bool Save(SetupSettings settings) { if (Fail) return false; _held = settings; return true; }
    }

    private static string Version(SetupService setup) => setup.View().Version;

    private SetupSettings Read(string json)
    {
        File.WriteAllText(Path.Combine(_folder.Path, "settings.json"), json);
        return new JsonSettingsStore(_folder.Path, _ => { }).Load()!;
    }

    private const string Before = """{"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{"gsx":true},"keepOnTop":true""";

    private static Snapshot SnapshotOf(SetupSettings settings)
    {
        using var rig = new Rig(setup: settings);
        return rig.Now;
    }

    [Fact]
    public void Settings_from_before_open_with_everything_kept_and_no_wallpaper()
    {
        var read = Read(Before + "}");
        Assert.True(read.Stored && read.KeepOnTop && read.Tools["gsx"]);
        Assert.Null(read.Wallpaper);
        Assert.False(JsonSerializer.SerializeToElement(SnapshotOf(read), Snapshot.Json).TryGetProperty("wallpaper", out _));
    }

    [Theory]
    [InlineData("""{"picture":"dusk-city","strength":500,"tint":"pink"}""", "dusk-city", 90, "theme")]
    [InlineData("""{"picture":"../settings","strength":-4,"tint":null}""", null, 0, "theme")]
    [InlineData("""{"picture":"0123456789abcdef0123456789abcdef","tint":"violet"}""", "0123456789abcdef0123456789abcdef", 45, "violet")]
    [InlineData("""{"picture":"0123456789ABCDEF0123456789ABCDEF"}""", null, 45, "theme")]
    public void What_is_out_of_bounds_in_the_file_is_cleaned_and_the_rest_stands(string wallpaper, string? picture, int strength, string tint)
    {
        var read = Read(Before + ",\"wallpaper\":" + wallpaper + "}");
        Assert.True(read.KeepOnTop);
        Assert.Equal((picture, strength, tint), (read.Wallpaper!.Picture, read.Wallpaper.Strength, read.Wallpaper.Tint));
    }

    [Fact]
    public void A_file_from_before_the_aircraft_reads_ShowAircraft_true()
    {
        var read = Read(Before + ",\"wallpaper\":{\"picture\":\"dusk-city\",\"strength\":30}}");
        Assert.True(read.Wallpaper!.ShowAircraft);
    }

    [Fact]
    public void ShowAircraft_false_round_trips_through_the_store()
    {
        var json = JsonSerializer.Serialize(SetupSettings.Empty with { Wallpaper = new("dusk-city", 30, "blue", false, false) }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Contains("\"showAircraft\":false", json);
        Assert.False(JsonSerializer.Deserialize<SetupSettings>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.Wallpaper!.ShowAircraft);
    }

    [Fact]
    public void A_file_from_before_the_panels_reads_100_tips_on_and_movement_on()
    {
        var read = Read(Before + ",\"wallpaper\":{\"picture\":\"dusk-city\",\"strength\":30}}");
        Assert.Equal((100, true, false), (read.Wallpaper!.PanelOpacity, read.Wallpaper.ShowTips, read.Wallpaper.ReduceMotion));
        Assert.False(JsonSerializer.SerializeToElement(SnapshotOf(read), Snapshot.Json).TryGetProperty("look", out _));
    }

    [Theory]
    [InlineData(10, 70)]
    [InlineData(250, 100)]
    [InlineData(85, 85)]
    public void Panel_opacity_out_of_range_in_the_file_is_clamped_on_read(int stored, int clamped) =>
        Assert.Equal(clamped, Wallpapers.Clean(new WallpaperSettings(PanelOpacity: stored)).PanelOpacity);

    [Fact]
    public async Task A_post_with_panelOpacity_65_is_refused_and_nothing_is_written()
    {
        var setup = Service();
        await setup.WallpaperAsync("dusk-city", null, null, null, null, Version(setup));
        var before = Version(setup);
        Assert.Equal(SetupResult.BadPanel, await setup.WallpaperAsync(null, null, null, null, null, before, panelOpacity: 65));
        Assert.Equal(SetupResult.BadPanel, await setup.WallpaperAsync(null, null, null, null, null, before, panelOpacity: 82));
        Assert.Equal(before, Version(setup));
        Assert.Equal(100, setup.View().Wallpaper.PanelOpacity);
    }

    [Fact]
    public async Task A_post_with_showTips_alone_keeps_the_other_fields()
    {
        var setup = Service();
        await setup.WallpaperAsync("dusk-city", 30, "blue", null, null, Version(setup), panelOpacity: 80);
        Assert.Equal(SetupResult.Ok, await setup.WallpaperAsync(null, null, null, null, null, Version(setup), showTips: false));
        var view = setup.View().Wallpaper;
        Assert.Equal(("dusk-city", 30, "blue", 80, false), (view.Picture, view.Strength, view.Tint, view.PanelOpacity, view.ShowTips));
    }

    [Theory]
    [InlineData("dusk-city", "dusk-city")]
    [InlineData("chart-lines", "chart-lines")]
    [InlineData("no-such", null)]
    public void An_old_id_stays_itself_and_an_unknown_id_becomes_no_picture(string id, string? kept) =>
        Assert.Equal(kept, Wallpapers.Clean(new WallpaperSettings(id)).Picture);

    [Fact]
    public void Shipped_ids_equal_the_keys_of_slots_json()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        var slots = JsonDocument.Parse(File.ReadAllText(Path.Combine(root!.FullName, "design-system", "wallpapers", "slots.json")));
        Assert.Equal(slots.RootElement.EnumerateObject().Select(p => p.Name), Wallpapers.Shipped);
    }

    [Fact]
    public async Task A_post_with_showAircraft_alone_is_accepted_and_keeps_the_other_fields()
    {
        await using var host = await Host.Start(new QuietSource());
        await host.Setup("wallpaper", new { picture = "dusk-city", strength = 20, tint = "amber" });
        var after = await host.Setup("wallpaper", new { showAircraft = false });
        Assert.Equal("""{"picture":"dusk-city","strength":20,"tint":"amber","plainInFlight":false,"showAircraft":false,"own":[],"panelOpacity":100,"showTips":true,"reduceMotion":false}""",
            after.GetProperty("wallpaper").GetRawText());
    }

    private static SetupSettings With(bool plain, string? picture = "golden-coast") =>
        SetupSettings.Empty with { Wallpaper = new(picture, 30, "blue", plain) };

    /// <summary>The stage and whether a picture shows, after every signal of the example flight.</summary>
    private List<(FlightStage? Stage, bool Shown)> Flown(SetupSettings settings)
    {
        using var rig = new Rig(setup: settings);
        var seen = new List<(FlightStage?, bool)>();
        foreach (var signal in Example().Signals(TimeSpan.Zero))
        {
            rig.Session.Handle(signal);
            rig.Session.Tick(signal.At);
            var snapshot = rig.Session.Snapshot(signal.At);
            seen.Add((snapshot.Flight is null ? null : snapshot.Stage.Id, snapshot.Wallpaper is not null));
        }
        return seen;
    }

    [Fact]
    public void Plain_in_flight_hides_the_picture_from_off_blocks_to_on_blocks()
    {
        var seen = Flown(With(true)).Where(s => s.Stage is not null).ToList();
        foreach (var stage in new[] { FlightStage.Prepare, FlightStage.OnStand })
            Assert.All(seen.Where(s => s.Stage == stage), s => Assert.True(s.Shown, $"{stage}"));
        foreach (var stage in new[] { FlightStage.TaxiOut, FlightStage.Climb, FlightStage.Cruise, FlightStage.Descent, FlightStage.Approach, FlightStage.TaxiIn })
        {
            Assert.Contains(seen, s => s.Stage == stage);
            Assert.All(seen.Where(s => s.Stage == stage), s => Assert.False(s.Shown, $"{stage}"));
        }
        Assert.Contains(seen, s => s.Stage == FlightStage.Prepare);
        Assert.Contains(seen, s => s.Stage == FlightStage.OnStand);
    }

    [Fact]
    public void With_the_switch_off_the_picture_shows_in_every_stage()
    {
        var seen = Flown(With(false));
        Assert.All(seen, s => Assert.True(s.Shown));
        Assert.Contains(seen, s => s.Stage == FlightStage.Cruise);
    }

    [Fact]
    public void The_snapshot_carries_the_picture_as_it_is_to_be_drawn()
    {
        Assert.Equal(new WallpaperView("golden-coast", false, 30, "blue", true), SnapshotOf(With(true)).Wallpaper);
        var own = new string('a', 32);
        Assert.Equal(new WallpaperView(own, true, 30, "blue", true), SnapshotOf(With(true, own)).Wallpaper);
        Assert.Null(SnapshotOf(With(true, null)).Wallpaper);
    }

    [Fact]
    public void A_flight_picked_up_in_the_air_is_plain()
    {
        using var rig = new Rig(setup: With(true));
        rig.Connect().Climb();
        Assert.NotNull(rig.Now.Flight);
        Assert.Null(rig.Now.Wallpaper);
    }

    [Fact]
    public void A_flight_picked_up_in_level_flight_is_plain_before_its_stage_is_known()
    {
        using var rig = new Rig(setup: With(true));
        rig.Connect().Level(30);
        Assert.Null(rig.Now.Stage.Id);
        Assert.Null(rig.Now.Wallpaper);
    }

    [Fact]
    public void A_cancelled_flight_shows_the_picture_again()
    {
        using var rig = new Rig(setup: With(true));
        rig.Connect().Parked();
        Assert.Equal(CommandResult.Ok, rig.Session.Start(new("justFly", "XEXA", "XEXB"), At(rig.T)));
        Assert.NotNull(rig.Now.Wallpaper);
        Assert.Equal(CommandResult.Ok, rig.Session.Cancel(rig.Id, At(rig.T)));
        Assert.NotNull(rig.Now.Wallpaper);
    }

    [Fact]
    public void A_stage_that_cant_be_told_keeps_the_last_known_answer()
    {
        using var rig = new Rig(setup: With(true));
        rig.Connect().Parked().Taxi();
        Assert.Null(rig.Now.Wallpaper);
        // A silence too long to bridge: the newest stage row is "can't tell".
        rig.T += 31 * 60;
        rig.Run(5, t => Ground(10, true, lon: -25 + t * 1e-6));
        Assert.Null(rig.Now.Stage.Id);
        Assert.Null(rig.Now.Wallpaper);
    }

    [Fact]
    public async Task A_good_picture_is_kept_under_wayPoints_own_name_and_chosen()
    {
        var setup = Service();
        var picture = Jpeg();
        Assert.Equal(SetupResult.Ok, await setup.AddWallpaperAsync(picture, Jpeg(16, 10)));
        var view = setup.View().Wallpaper;
        var id = Assert.Single(view.Own);
        Assert.True(Wallpapers.IsOwnId(id));
        Assert.Equal(id, view.Picture);
        Assert.Equal([$"{id}.jpg", $"{id}.thumb.jpg"], Files);
        Assert.Equal(picture, Pictures().Picture(id));
        Assert.Equal(["settings.json", "wallpapers"], Directory.GetFileSystemEntries(_folder.Path).Select(f => Path.GetFileName(f)).Order().ToArray());
    }

    [Fact]
    public void What_is_not_a_good_JPEG_is_refused_and_nothing_is_written()
    {
        var store = Pictures();
        var good = Jpeg();
        var large = new byte[20 * 1024 * 1024 + 1];
        good.CopyTo(large, 0);
        foreach (var (picture, thumb, expected) in new (byte[], byte[], WallpaperAdd)[]
        {
            ("just some text"u8.ToArray(), good, WallpaperAdd.NotAPicture), (Drawn.Png(16, 16, Color.Red), good, WallpaperAdd.NotAPicture),
            ([], good, WallpaperAdd.NotAPicture), (good[..12], good, WallpaperAdd.NotAPicture), (large, good, WallpaperAdd.TooLarge),
            (Jpeg(2561, 10), good, WallpaperAdd.NotAPicture), (Jpeg(10, 8193), good, WallpaperAdd.NotAPicture),
            (good, Drawn.Png(16, 16, Color.Red), WallpaperAdd.NotAPicture), (good, [.. good, .. new byte[1024 * 1024]], WallpaperAdd.TooLarge),
        })
            Assert.Equal((expected, (string?)null), store.Add(picture, thumb));
        Assert.Empty(Files);
        Assert.Equal(WallpaperAdd.Ok, store.Add(Jpeg(2560, 10), good).Result);
    }

    [Fact]
    public void Request_text_never_finds_a_file()
    {
        File.WriteAllText(Path.Combine(_folder.Path, "settings.jpg"), "x");
        File.WriteAllText(Path.Combine(_folder.Path, "settings.thumb.jpg"), "x");
        var store = Pictures();
        store.Add(Jpeg(), Jpeg());
        foreach (var id in new[] { "../settings", "..\\settings", Path.Combine(_folder.Path, "settings"), "settings", "" })
        {
            Assert.Null(store.Picture(id));
            Assert.Null(store.Thumb(id));
        }
        Assert.True(File.Exists(Path.Combine(_folder.Path, "settings.jpg")));
    }

    [Fact]
    public async Task A_seventh_picture_is_refused_also_with_two_adds_at_once()
    {
        var store = Pictures();
        var picture = Jpeg();
        for (var i = 0; i < 5; i++) Assert.Equal(WallpaperAdd.Ok, store.Add(picture, picture).Result);
        var both = await Task.WhenAll(Task.Run(() => store.Add(picture, picture).Result), Task.Run(() => store.Add(picture, picture).Result));
        Assert.Equal([WallpaperAdd.Ok, WallpaperAdd.Full], both.Order());
        Assert.Equal(6, store.Ids.Count);
        Assert.Equal(SetupResult.WallpapersFull, await Service(pictures: store).AddWallpaperAsync(picture, picture));
        Assert.Equal(12, Files.Length);
    }

    [Fact]
    public async Task When_the_settings_cant_be_saved_the_added_files_are_gone_again()
    {
        var setup = Service(new Failing { Fail = true });
        Assert.Equal(SetupResult.Unavailable, await setup.AddWallpaperAsync(Jpeg(), Jpeg()));
        Assert.Empty(Files);
        Assert.Null(setup.View().Wallpaper.Picture);
    }

    [Fact]
    public async Task Removing_the_one_in_use_goes_back_to_none_and_another_keeps_the_choice()
    {
        var setup = Service();
        await setup.AddWallpaperAsync(Jpeg(), Jpeg());
        await setup.AddWallpaperAsync(Jpeg(), Jpeg());
        var (other, inUse) = (setup.View().Wallpaper.Own.Single(i => i != setup.View().Wallpaper.Picture), setup.View().Wallpaper.Picture!);
        Assert.Equal(SetupResult.Ok, await setup.RemoveWallpaperAsync(other, Version(setup)));
        Assert.Equal(inUse, setup.View().Wallpaper.Picture);
        Assert.Equal(SetupResult.UnknownWallpaper, await setup.RemoveWallpaperAsync(other, Version(setup)));
        Assert.Equal(SetupResult.SetupChanged, await setup.RemoveWallpaperAsync(inUse, "old"));
        Assert.Equal(2, Files.Length);
        Assert.Equal(SetupResult.Ok, await setup.RemoveWallpaperAsync(inUse, Version(setup)));
        Assert.Null(setup.View().Wallpaper.Picture);
        Assert.Null(setup.Settings.Wallpaper!.Picture);
        Assert.Empty(Files);
    }

    [Fact]
    public async Task A_missing_file_reads_as_none()
    {
        var setup = Service();
        await setup.AddWallpaperAsync(Jpeg(), Jpeg());
        File.Delete(Path.Combine(Folder, setup.View().Wallpaper.Picture + ".jpg"));
        var view = setup.View().Wallpaper;
        Assert.Null(view.Picture);
        Assert.Empty(view.Own);
    }

    [Fact]
    public async Task A_picture_that_cant_be_deleted_stays_listed_and_can_be_removed_again()
    {
        var setup = Service();
        await setup.AddWallpaperAsync(Jpeg(), Jpeg());
        var id = setup.View().Wallpaper.Picture!;
        using (File.Open(Path.Combine(Folder, id + ".jpg"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(SetupResult.PictureNotRemoved, await setup.RemoveWallpaperAsync(id, Version(setup)));
            Assert.Null(setup.View().Wallpaper.Picture);
            Assert.Equal([id], setup.View().Wallpaper.Own);
        }
        Assert.Equal(SetupResult.Ok, await setup.RemoveWallpaperAsync(id, Version(setup)));
        Assert.Empty(Files);
    }

    [Fact]
    public void A_new_store_deletes_its_own_leftovers_only()
    {
        Directory.CreateDirectory(Folder);
        var (lone, loneThumb, whole) = (new string('a', 32), new string('b', 32), new string('c', 32));
        foreach (var name in new[] { $"{lone}.jpg", $"{loneThumb}.thumb.jpg", $"{whole}.jpg", $"{whole}.thumb.jpg", $"{lone}.thumb.jpg.tmp", $"{whole}.jpg.tmp", "holiday.jpg", "notes.tmp" })
            File.WriteAllText(Path.Combine(Folder, name), "x");
        var store = Pictures();
        Assert.Equal([whole], store.Ids);
        Assert.Equal([$"{whole}.jpg", $"{whole}.thumb.jpg", "holiday.jpg", "notes.tmp"], Files);
    }

    // Over HTTP.

    private static async Task<JsonElement> View(Host host) => await host.Http.GetFromJsonAsync<JsonElement>("/api/setup");

    private static async Task<(HttpStatusCode Status, JsonElement Body)> Upload(Host host, byte[] picture, byte[] thumb, string name = "picture.jpg", string? token = null)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (field, bytes, file) in new[] { ("picture", picture, name), ("thumb", thumb, "thumb.jpg") })
        {
            var part = new ByteArrayContent(bytes);
            part.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            form.Add(part, field, file);
        }
        using var response = await Send(host, HttpMethod.Post, "/api/setup/wallpapers/add", token, form);
        return (response.StatusCode, await response.Content.ReadFromJsonAsync<JsonElement>());
    }

    private static async Task<HttpResponseMessage> Send(Host host, HttpMethod method, string path, string? token, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        if (token is not null) request.Headers.Add("X-WayPoint-Token", token);
        return await host.Http.SendAsync(request);
    }

    [Fact]
    public async Task A_choice_out_of_bounds_or_from_an_old_view_is_refused_and_changes_nothing()
    {
        await using var host = await Host.Start(new QuietSource());
        await host.Setup("wallpaper", new { picture = "dusk-city", strength = 90, tint = "amber" });
        await host.Setup("wallpaper", new { strength = 0 });
        await host.Setup("wallpaper", new { plainInFlight = true });
        var before = (await View(host)).GetProperty("wallpaper").GetRawText();
        Assert.Equal("""{"picture":"dusk-city","strength":0,"tint":"amber","plainInFlight":true,"showAircraft":true,"own":[],"panelOpacity":100,"showTips":true,"reduceMotion":false}""", before);
        var version = (await View(host)).GetProperty("version").GetString();
        foreach (var (change, code) in new (object, string)[]
        {
            (new { strength = -1, version }, "bad-tint"), (new { strength = 91, version }, "bad-tint"), (new { tint = "pink", version }, "bad-tint"),
            (new { picture = "no-such", version }, "unknown-wallpaper"), (new { picture = new string('a', 32), version }, "unknown-wallpaper"),
            (new { version }, "bad-request"), (new { strength = 10, version = "old" }, "setup-changed"),
        })
        {
            var (_, body) = await host.Post("/api/setup/wallpaper", change);
            Assert.Equal(code, body.Code());
        }
        Assert.Equal(before, (await View(host)).GetProperty("wallpaper").GetRawText());
        var cleared = await host.Setup("wallpaper", new { picture = "none" });
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("wallpaper").GetProperty("picture").ValueKind);
    }

    [Theory]
    [InlineData("../secret-name.jpg")]
    [InlineData("C:secret-name.jpg")]
    [InlineData("a..secret-name.jpg")]
    public async Task An_upload_with_a_path_in_its_name_is_refused_and_the_name_is_in_no_log_line(string name)
    {
        await using var host = await Host.Start(new QuietSource());
        var (status, body) = await Upload(host, Jpeg(), Jpeg(), name);
        Assert.Equal((HttpStatusCode.BadRequest, "bad-picture-name"), (status, body.Code()));
        Assert.DoesNotContain(host.Log, line => line.Contains("secret-name"));
        Assert.Empty((await View(host)).GetProperty("wallpaper").GetProperty("own").EnumerateArray());
    }

    [Fact]
    public async Task An_added_picture_is_served_as_it_was_sent_and_may_be_managed_from_any_signed_in_device()
    {
        await using var host = await Host.Start(new QuietSource());
        var (picture, thumb) = (Jpeg(), Jpeg(16, 10));
        var (status, body) = await Upload(host, picture, thumb);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        var id = body.GetProperty("wallpaper").GetProperty("picture").GetString()!;
        foreach (var (path, bytes) in new[] { ($"/api/wallpapers/{id}", picture), ($"/api/wallpapers/{id}/thumb", thumb) })
        {
            using var response = await host.Http.GetAsync(path);
            Assert.Equal("image/jpeg", response.Content.Headers.ContentType!.MediaType);
            Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
            Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
            Assert.Equal(bytes, await response.Content.ReadAsByteArrayAsync());
        }
        foreach (var path in new[] { "/api/wallpapers/nothing", $"/api/wallpapers/{new string('a', 32)}/thumb" })
        {
            using var response = await host.Http.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
            Assert.Equal("no-wallpaper", (await response.Content.ReadFromJsonAsync<JsonElement>()).Code());
        }
        Assert.DoesNotContain(host.PcOnlyRoutes(), r => r.Contains("wallpaper"));
        Assert.Equal(5, host.Routes().Count(r => r.Pattern.Contains("wallpaper")));

        var large = new byte[20 * 1024 * 1024 + 1];
        picture.CopyTo(large, 0);
        (status, body) = await Upload(host, large, thumb);
        Assert.Equal((HttpStatusCode.RequestEntityTooLarge, "picture-too-large"), (status, body.Code()));
        var (refused, answer) = await host.Post("/api/setup/wallpapers/add", new { });
        Assert.Equal((HttpStatusCode.BadRequest, "bad-request"), (refused, answer.Code()));

        var removed = await host.Setup("wallpapers/remove", new { id });
        Assert.Empty(removed.GetProperty("wallpaper").GetProperty("own").EnumerateArray());
        Assert.False((await host.State()).TryGetProperty("wallpaper", out _));
    }

    [Fact]
    public async Task While_locked_no_answer_names_or_serves_an_own_picture()
    {
        await using var host = await Host.Start(new QuietSource());
        var (_, body) = await Upload(host, Jpeg(), Jpeg());
        var id = body.GetProperty("wallpaper").GetProperty("picture").GetString()!;
        var pin = Pins.NewPin();
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(pin, null, null)).Result);
        host.Lock.LockAll();

        var status = await host.Http.GetStringAsync("/api/lock");
        Assert.DoesNotContain("wallpaper", status);
        Assert.DoesNotContain(id, status);
        foreach (var path in new[] { $"/api/wallpapers/{id}", $"/api/wallpapers/{id}/thumb" })
        {
            using var refused = await host.Http.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);
        }
        var token = (await host.Post("/api/lock/unlock", new { pin })).Body.GetProperty("token").GetString();
        foreach (var path in new[] { $"/api/wallpapers/{id}", $"/api/wallpapers/{id}/thumb" })
        {
            using var shown = await Send(host, HttpMethod.Get, path, token);
            Assert.Equal(HttpStatusCode.OK, shown.StatusCode);
        }
    }

    [Fact]
    public async Task A_shipped_picture_is_told_while_locked_but_not_while_plain_in_flight()
    {
        await using var host = await Host.Start(new LostInClimb());
        await host.Setup("wallpaper", new { picture = "night-approach", strength = 20 });
        await host.Until(s => s.GetProperty("flight").ValueKind != JsonValueKind.Null
            && s.GetProperty("flight").GetProperty("status").GetString() == "interrupted");
        var pin = Pins.NewPin();
        Assert.Equal(PinResult.Ok, (await host.Lock.SetAsync(pin, null, null)).Result);
        host.Lock.LockAll();
        var status = await host.Http.GetFromJsonAsync<JsonElement>("/api/lock");
        Assert.Equal("""{"id":"night-approach","own":false,"strength":20,"tint":"theme","showAircraft":true}""", status.GetProperty("wallpaper").GetRawText());

        // The interrupted flight counts as in flight.
        var token = (await host.Post("/api/lock/unlock", new { pin })).Body.GetProperty("token").GetString();
        using var shown = await Send(host, HttpMethod.Get, "/api/setup", token);
        var version = (await shown.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("version").GetString();
        using var set = await Send(host, HttpMethod.Post, "/api/setup/wallpaper", token, JsonContent.Create(new { plainInFlight = true, version }));
        Assert.Equal(HttpStatusCode.OK, set.StatusCode);
        host.Lock.LockAll();
        await host.Command((_, _) => true);
        Assert.DoesNotContain("wallpaper", await host.Http.GetStringAsync("/api/lock"));
    }
}

internal static class Drawn
{
    public static byte[] Png(int width, int height, Color colour)
    {
        using var picture = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var canvas = Graphics.FromImage(picture))
        {
            canvas.Clear(Color.Transparent);
            using var brush = new SolidBrush(colour);
            canvas.FillRectangle(brush, width / 4, height / 4, width / 2, height / 2);
        }
        using var stream = new MemoryStream();
        picture.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}
