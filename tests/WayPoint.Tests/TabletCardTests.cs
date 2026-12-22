using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WayPoint.App;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;

namespace WayPoint.Tests;

/// <summary>The card "In the sim's tablet": its routes, and what follows from a press. The Community folders are temporary ones.</summary>
public sealed class TabletCardTests : IDisposable
{
    private static readonly string[] Presses = ["/api/tablet/add", "/api/tablet/remove", "/api/tablet/folder"];
    private readonly TempFolder _data = new(), _sim = new();
    private readonly List<string> _log = [];
    private readonly Picker _picker = new();
    private readonly string _community;
    private bool? _running = false;
    private TabletService _tablet = null!;

    private sealed class Picker : ICommunityPicker
    {
        public Func<Task<string?>> Answer { get; set; } = () => Task.FromResult<string?>(null);
        public int Asked { get; private set; }
        public Task<string?> PickAsync() { Asked++; return Answer(); }
    }

    public TabletCardTests()
    {
        _community = Path.Combine(_sim.Path, "packages", "Community");
        Directory.CreateDirectory(_community);
        Config(Path.GetDirectoryName(_community)!);
        Build("1.0");
    }

    public void Dispose() { _data.Dispose(); _sim.Dispose(); }

    private void Config(string packages) => File.WriteAllText(Path.Combine(_sim.Path, "UserCfg.opt"), $"InstalledPackagesPath \"{packages}\"\n");

    private void Build(string version)
    {
        foreach (var package in PackageFiles.Shipped)
            foreach (var name in package.Files)
            {
                var file = Path.Combine(_sim.Path, "built", package.Folder, name.Replace('/', '\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, name == PackageFiles.Manifest ? $$"""{"creator":"wayPoint","package_version":"{{version}}"}""" : $"{name} of {version}");
            }
    }

    private Task<Host> Start(string? pin = null) => Host.Start(new QuietSource(), folder: _data, pin: pin, parted: p => p with
    {
        Tablet = _tablet = new(new(new TabletPackage(SimSourceKind.Real, Path.Combine(_sim.Path, "built"), () => p.Setup!.CommunityFolder,
            () => Path.Combine(_sim.Path, "UserCfg.opt"), () => _running, _log.Add), () => _running, _picker), p.Setup!, _log.Add),
    });

    private JsonSettingsStore Store => new(Path.Combine(_data.Path, "replay"), _ => { });

    private static string[] In(string folder) => Directory.GetFileSystemEntries(folder).Select(f => Path.GetFileName(f)!).Order().ToArray();
    private static readonly string[] Both = ["waypoint-efb-tablet", "waypoint-toolbar"];
    private string Version(string? community = null) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(community ?? _community, Both[0], "manifest.json"))).RootElement.GetProperty("package_version").GetString()!;

    private static string? Text(JsonElement view, string name) => view.TryGetProperty(name, out var value) ? value.GetString() : null;
    private static (string?, bool, bool) Read(JsonElement view) => (Text(view, "state"), view.GetProperty("wanted").GetBoolean(), view.GetProperty("unsure").GetBoolean());
    private static async Task<(string?, bool, bool)> View(Host host) => Read(await host.Http.GetFromJsonAsync<JsonElement>("/api/tablet"));
    private static async Task<(string?, bool, bool)> Press(Host host, string what) => Read(await host.Ok($"/api/tablet/{what}"));

    [Fact]
    public async Task Nothing_is_written_before_the_press_and_one_press_adds_and_removes_both()
    {
        await using (var host = await Start())
        {
            Assert.Null(host.Setup.Settings.SimTablet);
            await _tablet.PollAsync();
            Assert.Equal(("off", false, false), await View(host));
            Assert.Empty(In(_community));

            Assert.Equal(("added", true, false), await Press(host, "add"));
            Assert.Equal(Both, In(_community));
        }
        // The next start: the press is known, and a newer package goes in without a question.
        Build("1.1");
        await using (var host = await Start())
        {
            await _tablet.PollAsync();
            Assert.Equal("1.1", Version());
            Assert.Equal(("added", true, false), await View(host));

            Assert.Equal(("off", false, false), await Press(host, "remove"));
            Assert.Empty(In(_community));
            // It is done: a package that comes back some other way is left alone.
            Assert.Null(host.Setup.Settings.SimTablet);
            await _tablet.PollAsync();
            Assert.Empty(In(_community));
        }
    }

    [Theory]
    [InlineData("OTHER-PC")]
    [InlineData(null)]
    public async Task Settings_of_another_PC_write_nothing_and_name_no_folder(string? name)
    {
        var other = Path.Combine(_sim.Path, "other", "Community");
        Directory.CreateDirectory(other);
        Assert.True(Store.Save(SetupSettings.Empty with { Stored = true, SimTablet = true, CommunityFolder = other, SimTabletPc = name is null ? null : SetupService.PcMark(name) }));
        await using var host = await Start();
        Assert.True(host.Setup.Settings.SimTablet);
        await _tablet.PollAsync();
        Assert.Empty(In(_community));
        Assert.Empty(In(other));
        Assert.Equal(("off", false, false), await View(host));
        // A press here is this PC's own, and goes where this PC's sim says.
        Assert.Equal(("added", true, false), await Press(host, "add"));
        Assert.Equal(Both, In(_community));
        Assert.Empty(In(other));
        Assert.Null(host.Setup.Settings.CommunityFolder);
    }

    [Fact]
    public async Task A_press_made_here_while_MSFS_was_open_holds_over_a_restart()
    {
        _running = true;
        await using (var host = await Start()) Assert.Equal(("adds", true, false), await Press(host, "add"));
        Assert.Matches("^[0-9a-f]{16}$", Store.Load()!.SimTabletPc);
        _running = false;
        await using (var host = await Start())
        {
            await _tablet.PollAsync();
            Assert.Equal(("added", true, false), await View(host));
            Assert.Equal(Both, In(_community));
        }
    }

    [Fact]
    public async Task While_MSFS_runs_a_press_waits_and_is_done_once_it_is_closed()
    {
        await using var host = await Start();
        _running = true;
        Assert.Equal(("adds", true, false), await Press(host, "add"));
        // Taken back before it was done.
        Assert.Equal(("off", false, false), await Press(host, "remove"));
        _running = null;
        Assert.Equal(("adds", true, true), await Press(host, "add"));
        await _tablet.PollAsync();
        Assert.Empty(In(_community));
        _running = false;
        await _tablet.PollAsync();
        Assert.Equal(("added", true, false), await View(host));

    }

    [Fact]
    public async Task An_update_and_a_Remove_wait_for_MSFS_too()
    {
        await using (var first = await Start()) await Press(first, "add");
        Build("1.1");
        _running = true;
        await using var host = await Start();
        await _tablet.PollAsync();
        Assert.Equal(("updates", true, false), await View(host));
        Assert.Equal("1.0", Version());

        Assert.Equal(("removes", false, false), await Press(host, "remove"));
        Assert.Equal(Both, In(_community));
        // It is kept over a restart.
        Assert.False(Store.Load()!.SimTablet);
        _running = false;
        await _tablet.PollAsync();
        Assert.Equal(("off", false, false), await View(host));
        Assert.Empty(In(_community));
    }

    [Fact]
    public async Task A_failure_says_Windows_reason_and_waits_for_Try_again()
    {
        await using var host = await Start();
        await Press(host, "add");
        Build("1.1");
        JsonElement view;
        using (File.Open(Path.Combine(_sim.Path, "built", Both[0], "layout.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            view = await host.Ok("/api/tablet/add");
            Assert.Equal("failed", Text(view, "state"));
        }
        Assert.False(string.IsNullOrEmpty(Text(view, "reason")));
        Assert.DoesNotContain(_sim.Path, view.GetRawText().Replace(@"\\", @"\"));
        await _tablet.PollAsync();
        Assert.Equal(("failed", true, false), await View(host));
        Assert.Equal("1.0", Version());
        Assert.Equal(("added", true, false), await Press(host, "add"));
        Assert.Equal("1.1", Version());
    }

    [Fact]
    public async Task An_unexpected_failure_is_logged_once_and_what_is_in_place_is_not_looked_at_again()
    {
        var package = new Counted();
        await using var host = await Host.Start(new QuietSource(), folder: _data, parted: p => p with
        {
            Tablet = _tablet = new(new(package, () => false, _picker), p.Setup!, _log.Add),
        });
        await _tablet.PollAsync();
        Assert.Equal(0, package.Applied);
        await host.Setup.SimTabletAsync(true);
        for (var i = 0; i < 3; i++) await _tablet.PollAsync();
        Assert.Equal(3, package.Applied);
        Assert.Equal(["The app for the sim's tablet: InvalidOperationException"], _log);

        package.Broken = false;
        for (var i = 0; i < 3; i++) await _tablet.PollAsync();
        Assert.Equal(4, package.Applied);
        Assert.Equal(("added", true, false), await View(host));
        // Taken away by hand: the card says so, and the loop leaves it at that.
        package.There = false;
        Assert.Equal(("off", true, false), await View(host));
        await _tablet.PollAsync();
        Assert.Equal(4, package.Applied);
    }

    private sealed class Counted : ITabletPackage
    {
        public bool Broken { get; set; } = true;
        public bool There { get; set; }
        public int Applied { get; private set; }
        public TabletStatus Look() => new(There ? TabletState.Added : TabletState.Off);
        public TabletStatus Apply(bool on)
        {
            Applied++;
            if (Broken) throw new InvalidOperationException();
            There = on;
            return Look();
        }
    }

    [Fact]
    public async Task A_foreign_folder_and_files_that_were_left_are_named()
    {
        await using var host = await Start();
        await Press(host, "add");
        File.WriteAllText(Path.Combine(_community, Both[1], "notes.txt"), "the pilot's");
        var view = await host.Ok("/api/tablet/remove");
        Assert.Equal(("someLeft", Both[1]), (Text(view, "state"), Text(view, "folder")));
        await _tablet.PollAsync();
        Assert.Equal(("someLeft", false, false), await View(host));

        File.WriteAllText(Path.Combine(_community, Both[1], "manifest.json"), """{"creator":"Another"}""");
        view = await host.Ok("/api/tablet/add");
        Assert.Equal(("foreign", Both[1]), (Text(view, "state"), Text(view, "folder")));
        Assert.Equal([Both[1]], In(_community));
    }

    [Fact]
    public async Task The_folder_is_chosen_in_the_window_kept_and_used()
    {
        Config(Path.Combine(_sim.Path, "gone"));
        var chosen = Path.Combine(_sim.Path, "other", "Community");
        Directory.CreateDirectory(chosen);
        await using (var host = await Start())
        {
            Assert.Equal(("notFound", false, false), await View(host));
            Assert.Equal(("notFound", true, false), await Press(host, "add"));
            // The window closed, then a folder of another name.
            Assert.Equal(("notFound", true, false), await Press(host, "folder"));
            _picker.Answer = () => Task.FromResult<string?>(_sim.Path);
            var (status, refused) = await host.Post("/api/tablet/folder");
            Assert.Equal((HttpStatusCode.BadRequest, "not-community"), (status, refused.Code()));
            Assert.Null(host.Setup.Settings.CommunityFolder);
            // One window at a time.
            var (asked, open) = (new TaskCompletionSource(), new TaskCompletionSource<string?>());
            _picker.Answer = () => { asked.SetResult(); return open.Task; };
            var first = host.Post("/api/tablet/folder");
            await asked.Task.WaitAsync(TimeSpan.FromSeconds(30));
            (status, refused) = await host.Post("/api/tablet/folder");
            Assert.Equal((HttpStatusCode.Conflict, "dialog-open"), (status, refused.Code()));
            open.SetResult(chosen);
            Assert.Equal(("added", true, false), Read((await first).Body));
        }
        Assert.Equal(Both, In(chosen));
        Build("1.1");
        await using (var host = await Start())
        {
            await _tablet.PollAsync();
            Assert.Equal("1.1", Version(chosen));
            // Another one while the package stands in this one would leave it behind.
            var (status, refused) = await host.Post("/api/tablet/folder");
            Assert.Equal((HttpStatusCode.Conflict, "tablet-changed"), (status, refused.Code()));
            Assert.Equal(3, _picker.Asked);
            Assert.Equal(("off", false, false), await Press(host, "remove"));
            Assert.Empty(In(chosen));
        }
        Assert.DoesNotContain(_log, l => l.Contains(_sim.Path));
    }

    [Fact]
    public async Task A_Remove_without_the_folder_waits_until_it_is_there_again()
    {
        var gone = _community + "-gone";
        await using (var host = await Start())
        {
            await Press(host, "add");
            Directory.Move(_community, gone);
            var view = await host.Ok("/api/tablet/remove");
            Assert.Equal(("notFound", true), (Text(view, "state"), view.GetProperty("removing").GetBoolean()));
            Assert.False(host.Setup.Settings.SimTablet);
        }
        await using (var host = await Start())
        {
            await _tablet.PollAsync();
            Assert.True((await host.Http.GetFromJsonAsync<JsonElement>("/api/tablet")).GetProperty("removing").GetBoolean());
            Directory.Move(gone, _community);
            await _tablet.PollAsync();
            Assert.Empty(In(_community));
            Assert.Equal(("off", false, false), await View(host));
            Assert.Null(host.Setup.Settings.SimTablet);
        }
    }

    [Fact]
    public async Task Choosing_the_folder_before_any_press_only_keeps_it()
    {
        Config(Path.Combine(_sim.Path, "gone"));
        await using var host = await Start();
        _picker.Answer = () => Task.FromResult<string?>(_community);
        Assert.Equal(("off", false, false), await Press(host, "folder"));
        await _tablet.PollAsync();
        Assert.Equal(_community, host.Setup.Settings.CommunityFolder);
        Assert.Null(host.Setup.Settings.SimTablet);
        Assert.Empty(In(_community));
    }

    [Fact]
    public async Task Risk_1_no_web_page_and_no_other_device_adds_or_removes_it()
    {
        var pin = Pins.NewPin();
        await using var host = await Start(pin);
        Assert.Equal(Presses.Append("/api/tablet").Order(), host.PcOnlyRoutes().Where(r => r.StartsWith("/api/tablet")).Order());
        Assert.All(host.Routes().Where(r => Presses.Contains(r.Pattern)), r => Assert.Equal(["POST"], r.Methods));

        async Task Refused(HttpClient client, HttpStatusCode status, string code, Action<HttpRequestMessage>? change = null)
        {
            foreach (var path in Presses)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new { }) };
                change?.Invoke(request);
                using var answer = await client.SendAsync(request);
                Assert.Equal((path, status, code), (path, answer.StatusCode, (await answer.Content.ReadFromJsonAsync<JsonElement>()).Code()));
            }
            Assert.Empty(In(_community));
            Assert.Null(host.Setup.Settings.SimTablet);
            Assert.Equal(0, _picker.Asked);
        }
        await Refused(host.Http, HttpStatusCode.Unauthorized, "locked");
        host.Http.DefaultRequestHeaders.Add("X-WayPoint-Token", await LockHostTests.Unlock(host, pin));
        foreach (var origin in new[] { "https://example.invalid", "coui://html_ui", "null" })
            await Refused(host.Http, HttpStatusCode.Forbidden, "origin-refused", r => r.Headers.Add("Origin", origin));
        await Refused(host.Http, HttpStatusCode.Forbidden, "host-refused", r => r.Headers.Host = "example.invalid");
        await host.Ok("/api/settings/phone", new { on = true });
        using var phone = host.PhoneClient();
        await Refused(phone, HttpStatusCode.Unauthorized, "locked");
        using var unlocked = await phone.PostAsJsonAsync("/api/lock/unlock", new { pin });
        phone.DefaultRequestHeaders.Add("X-WayPoint-Token", (await unlocked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString());
        await Refused(phone, HttpStatusCode.Forbidden, "pc-only");
        using var look = await phone.GetAsync("/api/tablet");
        Assert.Equal(HttpStatusCode.Forbidden, look.StatusCode);
    }

    [Fact]
    public async Task Risk_2_a_path_in_a_request_changes_nothing()
    {
        var other = Path.Combine(_sim.Path, "other", "Community");
        Directory.CreateDirectory(other);
        await using var host = await Start();
        var body = new { path = other, folder = other, communityFolder = other, chosen = other };
        var query = $"?path={Uri.EscapeDataString(other)}&folder={Uri.EscapeDataString(other)}";
        await host.Ok("/api/tablet/add" + query, body);
        Assert.Equal(Both, In(_community));
        Config(Path.Combine(_sim.Path, "gone"));
        await _tablet.PollAsync();
        await host.Ok("/api/tablet/folder" + query, body);
        Assert.Equal(1, _picker.Asked);
        Assert.Null(host.Setup.Settings.CommunityFolder);
        Assert.Empty(In(other));
        // Nor is one told.
        Assert.DoesNotContain("Community", await host.Http.GetStringAsync("/api/tablet"));
    }

    [Fact]
    public async Task Risk_3_in_an_example_run_a_press_writes_nothing()
    {
        // Both stand in the folder this PC's settings name: the installer would find them there, and take them out.
        await using (var real = await Start())
        {
            await Press(real, "add");
            Assert.Equal(SetupResult.Ok, await real.Setup.CommunityFolderAsync(_community));
        }
        string[] Disk() => [.. new[] { _sim.Path, _data.Path }.SelectMany(at => Directory.GetFileSystemEntries(at, "*", SearchOption.AllDirectories)).Order()];
        await using var host = await Host.Start(new QuietSource(), folder: _data);
        Assert.Equal(_community, host.Setup.CommunityFolder);
        var before = Disk();
        var added = await Press(host, "add");
        Assert.Equal(before, Disk());
        var removed = await Press(host, "remove");
        Assert.Equal(before, Disk());
        Assert.Equal((("added", true, false), ("off", false, false)), (added, removed));
    }
}
