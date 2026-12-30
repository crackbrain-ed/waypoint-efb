using WayPoint.Core.Notifications;
using WayPoint.Core.Session;
using static WayPoint.Tests.Support;

namespace WayPoint.Tests;

public class FlightAlertsTests
{
    private readonly FlightAlerts _alerts = new();

    private void Raise(string id, ToastKind kind = ToastKind.AtcOnline, int at = 0, bool loud = false) =>
        _alerts.Raise(new(id, kind, "Title", "Body", At(at), loud));

    private IEnumerable<string> Told(bool quiet = false) => _alerts.View(quiet)?.Select(a => a.Id) ?? [];

    [Fact]
    public void A_critical_phase_holds_an_alert_until_it_is_over()
    {
        Raise("a");
        Assert.Empty(Told(quiet: true));
        Assert.Equal(["a"], Told());
    }

    [Fact]
    public void Of_what_waited_the_newest_of_each_kind_is_told()
    {
        Raise("shown", at: 1);
        Told();
        Raise("old", at: 2);
        Raise("new", at: 3);
        Raise("off", ToastKind.OffNetwork, 2);
        Assert.Equal(["shown"], Told(quiet: true));
        Raise("ready", ToastKind.StandReady, 4);
        Assert.Equal(["off", "new", "shown", "ready"], Told());
        // What comes after it is told as ever.
        Raise("one", at: 5);
        Raise("two", at: 5);
        Assert.Equal(["off", "one", "two", "new", "shown", "ready"], Told());
    }

    [Fact]
    public void One_told_before_a_critical_phase_is_not_taken_away_by_it()
    {
        Raise("a");
        Assert.Equal(["a"], Told());
        Raise("b");
        Assert.Equal(["a"], Told(quiet: true));
    }

    [Fact]
    public void One_dropped_while_held_is_never_told()
    {
        Raise("a");
        Assert.Null(_alerts.View(quiet: true));
        _alerts.Drop("a");
        Assert.Null(_alerts.View(quiet: false));
    }

    [Fact]
    public void A_loud_one_is_told_in_a_critical_phase_too()
    {
        Raise("a");
        Raise("b", ToastKind.Away, loud: true);
        Assert.Equal(["b"], Told(quiet: true));
    }

    [Fact]
    public void Message_then_off_VATSIM_then_altimeter_then_away_then_ATC_and_the_newest_first()
    {
        Raise("online", ToastKind.AtcOnline, 9);
        Raise("ahead", ToastKind.AtcAhead, 8);
        Raise("away", ToastKind.Away, 7);
        Raise("altimeter", ToastKind.WrongAltimeter, 0);
        Raise("off", ToastKind.OffNetwork, 6);
        Raise("msg:1", ToastKind.AtcMessage, 1);
        Raise("msg:2", ToastKind.AtcMessage, 2);
        Assert.Equal(["msg:2", "msg:1", "off", "altimeter", "away", "ahead", "online"], Told());
    }

    [Fact]
    public void Raised_again_it_stays_one()
    {
        Raise("a");
        Raise("a", at: 5);
        Assert.Equal(At(0), Assert.Single(_alerts.View(false)!).At);
    }
}
