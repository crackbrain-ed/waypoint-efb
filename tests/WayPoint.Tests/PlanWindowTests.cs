using System.Text.Json;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Tests.Plugins;

namespace WayPoint.Tests;

/// <summary>A window host without a browser: the page is whatever the test says.</summary>
internal sealed class ScriptedPages : IPageWindowHost
{
    private readonly List<ScriptedWindow> _windows = [];
    public bool Unavailable;
    /// <summary>What every page says to every look, for the airline's lists and events; null for the pages as they are.</summary>
    public Func<Uri, object?>? Says;
    /// <summary>The site answers every page with a fault.</summary>
    public bool Down;
    /// <summary>What a filing page shows instead of the link's values.</summary>
    public Dictionary<string, string?> Shown { get; } = [];
    public Func<bool> MayShow { get; set; } = () => true;
    /// <summary>For a host started with it: the windows look only as a test moves it.</summary>
    public ManualClock Clock { get; } = new();
    /// <summary>wayPoint's own limit on the site, while it lasts.</summary>
    public OutsideHold? Limit;
    /// <summary>With it every page is one of the airline's site: counted, and held back as there.</summary>
    public OutsideCalls? Counted;
    public OutsideHold? Until(Uri start, int keep = 0) => Counted?.Until(OutsideSite.VamsysPage, keep) ?? Limit;
    public IReadOnlyList<ScriptedWindow> Windows { get { lock (_windows) return _windows.ToList(); } }
    public ScriptedWindow Window => Windows[^1];
    /// <summary>What was opened so far is left out from here on: the checks of a setup.</summary>
    public void Forget() { lock (_windows) _windows.Clear(); }

    /// <summary>Waits for the checks a switch asked for, and leaves their windows out.</summary>
    public async Task ForgetChecks(Host host)
    {
        await host.Command((_, _) => true);
        Forget();
    }

    /// <summary>A page of the airline's list, read whole: no flight, and no booking open.</summary>
    public static object EmptyList(Uri address) => new
    {
        ready = true, origin = 1, path = address.AbsolutePath, signIn = false, robot = false, listRead = true, more = false, pageSize = false, mark = "1", rows = Array.Empty<object>(),
        from = (string?)null, passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = Array.Empty<string>(), chosen = (string?)null, choices = (int?)null,
    };

    public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
    {
        Counted?.Take(OutsideSite.VamsysPage);
        var window = new ScriptedWindow(request, ended, Shown) { Says = address => Says?.Invoke(address), Down = Down };
        lock (_windows) _windows.Add(window);
        if (Unavailable) ended(PageEnd.NotAvailable);
        return window;
    }

    public void Dispose() { }
}

internal sealed class ScriptedWindow : IPageWindow
{
    private readonly object _gate = new();
    private int _document;

    /// <param name="shown">For the filing page: values it shows instead of the link's.</param>
    public ScriptedWindow(PageRequest request, Action<PageEnd> ended, Dictionary<string, string?>? shown = null)
    {
        (Request, Ended) = (request, ended);
        foreach (var (name, value) in shown ?? []) Shown[name] = value;
        Load(request.Start);
    }

    public PageRequest Request { get; }
    public Action<PageEnd> Ended { get; }
    public Uri Address { get; private set; } = null!;
    public Dictionary<string, string?> Fields { get; private set; } = [];
    /// <summary>For a vAMSYS window: its route list departs from this airport.</summary>
    public string? Routes;
    public Func<Uri, object?>? Says;
    public int Buttons = 1, Clicks, Fronts, Behinds, Agains, Hides, Goes;
    public bool SignIn { get; set; }
    public bool Robot { get; set; }
    /// <summary>The site's security check stands before the page: no script is answered.</summary>
    public bool Check { get; set; }
    public bool Down { get; init; }
    /// <summary>The options of the type field, as value and text.</summary>
    public List<(string Value, string Text)> Airframes { get; } = [];
    /// <summary>Every command's name, with a mark for one that acts.</summary>
    public List<string> Commands { get; } = [];
    /// <summary>Every press as it was sent.</summary>
    public List<string> Pressed { get; } = [];
    /// <summary>Everything that was sent into the page.</summary>
    public List<string> Sent { get; } = [];
    public bool Closed;
    /// <summary>Run when a press arrives, before it is judged: the page changing under it.</summary>
    public Action? BeforePress;

    /// <summary>A new document with the values its address carries.</summary>
    public void Load(Uri address)
    {
        if (Filing)
        {
            lock (_gate)
            {
                (Address, _document) = (address, _document + 1);
                var text = VatsimForm.Text(new Uri("https://my.vatsim.net/pilots/flightplan" + address.Query));
                Fields = new()
                {
                    ["callsign"] = text?.Callsign ?? "", ["type"] = text?.Type ?? "", ["departure"] = text?.Departure ?? "",
                    ["destination"] = text?.Destination ?? "", ["alternate"] = text?.Alternate ?? "", ["level"] = text?.Level ?? "",
                    ["offBlock"] = text?.OffBlock ?? "", ["route"] = text?.Route ?? "",
                };
                foreach (var (name, value) in Shown) Fields[name] = value;
            }
            return;
        }
        lock (_gate)
        {
            (Address, _document) = (address, _document + 1);
            Fields = address.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2))
                .ToDictionary(p => p[0], p => (string?)Uri.UnescapeDataString(p[1]));
        }
    }

    public Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
    {
        using var asked = JsonDocument.Parse(command);
        var root = asked.RootElement;
        var press = root.GetProperty("do").GetString() == "press";
        lock (Commands)
        {
            Commands.Add(root.GetProperty("do").GetString() + (acts ? "!" : ""));
            Sent.Add(command);
            if (press) Pressed.Add(command);
        }
        if (Down) return Task.FromResult<PageAnswer?>(Closed ? null : new(_document, Address, null) { Down = true });
        if (Check) return Task.FromResult<PageAnswer?>(Closed ? null : new(_document, Address, null) { Check = true });
        if (Says?.Invoke(Address) is { } says) return Task.FromResult<PageAnswer?>(Closed ? null : new(_document, Address, JsonSerializer.Serialize(says)));
        if (Filing) return Task.FromResult(AskFiling(root, press, document));
        if (Routes is { } icao)
            return Task.FromResult<PageAnswer?>(Closed ? null : new(_document, Address, JsonSerializer.Serialize(new WayPoint.Core.Plugins.Contracts.BookingLook(true, 1, Address.AbsolutePath,
                false, false, true, [icao], 0, false, null, null, null, 0, null, null, null, [], null, false, false, 0, []), JsonSerializerOptions.Web)));
        if (press) BeforePress?.Invoke();
        lock (_gate)
        {
            if (Closed || (document is { } d && d != _document)) return Task.FromResult<PageAnswer?>(null);
            object answer;
            if (press)
            {
                var ok = root.GetProperty("origin").GetDouble() == _document && Buttons == 1
                    && root.GetProperty("values").EnumerateObject().All(p => Fields.GetValueOrDefault(p.Name) == p.Value.GetString());
                if (ok) Clicks++;
                answer = new { pressed = ok };
            }
            else
            {
                // The look of the sign-in asks for no field.
                var names = root.TryGetProperty("fields", out var sent) ? sent.EnumerateArray().Select(n => n.GetString()!) : [];
                answer = new { ready = true, signIn = SignIn, robot = Robot, buttons = Buttons, origin = _document, fields = names.ToDictionary(n => n, n => Fields.GetValueOrDefault(n)),
                    airframes = Airframes.Select(a => new { value = a.Value, text = a.Text }).ToArray() };
            }
            return Task.FromResult<PageAnswer?>(new(_document, Address, JsonSerializer.Serialize(answer)));
        }
    }

    /// <summary>The window is on the myVATSIM filing page.</summary>
    public bool Filing => (Request.Title.Contains("myVATSIM", StringComparison.Ordinal) || Request.Title.Contains("VATSIM", StringComparison.Ordinal));
    /// <summary>What the filing page shows instead of the link's values.</summary>
    public Dictionary<string, string?> Shown { get; } = [];

    private PageAnswer? AskFiling(JsonElement root, bool press, int? document)
    {
        lock (_gate)
        {
            if (Closed || (document is { } d && d != _document)) return null;
            object answer;
            if (press)
            {
                var ok = root.GetProperty("origin").GetDouble() == _document && Buttons == 1
                    && root.GetProperty("values").EnumerateObject().All(p => Fields.GetValueOrDefault(p.Name) == p.Value.GetString());
                if (ok) Clicks++;
                answer = new { pressed = ok };
            }
            else answer = new { ready = true, signIn = SignIn, robot = Robot, origin = _document, errors = 0, buttons = Buttons, usable = Buttons, fields = Fields };
            return new(_document, Address, JsonSerializer.Serialize(answer));
        }
    }

    public void Go(Uri address)
    {
        Goes++;
        Load(address);
    }

    public void Front() => Fronts++;
    public void ShowBehind() => Behinds++;
    public void Again()
    {
        Agains++;
        Front();
    }
    public void Hide() => Hides++;
    public string? Named { get; private set; }
    public void Name(string? title) => Named = title;
    public void Close() => Closed = true;
}

public class PlanWindowTests
{
    private sealed class Told : IPlanJobTold
    {
        public readonly List<MakingAt> Steps = [];
        public int Asked, Briefings, NoWindows, Browsers;
        public bool May = true;
        public Action? Asking;

        public bool SwitchedOn { get; set; } = true;
        public void Step(MakingStep step) { lock (Steps) Steps.Add(step.At); }
        public Task<bool> MayPressAsync()
        {
            Asked++;
            Asking?.Invoke();
            return Task.FromResult(May);
        }
        public void NotPressed() { }
        public void BriefingSeen() => Briefings++;
        public void NoWindow() => NoWindows++;
        public void NoPage() => NoWindows++;
        public void UseBrowser() => Browsers++;
    }

    private static readonly Uri Address = new("https://dispatch.simbrief.com/options/custom?orig=XEXA&dest=XEXB&static_id=wp-1");
    private static readonly Uri Briefing = new("https://dispatch.simbrief.com/briefing/latest");

    private readonly ScriptedPages _pages = new();
    private readonly ManualClock _clock = new();
    private readonly Told _told = new();
    private readonly List<string> _log = [];
    private readonly PlanWindow _window;

    public PlanWindowTests() => _window = new(_pages, _clock, SimBriefPlugged.Place, _log.Add);

    private PlanJob Job(string flight = "f1", bool pressed = false, bool presses = true) =>
        new(flight, Address, [new("orig", "From", "XEXA", PlanningValue.From), new("dest", "To", "XEXB", PlanningValue.To), new("static_id", "wayPoint's plan id", "wp-1", PlanningValue.Tag)], pressed, _told, presses) { On = SimBriefPlugged.Making };

    private async Task Pass(double seconds)
    {
        for (var t = 0d; t < seconds; t += 0.5)
        {
            _clock.Advance(PlanWindow.Every);
            await _window.LookAsync();
        }
    }

    [Fact]
    public async Task One_press_then_the_briefing_closes_the_window()
    {
        _window.Make(Job());
        Assert.Equal("wp-1", _window.Making);
        await Pass(6);
        Assert.Equal((1, 1), (_pages.Window.Clicks, _told.Asked));
        _pages.Window.Load(Briefing);
        await Pass(1);
        Assert.Equal((1, true), (_told.Briefings, _pages.Window.Closed));
        Assert.Null(_window.Making);
        Assert.Equal([MakingAt.Working, MakingAt.Pressed], _told.Steps);
    }

    [Fact]
    public async Task A_page_that_changes_between_look_and_press_gets_no_click()
    {
        _window.Make(Job());
        _pages.Window.BeforePress = () => _pages.Window.Load(Address);
        await Pass(6);
        Assert.Equal(0, _pages.Window.Clicks);
    }

    [Fact]
    public async Task A_refused_press_clicks_nothing_and_is_not_asked_again()
    {
        _told.May = false;
        _window.Make(Job());
        await Pass(30);
        Assert.Equal((0, 1), (_pages.Window.Clicks, _told.Asked));
    }

    [Fact]
    public async Task Open_the_window_shows_it_after_a_refused_press()
    {
        _told.May = false;
        _window.Make(Job());
        await Pass(10);
        _window.Make(Job());
        Assert.Equal((1, 0, 1), (_pages.Window.Fronts, _pages.Window.Clicks, _told.Asked));
        // The flight has said why itself: the job adds no words of its own.
        Assert.DoesNotContain(MakingAt.NotRecorded, _told.Steps);
        await Pass(10);
        Assert.Equal(0, _pages.Window.Hides);
    }

    [Fact]
    public async Task A_new_page_after_a_refused_press_does_not_say_wayPoint_pressed()
    {
        _told.May = false;
        _window.Make(Job());
        await Pass(10);
        _pages.Window.Load(Address);
        _pages.Window.Buttons = 0;
        await Pass(5);
        Assert.DoesNotContain(MakingAt.Pressed, _told.Steps);
    }

    [Fact]
    public async Task A_job_stopped_while_the_press_is_recorded_clicks_nothing()
    {
        _told.Asking = _window.Stop;
        _window.Make(Job());
        await Pass(10);
        Assert.Equal((0, true), (_pages.Window.Clicks, _pages.Window.Closed));
    }

    [Fact]
    public void The_same_flight_keeps_its_window_and_another_replaces_it()
    {
        _window.Make(Job());
        _window.Make(Job());
        Assert.Equal((1, 0), (_pages.Windows.Count, _pages.Window.Fronts));
        _window.Make(Job("f2"));
        Assert.Equal((2, true), (_pages.Windows.Count, _pages.Windows[0].Closed));
        // What the old window says now is dropped.
        _told.Steps.Clear();
        _pages.Windows[0].Ended(PageEnd.Crashed);
        Assert.Empty(_told.Steps);
    }

    [Theory]
    [InlineData(PageEnd.Crashed)]
    public void A_window_that_ends_is_closed_and_the_next_Make_opens_another(PageEnd end)
    {
        _window.Make(Job());
        _pages.Window.Ended(end);
        Assert.Equal(MakingAt.Closed, _told.Steps[^1]);
        _window.Make(Job(pressed: true));
        Assert.Equal(2, _pages.Windows.Count);
        Assert.Equal(MakingAt.Pressed, _told.Steps[^1]);
    }

    [Fact]
    public void No_window_is_told_once()
    {
        _pages.Unavailable = true;
        _window.Make(Job());
        Assert.Equal(1, _told.NoWindows);
        Assert.Null(_window.Making);
    }

    private async Task SignedOut()
    {
        _pages.Window.SignIn = true;
        await Pass(1);
    }

    [Fact]
    public async Task The_window_is_hidden_while_wayPoint_works_and_shown_only_when_asked_for()
    {
        _window.Make(Job());
        Assert.Equal(0, _pages.Window.Fronts);
        await SignedOut();
        Assert.Equal(0, _pages.Window.Fronts);
        _window.Make(Job());
        Assert.Equal((1, 0), (_pages.Window.Fronts, _pages.Window.Hides));
        _pages.Window.SignIn = false;
        await Pass(6);
        Assert.Equal((1, 1), (_pages.Window.Clicks, _pages.Window.Hides));
        _pages.Window.Load(Briefing);
        await Pass(1);
        Assert.Equal((1, true), (_pages.Window.Fronts, _pages.Window.Closed));
    }

    [Fact]
    public async Task While_it_cannot_be_shown_nothing_is_looked_at_or_pressed()
    {
        _pages.MayShow = () => false;
        _window.Make(Job());
        await Pass(30);
        Assert.Empty(_pages.Window.Commands);
        _pages.MayShow = () => true;
        await Pass(6);
        Assert.Equal(1, _pages.Window.Clicks);
    }

    [Fact]
    public async Task The_pilot_closing_it_ends_the_job_and_nothing_is_pressed_after()
    {
        _window.Make(Job());
        await Pass(1);
        _pages.Window.Request.Hidden!();
        Assert.Equal((MakingAt.Closed, true, false), (_told.Steps[^1], _pages.Window.Closed, ((IPlanHandOver)_window).Busy));
        await Pass(10);
        Assert.Equal((0, 0), (_pages.Window.Clicks, _told.Asked));
        _window.Make(Job());
        Assert.Equal((2, 0), (_pages.Windows.Count, _pages.Window.Fronts));
    }

    [Fact]
    public async Task Without_the_switch_the_pilot_presses_and_may_change_any_field()
    {
        _window.Make(Job(presses: false));
        _pages.Window.Fields["orig"] = "XZZZ";
        await Pass(30);
        Assert.Equal((0, 0), (_pages.Window.Clicks, _told.Asked));
        Assert.Equal([MakingAt.Yours], _told.Steps);
        Assert.DoesNotContain(_pages.Window.Commands, c => c.EndsWith('!'));
        _pages.Window.Load(Briefing);
        await Pass(1);
        Assert.Equal((1, true), (_told.Briefings, _pages.Window.Closed));
    }

    [Fact]
    public async Task Without_the_switch_a_sign_in_that_lost_the_values_opens_the_filled_page_again()
    {
        _window.Make(Job(presses: false));
        await SignedOut();
        _pages.Window.SignIn = false;
        _pages.Window.Load(new("https://dispatch.simbrief.com/home"));
        await Pass(8);
        Assert.Equal((1, Address), (_pages.Window.Goes, _pages.Window.Address));
        Assert.Equal(MakingAt.Yours, _told.Steps[^1]);
    }

    [Fact]
    public void The_notices_own_choice_reaches_the_flight()
    {
        _window.Make(Job());
        _pages.Window.Request.Browser!();
        Assert.Equal(1, _told.Browsers);
    }

    [Fact]
    public async Task A_form_that_was_on_the_screen_and_is_opened_again_is_the_pilots_to_press()
    {
        _window.Make(Job());
        await SignedOut();
        _window.Make(Job());
        _pages.Window.SignIn = false;
        _pages.Window.Load(Address);
        await Pass(1);
        _pages.Window.Load(Address);
        await Pass(10);
        Assert.Equal((1, 0, 0), (_pages.Window.Fronts, _pages.Window.Clicks, _told.Asked));
        Assert.Equal(MakingAt.Yours, _told.Steps[^1]);
    }

    [Fact]
    public async Task A_robot_check_after_a_sign_in_is_left_to_the_pilot_and_then_goes_on()
    {
        _window.Make(Job());
        await SignedOut();
        _pages.Window.SignIn = false;
        _pages.Window.Robot = true;
        await Pass(8);
        Assert.Equal((MakingAt.RobotCheck, 0), (_told.Steps[^1], _pages.Window.Clicks));
        _pages.Window.Robot = false;
        await Pass(6);
        Assert.Equal(1, _pages.Window.Clicks);
    }

    [Fact]
    public async Task The_log_holds_step_names_only()
    {
        _window.Make(Job());
        _pages.Window.Fields["orig"] = "XZZZ";
        await Pass(15);
        Assert.Equal(["SimBrief window: working", "SimBrief window: differs"], _log);
    }
}
