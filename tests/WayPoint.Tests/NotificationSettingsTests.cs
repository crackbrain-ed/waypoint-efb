using WayPoint.App;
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

    [Fact]
    public async Task A_stale_version_is_refused_and_nothing_changes()
    {
        var setup = Service();
        Assert.Equal(SetupResult.SetupChanged, await setup.NotificationsAsync(false, false, false, "old"));
        Assert.Equal(new NotificationSetup(true, true, true), setup.View().Notifications);
    }
}
