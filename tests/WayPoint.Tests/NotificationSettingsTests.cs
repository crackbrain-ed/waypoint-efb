using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using WayPoint.App;
using WayPoint.Core.Notifications;
using WayPoint.Core.Plans;
using WayPoint.Core.Setup;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public sealed class NotificationSettingsTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();

    private SetupService Service() =>
        new(new JsonSettingsStore(_folder.Path, _ => { }), new PlanReader(new NoSimBrief(), _ => { }), new FixedProgramDetector(Support.Programs));

    [Fact]
    public void A_file_without_notifications_reads_all_on()
    {
        File.WriteAllText(Path.Combine(_folder.Path, "settings.json"), """{"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{"gsx":true}}""");
        var read = new JsonSettingsStore(_folder.Path, _ => { }).Load()!;
        Assert.Null(read.Notifications);
        Assert.Equal(new NotificationSetup(true, true, true), Service().View().Notifications);
    }

    [Fact]
    public async Task A_post_turns_one_switch_off_and_keeps_the_others()
    {
        var setup = Service();
        Assert.Equal(SetupResult.Ok, await setup.NotificationsAsync(null, false, null, setup.View().Version));
        Assert.Equal(new NotificationSetup(true, false, true), setup.View().Notifications);
        Assert.Equal(SetupResult.Ok, await setup.NotificationsAsync(false, null, null, setup.View().Version));
        Assert.Equal(new NotificationSetup(false, false, true), setup.View().Notifications);
    }

    [Fact]
    public async Task Each_in_flight_switch_turns_off_alone()
    {
        var setup = Service();
        Assert.Equal(SetupResult.Ok, await setup.NotificationsAsync(null, null, null, setup.View().Version, atcOnline: false));
        Assert.Equal(new NotificationSetup(true, true, true) with { AtcOnline = false }, setup.View().Notifications);
        Assert.Equal(SetupResult.Ok, await setup.NotificationsAsync(null, null, null, setup.View().Version, atcAhead: false, atcMessages: false, offNetwork: false, away: false));
        Assert.Equal(new NotificationSetup(true, true, true, true, false, false, false, false, false), setup.View().Notifications);
        Assert.Equal(SetupResult.Ok, await setup.NotificationsAsync(null, null, null, setup.View().Version, wrongAltimeter: false));
        Assert.Equal(new NotificationSetup(true, true, true, true, false, false, false, false, false, false), setup.View().Notifications);
    }

    [Fact]
    public void A_file_from_before_the_in_flight_switches_reads_them_on()
    {
        File.WriteAllText(Path.Combine(_folder.Path, "settings.json"),
            """{"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{"gsx":true},"notifications":{"needsYou":false,"countdown":true,"flightDone":true,"updates":true}}""");
        Assert.Equal(new NotificationSetup(false, true, true), Service().View().Notifications);
    }

    /// <summary>1.0.15 C1: a file from before the two switches reads them on, and each choice outlives a restart.</summary>
    [Fact]
    public async Task Close_to_the_tray_and_Sound_are_on_until_switched_off_and_stay_as_they_were_left()
    {
        File.WriteAllText(Path.Combine(_folder.Path, "settings.json"),
            """{"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{"gsx":true},"keepOnTop":true,"notifications":{"needsYou":false}}""");
        static (bool, bool, bool, bool) Of(SetupService s) => (s.View().Window.CloseToTray, s.View().Notifications.Sound, s.View().Window.OnTop, s.View().Notifications.NeedsYou);
        var setup = Service();
        Assert.Equal((true, true, true, false), Of(setup));
        Assert.Equal(SetupResult.Ok, await setup.WindowAsync(null, null, setup.View().Version, closeToTray: false));
        Assert.Equal((false, true, true, false), Of(Service()));
        setup = Service();
        Assert.Equal(SetupResult.Ok, await setup.SoundAsync(false, setup.View().Version));
        Assert.Equal((false, false, true, false), Of(Service()));
        setup = Service();
        // The other switches leave both alone.
        Assert.Equal(SetupResult.Ok, await setup.NotificationsAsync(true, null, null, setup.View().Version));
        Assert.Equal(SetupResult.Ok, await setup.WindowAsync(false, null, setup.View().Version));
        Assert.Equal((false, false, false, true), Of(Service()));
        // With a file that can't be read nothing is known: closing never ends wayPoint then.
        Assert.True(SetupSettings.Unread.CloseToTray);
    }

    /// <summary>N1.7: through the page's route, and read again from the file as a restart does.</summary>
    [Theory]
    [InlineData("landing")]
    [InlineData("topOfDescent")]
    [InlineData("arrivalChanged")]
    [InlineData("standReady")]
    [InlineData("pilotMessages")]
    public async Task Each_switch_of_1_0_16_is_saved_off_through_the_route_and_leaves_the_others(string name)
    {
        await using var host = await Host.Start(new QuietSource());
        JsonNode Kept() => JsonSerializer.SerializeToNode(new JsonSettingsStore(Path.Combine(host.DataFolder, "replay"), _ => { }).Load()!.Notifications ?? new(), JsonSerializerOptions.Web)!;
        await host.Setup("notifications/sound", new { on = false });
        var expected = Kept();
        Assert.True((bool)expected[name]!);
        var said = await host.Setup("notifications", new JsonObject { [name] = false });
        Assert.False(said.GetProperty("notifications").GetProperty(name).GetBoolean());
        expected[name] = false;
        Assert.Equal(expected.ToJsonString(), Kept().ToJsonString());
    }

    private NotificationSettings Read(string where)
    {
        File.WriteAllText(Path.Combine(_folder.Path, "settings.json"),
            $$$"""{"stored":true,"finishedLater":false,"scenarios":["justFly"],"tools":{"gsx":true},"notifications":{"needsYou":false{{{where}}},"landing":false}}""");
        var read = new JsonSettingsStore(_folder.Path, _ => { }).Load()!;
        Assert.Equal(["justFly"], read.Scenarios);
        return read.Notifications!;
    }

    [Theory]
    [InlineData("windows", NotifyWhere.Windows)]
    [InlineData("sim", NotifyWhere.Sim)]
    [InlineData("Both", NotifyWhere.Both)]
    [InlineData("automatic", NotifyWhere.Automatic)]
    public void Where_is_kept_as_a_word(string word, NotifyWhere where)
    {
        var read = Read($",\"where\":\"{word}\"");
        Assert.Equal(new NotificationSettings(NeedsYou: false, Landing: false, Where: where), read);
        var store = new JsonSettingsStore(_folder.Path, _ => { });
        Assert.True(store.Save(store.Load()!));
        Assert.Contains($"\"where\": \"{word.ToLowerInvariant()}\"", File.ReadAllText(Path.Combine(_folder.Path, "settings.json")));
        Assert.Equal(read, store.Load()!.Notifications);
    }

    /// <summary>N1-R4: a changed file takes neither the start nor a switch down.</summary>
    [Fact]
    public void Where_that_is_missing_or_no_word_wayPoint_knows_is_Automatic_and_the_switches_keep_their_values()
    {
        string[] odd = ["", ",\"where\":2", ",\"where\":\"2\"", ",\"where\":\"\"", ",\"where\":\"moon\"", ",\"where\":\"windows, sim\"", ",\"where\":null", ",\"where\":true",
            $",\"where\":\"{new string('x', 100_000)}\"", ",\"where\":{\"a\":{\"b\":[1,2]},\"c\":\"sim\"}", ",\"where\":[\"sim\",{\"d\":1}]"];
        foreach (var where in odd) Assert.Equal(new NotificationSettings(NeedsYou: false, Landing: false), Read(where));
    }

    /// <summary>The reader is the one of 1.0.15, unchanged: a name it does not know is passed over. So an older wayPoint reads this file too.</summary>
    [Fact]
    public void Names_the_reader_does_not_know_take_nothing_down() =>
        Assert.Equal(new NotificationSettings(NeedsYou: false, Landing: false), Read(",\"later\":{\"a\":[1]},\"laterStill\":\"word\""));

    [Fact]
    public async Task A_stale_version_is_refused_and_nothing_changes()
    {
        var setup = Service();
        Assert.Equal(SetupResult.SetupChanged, await setup.NotificationsAsync(false, false, false, "old"));
        Assert.Equal(new NotificationSetup(true, true, true), setup.View().Notifications);
    }
}
