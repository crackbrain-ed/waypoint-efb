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
        new(new JsonSettingsStore(_folder.Path, _ => { }), new PlanReader(new NoSimBrief(), _ => { }), new FixedProgramDetector());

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
    public async Task A_stale_version_is_refused_and_nothing_changes()
    {
        var setup = Service();
        Assert.Equal(SetupResult.SetupChanged, await setup.NotificationsAsync(false, false, false, "old"));
        Assert.Equal(new NotificationSetup(true, true, true), setup.View().Notifications);
    }
}
