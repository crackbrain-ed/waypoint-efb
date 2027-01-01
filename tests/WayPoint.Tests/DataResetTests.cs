using System.IO.Compression;
using WayPoint.App;
using WayPoint.Core.Reset;

namespace WayPoint.Tests;

public sealed class DataResetTests : IDisposable
{
    private readonly TempFolder _data = new();
    private readonly TempFolder _away = new();

    public void Dispose()
    {
        _data.Dispose();
        _away.Dispose();
    }

    private string At(string relative) => Path.Combine(_data.Path, relative);

    private void Fill()
    {
        foreach (var file in new[]
        {
            "settings.json", "fr24.dat", "pin.dat", "devices.dat", "window.json", "waypoint.sqlite", "waypoint.sqlite-wal",
            "aircraft.json", "vatsim-events.json", @"logs\waypoint.log", @"wallpapers\one.jpg", @"window-profile\Cookies",
            @"app-profile\Local State", @"replay\settings.json",
            @"backups\waypoint-20260110T100000Z-v10.sqlite", "waypoint.sqlite.damaged-20260110T100000Z", "waypoint.sqlite.damaged-20260110T100000Z-journal",
        })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(At(file))!);
            File.WriteAllText(At(file), "example " + file);
        }
    }

    [Fact]
    public void Reset_settings_goes_back_to_the_first_start_and_keeps_the_logbook_and_the_logs()
    {
        Fill();
        var done = new FolderReset(_data.Path).Run(ResetKind.Settings);
        foreach (var gone in new[] { "settings.json", "fr24.dat", "pin.dat", "devices.dat", "window.json", "wallpapers", "window-profile", "app-profile" })
            Assert.False(File.Exists(At(gone)) || Directory.Exists(At(gone)), gone);
        foreach (var kept in new[] { "waypoint.sqlite", "waypoint.sqlite-wal", "aircraft.json", "vatsim-events.json", @"logs\waypoint.log", @"replay\settings.json" })
            Assert.True(File.Exists(At(kept)), kept);
        Assert.Empty(done.Failed);
        Assert.Contains("pin.dat", done.Removed);
    }

    [Fact]
    public void Erase_everything_also_takes_the_logbook_flights_and_logs_but_not_the_example_flights_folder()
    {
        Fill();
        new FolderReset(_data.Path).Run(ResetKind.Everything);
        // The backups and the damaged files of the logbook are flights too.
        Assert.False(Directory.Exists(At("backups")));
        Assert.Empty(Directory.EnumerateFiles(_data.Path, "*.damaged-*"));
        Assert.Equal([Path.Combine(_data.Path, "replay")], Directory.EnumerateFileSystemEntries(_data.Path));
    }

    [Fact]
    public void A_reset_asked_from_the_page_waits_for_the_next_start_and_is_done_once()
    {
        Fill();
        var reset = new FolderReset(_data.Path);
        Assert.Null(reset.Pending);
        reset.Ask(ResetKind.Everything);
        Assert.Equal(ResetKind.Everything, reset.Pending);
        Assert.True(File.Exists(At("waypoint.sqlite")));
        Assert.Equal(ResetKind.Everything, reset.RunPending()!.Kind);
        Assert.False(File.Exists(At("waypoint.sqlite")));
        Assert.Null(reset.Pending);
        Assert.Null(reset.RunPending());
    }

    [Fact]
    public void A_copy_holds_the_data_but_never_the_windows_browser_data_and_reads_files_that_are_open()
    {
        Fill();
        var zip = Path.Combine(_away.Path, "copy.zip");
        using (new FileStream(At("waypoint.sqlite"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            new FolderReset(_data.Path).SaveCopy(zip);
        using var read = ZipFile.OpenRead(zip);
        var names = read.Entries.Select(e => e.FullName).ToHashSet();
        Assert.Contains("waypoint.sqlite", names);
        Assert.Contains("settings.json", names);
        Assert.Contains("logs/waypoint.log", names);
        Assert.DoesNotContain(names, n => n.StartsWith("window-profile/") || n.StartsWith("app-profile/") || n.StartsWith("replay/") || n.StartsWith("backups/"));
        Assert.Throws<IOException>(() => new FolderReset(_data.Path).SaveCopy(At("inside.zip")));
    }

    [Fact]
    public void The_sheet_says_what_goes_what_stays_and_that_nothing_elsewhere_is_cancelled()
    {
        var settings = FolderReset.Outline(ResetKind.Settings);
        Assert.Contains(settings.Stays, s => s.Contains("logbook"));
        Assert.DoesNotContain(settings.Goes, s => s.Contains("logbook"));
        var everything = FolderReset.Outline(ResetKind.Everything);
        Assert.Contains(everything.Goes, s => s.Contains("logbook"));
        Assert.Empty(everything.Stays);
        foreach (var outline in new[] { settings, everything })
        {
            Assert.Contains(outline.Untouched, s => s.Contains("vPilot plugin"));
            Assert.Contains(outline.Untouched, s => s.Contains("nothing is cancelled"));
        }
    }

    private sealed class Place(string? path) : IResetCopyPlace
    {
        public Task<string?> PickAsync() => Task.FromResult(path);
    }

    [Fact]
    public async Task The_page_resets_only_between_flights_erases_only_with_the_word_and_restarts_after_the_copy()
    {
        Fill();
        var flying = true;
        var restarts = 0;
        var zip = Path.Combine(_away.Path, "copy.zip");
        var reset = new FolderReset(_data.Path);
        var service = new ResetService(reset, new Place(zip), () => flying ? ResetService.FlightOpenReason : null, () => restarts++, _ => { });
        Assert.Equal((false, ResetService.FlightOpenReason), (service.Now().Allowed, service.Now().Reason));
        Assert.Equal(ResetService.Result.FlightOpen, (await service.ResetAsync(ResetKind.Settings, null, copy: false)).Result);
        flying = false;
        Assert.True(service.Now().Allowed);
        Assert.Equal(ResetService.Result.WordMissing, (await service.ResetAsync(ResetKind.Everything, "yes", copy: false)).Result);
        Assert.Null(reset.Pending);
        var (result, copy) = await service.ResetAsync(ResetKind.Everything, " Erase ", copy: true);
        Assert.Equal((ResetService.Result.Restarting, zip), (result, copy));
        Assert.True(File.Exists(zip));
        Assert.Equal((ResetKind.Everything, 1), (reset.Pending, restarts));
    }

    private sealed class During(string path, Action begins) : IResetCopyPlace
    {
        public Task<string?> PickAsync() { begins(); return Task.FromResult<string?>(path); }
    }

    [Fact]
    public async Task A_flight_begun_while_the_copy_is_made_is_not_cut_off()
    {
        Fill();
        var (flying, restarts, reset) = (false, 0, new FolderReset(_data.Path));
        var service = new ResetService(reset, new During(Path.Combine(_away.Path, "copy.zip"), () => flying = true), () => flying ? ResetService.FlightOpenReason : null, () => restarts++, _ => { });
        Assert.Equal(ResetService.Result.FlightOpen, (await service.ResetAsync(ResetKind.Settings, null, copy: true)).Result);
        Assert.Equal((null, 0), (reset.Pending, restarts));
    }

    [Fact]
    public async Task A_copy_window_closed_or_a_copy_that_fails_resets_nothing()
    {
        Fill();
        var restarts = 0;
        var reset = new FolderReset(_data.Path);
        Assert.Equal(ResetService.Result.CopyClosed,
            (await new ResetService(reset, new Place(null), () => null, () => restarts++, _ => { }).ResetAsync(ResetKind.Settings, null, true)).Result);
        Assert.Equal(ResetService.Result.CopyFailed,
            (await new ResetService(reset, new Place(At("inside.zip")), () => null, () => restarts++, _ => { }).ResetAsync(ResetKind.Settings, null, true)).Result);
        Assert.Equal((null, 0), (reset.Pending, restarts));
    }

    [Fact]
    public void Reset_on_the_command_line_takes_no_value()
    {
        Assert.True(AppOptions.Parse(["--reset", "--port", "9400"]).Reset);
        Assert.True(AppOptions.Parse(["--port", "9400", "--reset"]).Reset);
        Assert.False(AppOptions.Parse([]).Reset);
    }
}
