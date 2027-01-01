using WayPoint.App;
using WayPoint.Core.Apps;
using WayPoint.Core.Plans;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>Everything is on from the start: once for old settings, and never over a later off.</summary>
public sealed class SetupDefaultsTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private string File_ => Path.Combine(_folder.Path, "settings.json");
    private JsonSettingsStore Store() => new(_folder.Path, _ => { });
    private SetupService Service() => new(Store(), new PlanReader(null!), new FixedProgramDetector(Support.Programs));

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void The_vPilot_row_is_told_only_of_a_plugin_of_version_1_still_loaded(int speaks, bool older)
    {
        var setup = Service();
        setup.PluginSpeaks = () => speaks;
        Assert.Equal(older, setup.View().Client.Older);
    }

    private static (bool, bool, bool, bool, bool) Switches(SetupSettings s) =>
        (s.MakePlan, s.BookForMe, s.StartTools, s.HandleTracker, s.SubmitReport);

    private static readonly (bool, bool, bool, bool, bool) AllOn = (true, true, true, true, true);

    private const string Old = """
        {"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{"gsx":true,"activeSky":true},
         "startTools":false,"makePlan":false,"dontStart":["activeSky"],"keepOpen":["gsx"],"closeTools":false}
        """;

    [Fact]
    public void Old_settings_open_with_everything_on()
    {
        File.WriteAllText(File_, Old);
        var service = Service();
        Assert.Equal(AllOn, Switches(service.Settings));
        // The choices about single apps stay, and which apps stay open.
        Assert.Equal(["activeSky"], service.Settings.DontStart);
        Assert.Equal(["gsx"], service.Settings.KeepOpen);
        Assert.True(service.Settings.CloseTools);
        // Settings the file does not know yet.
        Assert.True(service.Settings.KeepAwake && service.Settings.ChartsButton && service.Settings.AppVersions && service.TellsVersions);
        // Nothing is written by opening.
        Assert.Equal(Old, File.ReadAllText(File_));
    }

    /// <summary>What goes out to the network stays off, also when the file is set aside and setup starts over.</summary>
    [Theory]
    [InlineData("false", "[]", false)]
    [InlineData("false", "null", false)]
    [InlineData("\"x\"", "[]", false)]
    [InlineData("true", "null", true)]
    public void Newer_versions_that_were_off_stay_off_when_the_file_is_broken(string saved, string scenarios, bool on)
    {
        File.WriteAllText(File_, $$"""{"stored":true,"scenarios":{{scenarios}},"tools":{},"appVersions":{{saved}}}""");
        Assert.Equal(on, Service().TellsVersions);
    }

    [Fact]
    public async Task An_off_saved_after_that_stays_off_over_a_restart()
    {
        File.WriteAllText(File_, Old);
        var service = Service();
        Assert.Equal(SetupResult.Ok, await service.BookForMeAsync(false, service.View().Version));
        Assert.Contains("\"defaults\": 4", File.ReadAllText(File_));
        Assert.Equal((true, false, true, true, true), Switches(Service().Settings));
    }

    /// <summary>1.0.1 and 1.0.2 both wrote 2. 1.0.2 wrote booking as off whatever the pilot had, so it is switched on once.</summary>
    [Theory]
    [InlineData(2, true, true, true, true)]
    [InlineData(2, true, false, true, true)]
    [InlineData(2, false, false, false, true)]
    // Before 1.0.1 the number was 1 and an off was the pilot's.
    [InlineData(1, true, false, true, false)]
    [InlineData(3, false, false, false, false)]
    public async Task An_update_switches_booking_on_once_and_an_off_after_it_stays(int defaults, bool plans, bool books, bool plansAfter, bool booksAfter)
    {
        File.WriteAllText(File_, $$"""
            {"stored":true,"finishedLater":false,"scenarios":["vamsysOffline"],"tools":{},"makePlan":{{(plans ? "true" : "false")}},
             "bookForMe":{{(books ? "true" : "false")}},"defaults":{{defaults}}}
            """);
        Assert.Equal((plansAfter, booksAfter), (Service().Settings.MakePlan, Service().Settings.BookForMe));
        foreach (var (plan, book) in new[] { (false, true), (true, false), (false, false) })
        {
            var service = Service();
            Assert.Equal(SetupResult.Ok, await service.MakePlanAsync(plan, service.View().Version));
            Assert.Equal(SetupResult.Ok, await service.BookForMeAsync(book, service.View().Version));
            Assert.Equal((plan, book), (Service().Settings.MakePlan, Service().Settings.BookForMe));
        }
    }

    /// <summary>1.0.3 to 1.0.5 wrote 3: closing the apps is all that changes, not booking and not the pilot's own order.</summary>
    [Fact]
    public async Task An_update_to_1_0_6_switches_only_closing_on_once()
    {
        File.WriteAllText(File_, """
            {"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{"gsx":true,"activeSky":true},"makePlan":false,"bookForMe":false,
             "startTools":false,"closeTools":false,"keepOpen":["gsx"],"startOrder":["msfs2024","activeSky","vpilot","pegasus"],"defaults":3}
            """);
        var service = Service();
        Assert.True(service.Settings.CloseTools);
        Assert.Equal(["gsx"], service.Settings.KeepOpen);
        Assert.Equal((false, false, false), (service.Settings.MakePlan, service.Settings.BookForMe, service.Settings.StartTools));
        Assert.Equal(["msfs2024", "activeSky", "vpilot", "pegasus"], service.Settings.StartOrder);
        Assert.Equal(SetupResult.Ok, await service.ClosingAsync(false, service.View().Version));
        Assert.False(Service().Settings.CloseTools);
        Assert.Equal(["gsx"], Service().Settings.KeepOpen);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("""{"stored":true,"scenarios":["justFly"],"tools":{"gsx":true}}""")]
    [InlineData("""{"stored":true,"scenarios":["justFly"],"tools":{"gsx":true},"closeTools":false,"defaults":3}""")]
    [InlineData("""{"stored":true,"scenarios":["justFly"],"tools":{"gsx":true},"closeTools":true,"defaults":4}""")]
    public async Task Closing_apps_that_run_as_administrator_is_off_until_the_pilot_switches_it_on(string? text)
    {
        if (text is not null) File.WriteAllText(File_, text);
        var service = Service();
        Assert.False(service.Settings.CloseAdministrators);
        Assert.False(service.View().CloseAdministrators);
        Assert.Equal(SetupResult.Ok, await service.CloseAdministratorsAsync(true, service.View().Version));
        Assert.True(Service().Settings.CloseAdministrators);
        Assert.True(service.View().CloseAdministrators);
    }

    /// <summary>The move to one start order is made once: read again, an app it had settled would look moved by the pilot.</summary>
    [Fact]
    public void Settings_that_have_the_start_order_already_keep_it()
    {
        PilotApp rex = new("rex-atmos-core", "REX Atmos Core", @"C:\ExampleApps\REX\REX.exe", "h", true, AppMoment.OnStart, false);
        var set = SetupSettings.Empty with { Stored = true, Apps = [rex], Defaults = 2 };
        var now = set.WithDefaults(Support.Programs);
        Assert.Null(now.StartOrder);
        Assert.True(Support.Programs.Order.After(now, rex.Id));
        string[] own = ["activeSky", "rex-atmos-core", "msfs2024", "vpilot", "pegasus"];
        Assert.Equal(own, (set with { StartOrder = own }).WithDefaults(Support.Programs).StartOrder);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    public void A_missing_or_damaged_file_is_on_too(string? text)
    {
        if (text is not null) File.WriteAllText(File_, text);
        Assert.Equal(AllOn, Switches(Service().Settings));
        Assert.True(Service().Settings.CloseTools);
    }

    [Fact]
    public void A_file_that_cannot_be_read_switches_nothing_on()
    {
        File.WriteAllText(File_, Old);
        using var held = new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.None);
        var s = Service().Settings;
        Assert.Equal((false, false, false, false, false), (s.MakePlan, s.BookForMe, s.HandleTracker, s.SubmitReport, s.CloseTools));
    }

    [Fact]
    public async Task The_Charts_button_switched_off_stays_off()
    {
        var service = Service();
        Assert.True(service.View().ChartsButton);
        Assert.Equal(SetupResult.Ok, await service.ChartsButtonAsync(false, service.View().Version));
        Assert.False(Service().View().ChartsButton);
    }

    [Fact]
    public async Task Skipping_SimBrief_or_the_airline_leaves_its_switch()
    {
        var service = Service();
        await service.SkipSimBriefAsync(service.View().Version);
        await service.SkipAirlineAsync(service.View().Version);
        Assert.True(service.Settings.MakePlan);
        Assert.True(service.Settings.BookForMe);
    }

    [Fact]
    public async Task Pegasus_off_and_on_keeps_the_submit_choice()
    {
        var service = Service();
        await service.TrackerAsync(false, service.View().Version);
        Assert.False(service.Settings.SubmitsReport);
        await service.TrackerAsync(true, service.View().Version);
        Assert.True(service.Settings.SubmitsReport);
        await service.TrackerSubmitAsync(false, service.View().Version);
        await service.TrackerAsync(false, service.View().Version);
        await service.TrackerAsync(true, service.View().Version);
        Assert.False(service.Settings.SubmitsReport);
    }

    [Fact]
    public async Task One_program_switched_on_while_all_are_off_starts_only_that_one()
    {
        var service = Service();
        await service.ToolsAsync(["gsx", "activeSky", "vpilot", "msfs2024"], service.View().Version);
        await service.StartingAsync(false, service.View().Version);
        Assert.Equal(SetupResult.Ok, await service.StartingToolAsync("vpilot", true, service.View().Version));
        Assert.True(service.Settings.StartTools);
        Assert.Equal([ProgramId.VPilot], service.ToStart);
    }

    [Fact]
    public async Task A_program_left_out_in_the_first_run_starts_once_switched_on()
    {
        var service = Service();
        await service.ToolsAsync(["gsx"], service.View().Version);
        Assert.DoesNotContain(ProgramId.ActiveSky, service.ToStart);
        await service.StartingToolAsync("activeSky", true, service.View().Version);
        Assert.Contains(ProgramId.ActiveSky, service.ToStart);
        Assert.False(service.Settings.Tools["vpilot"]);
    }

    [Fact]
    public async Task Switched_on_before_anything_was_ticked_ticks_that_one_only()
    {
        var service = Service();
        await service.StartingToolAsync("activeSky", true, service.View().Version);
        Assert.Equal([ProgramId.ActiveSky], service.ToStart);
    }
}
