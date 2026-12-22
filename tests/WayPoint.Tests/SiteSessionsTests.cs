using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins;

namespace WayPoint.Tests;

/// <summary>The session checks and the sign-in window, with a scripted page.</summary>
public sealed class SiteSessionsTests
{
    private static readonly Uri Start = SimBriefAddress.Planning;

    private readonly ScriptedPages _pages = new();
    private readonly ManualClock _clock = new();
    private readonly SiteSessions _sessions;
    private int _changes;

    public SiteSessionsTests()
    {
        var plugins = Support.BuiltIns();
        var pages = new PluginPages(_pages, () => plugins);
        _sessions = new(_pages, _clock, site => pages.SignIn(site) is not { } page ? null
            // These pages list no airframe, for which the window would stay five seconds more.
            : page with { Judge = async a => ((await page.Judge(a)).State, false) });
        _sessions.Changed = () => Interlocked.Increment(ref _changes);
    }

    private string? SimBrief => State(SessionSite.SimBrief);

    private string? State(string site) => _sessions.View()?.GetValueOrDefault(site);

    private async Task Pass(double seconds)
    {
        for (var t = 0d; t < seconds; t += 0.5)
        {
            _clock.Advance(TimeSpan.FromMilliseconds(500));
            await _sessions.LookAsync(SessionSite.SimBrief);
        }
    }

    [Theory]
    [InlineData(false, "signedIn")]
    [InlineData(true, "signedOut")]
    public async Task A_check_is_hidden_and_ends_on_the_first_verdict(bool signIn, string state)
    {
        Assert.Null(_sessions.View());
        _sessions.Check(SessionSite.SimBrief, now: false);
        Assert.Equal("checking", SimBrief);
        _pages.Window.SignIn = signIn;
        await Pass(1);
        Assert.Equal((state, true, 0), (SimBrief, _pages.Window.Closed, _pages.Window.Fronts));
        Assert.Null(State(SessionSite.Vamsys));
        Assert.True(_changes >= 2);
    }

    [Theory]
    [InlineData(true, "signedIn")]
    [InlineData(false, "signedOut")]
    public async Task A_hidden_look_waits_for_a_security_check_to_pass_by_itself(bool passes, string state)
    {
        _sessions.Check(SessionSite.SimBrief, now: false);
        _pages.Window.Check = true;
        await Pass(20);
        Assert.Equal("checking", SimBrief);
        _pages.Window.Check = !passes;
        await Pass(11);
        Assert.Equal((state, true, 0), (SimBrief, _pages.Window.Closed, _pages.Window.Fronts));
    }

    [Fact]
    public async Task VATSIMs_check_is_its_own_and_never_vAMSYSs()
    {
        _sessions.Check(SessionSite.Vatsim, now: false);
        Assert.Equal(("checking", null), (State(SessionSite.Vatsim), State(SessionSite.Vamsys)));
        await _sessions.LookAsync(SessionSite.Vatsim);
        Assert.Equal(("signedIn", null, null), (State(SessionSite.Vatsim), State(SessionSite.Vamsys), SimBrief));
    }

    [Fact]
    public async Task No_verdict_for_30_s_is_cant_tell()
    {
        _sessions.Check(SessionSite.SimBrief, now: false);
        _pages.Window.Buttons = 0;
        await Pass(29);
        Assert.Equal("checking", SimBrief);
        await Pass(2);
        Assert.Equal(("cantTell", true), (SimBrief, _pages.Window.Closed));
    }

    [Fact]
    public async Task A_check_is_made_once_in_10_minutes_and_at_once_for_the_switch()
    {
        _sessions.Check(SessionSite.SimBrief, now: false);
        _sessions.Check(SessionSite.SimBrief, now: true);
        Assert.Single(_pages.Windows);
        await Pass(1);
        _clock.Advance(TimeSpan.FromMinutes(9));
        _sessions.Check(SessionSite.SimBrief, now: false);
        Assert.Single(_pages.Windows);
        _sessions.Check(SessionSite.SimBrief, now: true);
        Assert.Equal(2, _pages.Windows.Count);
        await Pass(1);
        // A step's look is a result too.
        _clock.Advance(TimeSpan.FromMinutes(9));
        _sessions.Seen(SessionSite.SimBrief, SessionState.SignedOut);
        _clock.Advance(TimeSpan.FromMinutes(9));
        _sessions.Check(SessionSite.SimBrief, now: false);
        Assert.Equal((2, "signedOut"), (_pages.Windows.Count, SimBrief));
        _clock.Advance(TimeSpan.FromMinutes(2));
        _sessions.Check(SessionSite.SimBrief, now: false);
        Assert.Equal(3, _pages.Windows.Count);
    }

    [Fact]
    public async Task Sign_in_shows_the_window_and_closes_it_once_signed_in()
    {
        _sessions.SignIn(SessionSite.SimBrief);
        Assert.Equal(1, _pages.Window.Fronts);
        _pages.Window.SignIn = true;
        await Pass(120);
        Assert.Equal(("signedOut", false), (SimBrief, _pages.Window.Closed));
        _pages.Window.SignIn = false;
        await Pass(1);
        Assert.Equal(("signedIn", true, 0), (SimBrief, _pages.Window.Closed, _pages.Window.Goes));
    }

    [Fact]
    public async Task Sign_in_opens_the_start_page_once_when_the_site_leaves_the_pilot_elsewhere()
    {
        _sessions.SignIn(SessionSite.SimBrief);
        _pages.Window.Buttons = 0;
        await Pass(20);
        // Never a sign-in: nothing is opened over what the pilot reads.
        Assert.Equal(0, _pages.Window.Goes);
        _pages.Window.SignIn = true;
        await Pass(1);
        _pages.Window.SignIn = false;
        await Pass(4);
        Assert.Equal(0, _pages.Window.Goes);
        await Pass(20);
        Assert.Equal(1, _pages.Window.Goes);
        _pages.Window.SignIn = true;
        await Pass(1);
        _pages.Window.SignIn = false;
        await Pass(20);
        Assert.Equal(2, _pages.Window.Goes);
    }

    [Fact]
    public async Task A_two_factor_page_is_left_to_the_pilot_and_signing_in_brings_wayPoint_back()
    {
        var fronted = new List<string>();
        _sessions.SignedInByPilot += fronted.Add;
        _sessions.SignIn(SessionSite.SimBrief);
        _pages.Window.SignIn = true;
        await Pass(1);
        // The password is accepted; the site asks for a code on a page with no password field.
        _pages.Window.SignIn = false;
        _pages.Window.Load(new Uri("https://dispatch.simbrief.com/two-factor-challenge"));
        await Pass(60);
        Assert.Equal((0, false), (_pages.Window.Goes, _pages.Window.Closed));
        Assert.Empty(fronted);
        _pages.Window.Load(Start);
        await Pass(1);
        Assert.Equal(("signedIn", true), (SimBrief, _pages.Window.Closed));
        Assert.Equal([SessionSite.SimBrief], fronted);
    }

    [Fact]
    public async Task A_hidden_check_brings_nothing_to_the_front()
    {
        var fronted = 0;
        _sessions.SignedInByPilot += _ => fronted++;
        _sessions.Check(SessionSite.SimBrief, now: false);
        await Pass(1);
        Assert.Equal(("signedIn", 0), (SimBrief, fronted));
    }

    [Fact]
    public async Task The_pilots_close_ends_the_sign_in_with_the_state_as_last_seen()
    {
        _sessions.SignIn(SessionSite.SimBrief);
        _pages.Window.SignIn = true;
        await Pass(1);
        _pages.Window.Request.Hidden!();
        Assert.Equal(("signedOut", true), (SimBrief, _pages.Window.Closed));
        _pages.Window.SignIn = false;
        await Pass(1);
        Assert.Equal("signedOut", SimBrief);
    }

    [Fact]
    public async Task Sign_in_takes_over_the_checks_window()
    {
        _sessions.Check(SessionSite.SimBrief, now: false);
        _sessions.SignIn(SessionSite.SimBrief);
        Assert.Equal((1, 1), (_pages.Windows.Count, _pages.Window.Fronts));
        _pages.Window.SignIn = true;
        await Pass(60);
        Assert.Equal(("signedOut", false), (SimBrief, _pages.Window.Closed));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Without_a_runtime_it_cant_tell(bool signIn)
    {
        _pages.Unavailable = true;
        if (signIn) _sessions.SignIn(SessionSite.SimBrief);
        else _sessions.Check(SessionSite.SimBrief, now: false);
        Assert.Equal("cantTell", SimBrief);
    }

    [Fact]
    public async Task Stop_keeps_the_last_verdict_and_Forget_clears_it()
    {
        _sessions.Check(SessionSite.SimBrief, now: false);
        await Pass(1);
        _sessions.SignIn(SessionSite.SimBrief);
        _sessions.Stop(SessionSite.SimBrief);
        Assert.Equal(("signedIn", true), (SimBrief, _pages.Window.Closed));
        _sessions.SignIn(SessionSite.SimBrief);
        _sessions.Forget(SessionSite.SimBrief);
        Assert.True(_pages.Window.Closed);
        Assert.Null(_sessions.View());
    }

    [Fact]
    public async Task Only_looks_are_sent()
    {
        _sessions.Check(SessionSite.SimBrief, now: false);
        _pages.Window.Buttons = 2;
        await Pass(40);
        _sessions.SignIn(SessionSite.SimBrief);
        _pages.Window.SignIn = true;
        await Pass(5);
        _pages.Window.SignIn = false;
        _pages.Window.Buttons = 1;
        await Pass(2);
        Assert.All(_pages.Windows.SelectMany(w => w.Commands), c => Assert.Equal("look", c));
        Assert.Equal(0, _pages.Windows.Sum(w => w.Clicks));
    }
}
