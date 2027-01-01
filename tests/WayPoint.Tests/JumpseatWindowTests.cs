using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>The jumpseat's own window with a scripted page: written down before the click, one click, shown only when the pilot is needed.</summary>
public sealed class JumpseatWindowTests : IPageWindowHost, IPageWindow, IJumpseatTold
{
    private readonly ManualClock _clock = new();
    private readonly JumpseatWindow _window;
    private readonly List<string> _log = [], _did = [];
    private readonly List<JumpseatAt> _steps = [];
    private readonly List<int?> _unread = [];
    private readonly List<string?> _names = [];
    void IPageWindow.Name(string? title) => _names.Add(title);
    private JumpseatLook _look = JumpseatStepsTests.Box with { Chosen = "XEXA" };
    private Uri _address = JumpseatStepsTests.Routes;
    private PageRequest _request = null!;
    private Action<PageEnd> _ended = null!;
    private int _fronts, _hides;
    private bool _closed, _down;
    private string? _answer = """{"done":true}""";
    private Func<bool> _may = () => true;
    private string _check = """{"done":true}""";
    private JumpseatOver? _over;
    /// <summary>What it is told last is taken at once.</summary>
    private bool _takes = true;

    public JumpseatWindowTests()
    {
        _window = new(this, _clock, VamsysPages.At, _log.Add);
        _window.Begin(BookingSite.For(AirlineSite.Parse("airline.example")!), JumpseatStepsTests.Ask, this);
    }

    public Func<bool> MayShow { get; set; } = () => true;
    IPageWindow IPageWindowHost.Open(PageRequest request, Action<PageEnd> ended)
    {
        (_request, _ended) = (request, ended);
        return this;
    }
    Task<PageAnswer?> IPageWindow.AskAsync(string command, bool acts, int? document)
    {
        using var asked = JsonDocument.Parse(command);
        var what = asked.RootElement.GetProperty("do").GetString()!;
        if (what == "look" && _down) return Task.FromResult<PageAnswer?>(new(2, _address, null) { Down = true });
        if (what == "look") return Task.FromResult<PageAnswer?>(new(1, _address, JsonSerializer.Serialize(_look, JsonSerializerOptions.Web)));
        _did.Add(what + (acts ? "!" : ""));
        return Task.FromResult(what == "press" && _answer is null ? null : new PageAnswer(1, _address, what switch { "press" => _answer, "check" => _check, _ => """{"done":true}""" }));
    }
    void IPageWindow.Go(Uri address) => _address = address;
    void IPageWindow.Front() => _fronts++;
    void IPageWindow.Hide() => _hides++;
    void IPageWindow.Close() => _closed = true;
    void IDisposable.Dispose() { }

    void IJumpseatTold.Step(JumpseatAt at) => _steps.Add(at);
    void IJumpseatTold.Notices(int? unread)
    {
        _steps.Add(JumpseatAt.NoticesFirst);
        _unread.Add(unread);
    }
    Task<bool> IJumpseatTold.MayPressAsync()
    {
        _did.Add("may");
        var may = _may();
        if (!may) _window.Stop();
        return Task.FromResult(may);
    }
    void IJumpseatTold.Over(JumpseatOver over)
    {
        _over = over;
        if (_takes) _window.Took(JumpseatStepsTests.Ask);
    }

    private async Task Look(int seconds)
    {
        for (var i = 0; i < seconds * 2; i++)
        {
            await _window.LookAsync();
            _clock.Advance(TimeSpan.FromMilliseconds(500));
        }
    }

    [Fact]
    public void The_choice_page_never_says_signed_out()
    {
        var choice = new Uri("https://airline.example/select");
        Assert.Null(JumpseatWindow.SessionOf(JumpseatStepsTests.Box with { Path = choice.AbsolutePath, SignIn = true }, choice, VamsysPages.Paths));
        Assert.Equal(SessionState.SignedOut,
            JumpseatWindow.SessionOf(JumpseatStepsTests.Box with { Path = JumpseatStepsTests.Routes.AbsolutePath, SignIn = true }, JumpseatStepsTests.Routes, VamsysPages.Paths));
    }

    [Fact]
    public async Task Checked_then_written_down_then_clicked_once_in_a_hidden_window_of_its_own()
    {
        Assert.Equal(("Jumpseat in vAMSYS · wayPoint", VamsysPages.Jumpseat), (_request.Title, _request.Script));
        await Look(5);
        Assert.Equal(["check", "may", "press!"], _did);
        Assert.Null(_over);
        _look = JumpseatStepsTests.List with { Arrived = "XEXA", Menu = "XEXA" };
        await Look(1);
        Assert.Equal((new JumpseatOver(JumpseatAt.Reading, true, true), true, 0), (_over, _closed, _fronts));
        Assert.False(_window.Busy);
        Assert.DoesNotContain(_log, l => l.Contains("XEX") || l.Contains("airline.example"));
    }

    [Theory]
    [InlineData(0, JumpseatAt.Limited, false)]
    [InlineData(5, JumpseatAt.NoAnswer, true)]
    public async Task A_fault_of_the_site_ends_it_and_after_the_click_nobody_knows_what_it_did(int seconds, JumpseatAt at, bool pressed)
    {
        await Look(seconds);
        _down = true;
        await Look(1);
        Assert.Equal((new JumpseatOver(at, pressed), true, 0, pressed ? 1 : 0), (_over, _closed, _fronts, _did.Count(d => d == "press!")));
    }

    [Fact]
    public async Task What_cannot_be_written_down_is_not_clicked()
    {
        _may = () => false;
        await Look(20);
        Assert.Equal(["check", "may"], _did);
        Assert.True(_closed);
    }

    [Fact]
    public async Task A_page_that_moved_or_grew_a_second_Submit_after_the_look_is_neither_written_down_nor_clicked()
    {
        // The page itself is asked again, and says no.
        _check = """{"done":false}""";
        await Look(60);
        Assert.Equal(["check", "check", "check"], _did);
        Assert.Equal((JumpseatAt.UnknownPage, false, 1), (_over!.At, _over.Pressed, _fronts));
    }

    [Fact]
    public async Task No_answer_is_waited_for_60_seconds_and_then_told_as_pressed()
    {
        await Look(55);
        Assert.Null(_over);
        Assert.False(_closed);
        await Look(10);
        Assert.Equal((new JumpseatOver(JumpseatAt.NoAnswer, true), true), (_over, _closed));
        Assert.Single(_did, "press!");
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("{}", true)]
    [InlineData("""{"done":false}""", false)]
    public async Task Only_the_scripts_own_no_means_not_clicked(string? answer, bool pressed)
    {
        _answer = answer;
        await Look(5);
        _ended(PageEnd.Crashed);
        Assert.Equal((pressed, pressed ? 0 : 1), (_over!.Pressed, _fronts));
        Assert.Single(_did, "press!");
    }

    [Fact]
    public async Task The_pilot_closing_it_ends_it_before_the_press_and_leaves_the_result_open_after()
    {
        _request.Hidden!();
        Assert.Equal(new JumpseatOver(JumpseatAt.Working, false), _over);
        var pressed = new JumpseatWindowTests();
        await pressed.Look(5);
        pressed._request.Hidden!();
        Assert.Equal(new JumpseatOver(JumpseatAt.NoAnswer, true), pressed._over);
    }

    [Fact]
    public async Task The_window_comes_forward_for_the_pilot_and_goes_away_again()
    {
        var page = _look;
        _look = _look with { Robot = true };
        await Look(6);
        Assert.Equal((1, 0), (_fronts, _hides));
        _look = page;
        await Look(1);
        Assert.Equal((1, 1), (_fronts, _hides));
        Assert.Equal([JumpseatAt.RobotCheck, JumpseatAt.Working], _steps);
    }

    [Fact]
    public async Task The_window_stays_with_the_pilot_while_they_read_the_notices_and_each_number_is_told()
    {
        (_address, _look) = (new("https://airline.example/phoenix/notams"), _look with { Path = "/phoenix/notams", Notices = new(true, true, 2) });
        await Look(300);
        _look = _look with { Notices = new(true, true, 1) };
        await Look(300);
        Assert.Equal((1, 0, false, "/phoenix/notams"), (_fronts, _hides, _closed, _address.AbsolutePath));
        Assert.Equal([JumpseatAt.NoticesFirst, JumpseatAt.NoticesFirst], _steps);
        Assert.Empty(_did);
        Assert.Equal([2, 1], _unread);
        Assert.Equal(["NOTAMs at vAMSYS · wayPoint"], _names);
    }

    [Fact]
    public async Task Stopped_on_a_page_it_does_not_know_the_window_stays_for_the_pilot_and_is_no_work_any_more()
    {
        _look = _look with { Known = false };
        await Look(15);
        Assert.Equal((JumpseatAt.UnknownPage, 1, false), (_over!.At, _fronts, _closed));
        Assert.Equal((false, true), (_window.Busy, _window.Left));
        Assert.Empty(_did);
        _window.Stop();
        Assert.True(_closed);
    }

    [Fact]
    public async Task A_window_left_for_the_pilot_whose_browser_ends_is_left_no_more()
    {
        _look = _look with { Known = false };
        await Look(15);
        var over = _over;
        _ended!(PageEnd.Crashed);
        Assert.Equal((false, true, false), (_window.Left, _closed, _window.Show()));
        // It was over already: nothing more is told.
        Assert.Same(over, _over);
    }

    [Theory]
    [InlineData("""{"done":false,"same":false,"at":"XEXC"}""", JumpseatAt.OtherAirline, null)]
    [InlineData("""{"done":false,"same":true,"at":"XEXC"}""", JumpseatAt.Elsewhere, "XEXC")]
    [InlineData("""{"done":false,"same":true,"at":"XEXB"}""", JumpseatAt.UnknownPage, null)]
    public async Task Why_the_script_did_not_click_is_told(string answer, JumpseatAt at, string? found)
    {
        _answer = answer;
        await Look(5);
        Assert.Equal((new JumpseatOver(at, false, Found: found), at == JumpseatAt.UnknownPage ? 1 : 0), (_over, _fronts));
    }

    [Fact]
    public async Task To_leave_the_window_closes_none_at_work()
    {
        await Look(5);
        _window.Leave();
        Assert.Equal((true, false), (_window.Busy, _closed));
        _look = JumpseatStepsTests.List with { Arrived = "XEXA", Menu = "XEXA" };
        await Look(1);
        Assert.Equal(new JumpseatOver(JumpseatAt.Reading, true, true), _over);
        // The one left for the pilot goes.
        var left = new JumpseatWindowTests();
        left._look = left._look with { Known = false };
        await left.Look(15);
        left._window.Leave();
        Assert.Equal((false, true), (left._window.Left, left._closed));
    }

    /// <summary>1.0.15 A4: over, and still busy until its last word is taken or the window is stopped.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task It_is_busy_until_its_last_word_is_taken_or_it_is_stopped(bool left, bool stopped)
    {
        _takes = false;
        if (left)
        {
            _look = _look with { Known = false };
            await Look(15);
        }
        else _request.Hidden!();
        Assert.NotNull(_over);
        Assert.Equal((true, true, left), (_window.Busy, _window.Ending, _window.Left));
        // Nothing of it is there to take back any more.
        Assert.False(_window.StopUnpressed());
        // Another ask's word, though it reads the same, takes nothing.
        _window.Took(JumpseatStepsTests.Ask with { });
        Assert.True(_window.Busy);
        if (stopped) _window.Stop();
        else _window.Took(JumpseatStepsTests.Ask);
        Assert.Equal((false, false), (_window.Busy, _window.Ending));
    }

    [Fact]
    public async Task Nothing_is_done_while_the_screen_is_locked()
    {
        MayShow = () => false;
        await Look(30);
        Assert.Empty(_did);
        Assert.Null(_over);
    }

    [Fact]
    public void Without_a_runtime_it_is_said()
    {
        _ended(PageEnd.NotAvailable);
        Assert.Equal(new JumpseatOver(JumpseatAt.NoWindow, false), _over);
    }

    [Fact]
    public void The_press_is_kept_under_one_name_and_anything_else_in_it_is_nothing()
    {
        using var folder = new TempFolder();
        var file = new JumpseatPressFile(folder.Path, _log.Add);
        var press = new JumpseatPress("airline.example", "XEXA", Support.T0);
        Assert.True(file.Save(press));
        Assert.Equal(press, file.Load());
        Assert.Equal(["jumpseat.json"], Directory.GetFiles(folder.Path).Select(Path.GetFileName));
        File.WriteAllText(Path.Combine(folder.Path, "jumpseat.json"), """{"host":"airline.example","icao":"../X"}""");
        Assert.Null(file.Load());
        file.Clear();
        Assert.Empty(Directory.GetFiles(folder.Path));
    }
}
