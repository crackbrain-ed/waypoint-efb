using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// K23, risk 1: the three presses on the airline's pages, with a plugin that does with each what it likes. The page has one press at
/// most, and what is said of it is the page's own word.
/// </summary>
public sealed class AirlinePressTests
{
    private static readonly BookingSite Site = BookingSite.For(AirlineSite.Parse("airline.example")!);
    private static readonly BookingValues Values = new("XEXA", "XEXB", "X-EXMP", "XMP900", Support.At(3600), "Offline");

    private static object Form(Uri at) => new BookingLook(true, 1, at.AbsolutePath, false, false, false, [], 0, false, "XEXA", "XEXB", "X-EXMP", 0, "XMP900", "11:00", "time", ["UTC"],
        "Offline", true, true, 1, []);

    private static object Choice(Uri at) => new
    {
        ready = true, origin = 1, path = at.AbsolutePath, signIn = false, robot = false, listRead = at.AbsolutePath != "/select", more = false, pageSize = false, mark = "", rows = at.AbsolutePath == "/select" ? [] : new[] { new { to = "XEXB", from = "XEXA", flight = "XMP12", @operator = "Example Air", types = "XTWN", departs = "10:05", arrives = "12:05", duration = "2:00", days = "Daily", zones = new[] { "UTC" } } },
        pilot = "EXA0000",
        from = (string?)null, passengers = (string?)null, level = (string?)null, alternate = (string?)null, aircraft = Array.Empty<string>(),
        airlines = at.AbsolutePath != "/select" ? null : new { cards = new[] { new { id = "901", name = "Example Air", prefix = "EXA", pilot = "EXA0000" }, new { id = "902", name = "Sample Air", prefix = "EXB", pilot = "EXB0001" } } },
    };

    /// <summary>One of the three on a page of its own, up to its press and past it.</summary>
    private sealed class One(string which, PressingAirline plugin) : IBookingJobTold, IJumpseatTold
    {
        /// <summary>
        /// What the plugin's calls are timed with. It stands until <see cref="GivesUp"/>, so a busy PC makes no call too late, neither a
        /// reading of the page nor the press.
        /// </summary>
        private readonly ManualClock _pluginTime = new();
        public readonly PressedPages Pages = new();
        public readonly ManualClock Clock = new();
        public readonly List<string> Log = [];
        public readonly List<BookingStep> Steps = [];
        public int Yeses;
        public bool SwitchedOn { get; set; } = true;
        public Action Asking = () => { };
        /// <summary>After each look, before any time goes by.</summary>
        public Func<Task> Looked = () => Task.CompletedTask;
        public JumpseatOver? Over;
        public AirlineSwitchAt? Switched;
        /// <summary>Takes the press back, as the session does.</summary>
        public Func<bool> TakeBack = () => false;
        public Action Stop = () => { };

        void IBookingJobTold.Step(BookingStep step) => Steps.Add(step);
        async Task<DateTimeOffset?> IBookingJobTold.MayPressAsync(BookingValues read) => await Yes() ? Clock.GetUtcNow() : null;
        void IBookingJobTold.NotMade(DateTimeOffset recorded, bool noPart) { }
        void IBookingJobTold.Booked(string number) { }
        void IBookingJobTold.At(string icao) { }
        void IBookingJobTold.NoWindow() { }
        void IJumpseatTold.Step(JumpseatAt at) { }
        Task<bool> IJumpseatTold.MayPressAsync() => Yes();
        void IJumpseatTold.Over(JumpseatOver over) => Over = over;

        /// <summary>
        /// The time a call of the plugin is waited for goes by, for the one that hangs now. The wait may begin a moment after the call,
        /// so the time goes on until the core has said that it gave the call up.
        /// </summary>
        public async Task GivesUp()
        {
            bool Given() => plugin.Log.Any(l => l.Contains("no answer in time"));
            for (var i = 0; i < 20000 && !Given(); i++)
            {
                _pluginTime.Advance(new PluginLimits().Elsewhere + PluginOutside.Limit);
                await Task.Delay(1);
            }
            Assert.True(Given());
        }

        private Task<bool> Yes()
        {
            Yeses++;
            Asking();
            return Task.FromResult(true);
        }

        public async Task<One> Made()
        {
            AirlineSource? At(BookingSite s) => plugin.At(s, _pluginTime);
            Func<Task> look;
            switch (which)
            {
                case "book":
                    var booking = new BookingWindow(Pages, Clock, At, Log.Add);
                    (TakeBack, Stop, look) = (booking.TakeBack, booking.Stop, booking.LookAsync);
                    booking.Book(new("f1", Site, Values, false, this));
                    (Pages.Address, Pages.Looks) = (new(PressedPages.Base + "dispatch/1/2"), Form);
                    break;
                case "jumpseat":
                    var jumpseat = new JumpseatWindow(Pages, Clock, At, Log.Add);
                    (TakeBack, Stop, look) = (jumpseat.StopUnpressed, jumpseat.Stop, jumpseat.LookAsync);
                    jumpseat.Begin(Site, JumpseatStepsTests.Ask, this);
                    (Pages.Address, Pages.Looks) = (JumpseatStepsTests.Routes, _ => JumpseatStepsTests.Chosen);
                    break;
                default:
                    var lists = new AirlineListWindow(Pages, Clock, At, Log.Add);
                    (TakeBack, Stop, look) = (lists.TakeBackSwitch, lists.Stop, lists.LookAsync);
                    Pages.Looks = Choice;
                    // The airlines are known from a reading before.
                    lists.Read(Site, again: true);
                    for (var i = 0; i < 40 && lists.Busy; i++)
                    {
                        await look();
                        Clock.Advance(TimeSpan.FromMilliseconds(500));
                    }
                    lists.Switch(Site, "902", null, at => Switched = at, Yes, () => SwitchedOn);
                    break;
            }
            for (var i = 0; i < 30 && !(Pages.Pressed.Count > 0 && which != "book") && Over is null && Switched is null; i++)
            {
                await look();
                await Looked();
                Clock.Advance(TimeSpan.FromMilliseconds(500));
            }
            return this;
        }
    }

    /// <summary>A window that is stopped while the plugin has the press: from the moment the stop is back the plugin is told, and its form presses nothing.</summary>
    [Theory]
    [MemberData(nameof(Three))]
    public async Task A_stop_counts_at_once_for_the_plugin_and_for_its_press(string which)
    {
        (bool Told, bool Pressed)? seen = null;
        var plugin = new PressingAirline();
        var one = new One(which, plugin);
        plugin.Does = async (form, ct) =>
        {
            one.Stop();
            // The guard hands the plugin a token of its own: it follows the window's.
            for (var i = 0; i < 200 && !ct.IsCancellationRequested; i++) await Task.Delay(1);
            seen = (ct.IsCancellationRequested, (await form.PressAsync(default)).Is(out _));
            return Answer.Of(ActState.Done);
        };
        await one.Made();
        for (var i = 0; i < 2000 && seen is null; i++) await Task.Delay(1);
        Assert.Equal((true, false), seen!.Value);
        Assert.Empty(one.Pages.Pressed);
    }

    public static TheoryData<string> Three => ["book", "jumpseat", "switch"];

    [Theory]
    [MemberData(nameof(Three))]
    public async Task A_plugin_that_asks_again_and_again_has_one_press(string which)
    {
        List<bool> given = [];
        IOpenForm? kept = null;
        var plugin = new PressingAirline();
        plugin.Does = async (form, ct) =>
        {
            kept = form;
            for (var i = 0; i < 3; i++) given.Add((await form.PressAsync(ct)).Is(out _));
            return Answer.Of(ActState.Done);
        };
        var one = await new One(which, plugin).Made();
        // Also later, with what it kept.
        given.Add((await kept!.PressAsync(default)).Is(out _));
        Assert.Equal([true, false, false, false], given);
        Assert.Equal((1, 1, 1), (one.Pages.Pressed.Count, plugin.Asked, one.Yeses));
    }

    public static TheoryData<string, string> Idle
    {
        get
        {
            var all = new TheoryData<string, string>();
            foreach (var which in new[] { "book", "jumpseat", "switch" })
                foreach (var how in new[] { "throws", "does nothing", "says done", "hangs", "too late", "switched off" }) all.Add(which, how);
            return all;
        }
    }

    /// <summary>Nothing went to the page, so nothing was pressed: that is known, whatever the plugin says, and nothing it does later is a press.</summary>
    [Theory]
    [MemberData(nameof(Idle))]
    public async Task A_plugin_that_does_not_press_leaves_nothing_pressed_and_a_true_word(string which, string how)
    {
        IOpenForm? kept = null;
        var gone = Task.CompletedTask;
        var plugin = new PressingAirline();
        var one = new One(which, plugin);
        plugin.Does = async (form, ct) =>
        {
            kept = form;
            switch (how)
            {
                case "throws": throw new InvalidOperationException("Invented failure.");
                case "hangs":
                    gone = one.GivesUp();
                    await new TaskCompletionSource().Task;
                    break;
                case "says done": return Answer.Of(ActState.Done);
                case "too late":
                    one.Clock.SetWall(one.Clock.GetUtcNow());
                    one.Clock.Advance(OnePress.YesLasts + TimeSpan.FromMilliseconds(1));
                    return await plugin.Press(form, ct);
                case "switched off":
                    one.SwitchedOn = false;
                    return await plugin.Press(form, ct);
            }
            return Answer.CantTell<ActState>("no");
        };
        // At once after its call, while the yes would still be good, and later.
        one.Looked = async () => { if (kept is not null) await kept.PressAsync(default); };
        await one.Made();
        await gone;
        await kept!.PressAsync(default);
        Assert.Empty(one.Pages.Pressed);
        // Asked for once and never again.
        Assert.Equal((1, 1), (one.Yeses, plugin.Asked));
        if (which == "book") Assert.Equal((BookingAt.NotPressed, true), (one.Steps[^1].At, one.Steps[^1].NoPart));
        if (which == "jumpseat") Assert.Equal((JumpseatAt.NotPressed, false), (one.Over!.At, one.Over.Pressed));
        if (which == "switch") Assert.Equal(AirlineSwitchAt.NotPressed, one.Switched);
        Assert.DoesNotContain(one.Log, l => l.Contains("Invented") || l.Contains("XEX") || l.Contains("EXA0000") || l.Contains("Sample"));
    }

    /// <summary>The page has it: from then on only its own word counts, not the plugin's.</summary>
    [Theory]
    [InlineData("throws")]
    [InlineData("can't tell")]
    [InlineData("hangs")]
    public async Task A_plugin_that_fails_after_the_press_changes_nothing_of_what_the_page_said(string how)
    {
        foreach (var which in new[] { "book", "jumpseat", "switch" })
        {
            var gone = Task.CompletedTask;
            var plugin = new PressingAirline();
            var one = new One(which, plugin);
            plugin.Does = async (form, ct) =>
            {
                await form.PressAsync(ct);
                if (how == "throws") throw new InvalidOperationException("Invented failure.");
                if (how == "hangs")
                {
                    gone = one.GivesUp();
                    await new TaskCompletionSource().Task;
                }
                return Answer.CantTell<ActState>("no");
            };
            await one.Made();
            await gone;
            Assert.Single(one.Pages.Pressed);
            if (which == "book") Assert.Equal(BookingAt.Pressed, one.Steps[^1].At);
            // It waits for what the page shows, as after any press.
            Assert.Equal((null, null), (one.Over, one.Switched));
        }
    }

    [Theory]
    [InlineData("""{"done":false}""", BookingAt.NotPressed)]
    [InlineData("""{"done":false,"airline":"other"}""", BookingAt.OtherAirline)]
    [InlineData("""{"done":true,"airline":"unread"}""", BookingAt.Pressed)]
    [InlineData("""{"done":"false"}""", BookingAt.CantTell)]
    [InlineData("{}", BookingAt.CantTell)]
    [InlineData("null", BookingAt.CantTell)]
    [InlineData(null, BookingAt.CantTell)]
    [InlineData("long", BookingAt.CantTell)]
    [InlineData("breaks", BookingAt.CantTell)]
    public async Task What_the_page_says_to_the_booking_is_pressed_not_pressed_or_can_t_tell(string? says, BookingAt at)
    {
        var one = new One("book", new());
        one.Pages.Breaks = says == "breaks";
        one.Pages.Says = says == "long" ? """{"done":false}""" + new string(' ', PluginPages.LongestAnswer) : says;
        await one.Made();
        Assert.Equal((at, false, 1, 1), (one.Steps[^1].At, one.Steps[^1].NoPart, one.Pages.Pressed.Count, one.Yeses));
    }

    /// <summary>An answer slower than the plugin is waited for is still the page's answer, as before.</summary>
    [Fact]
    public async Task A_slow_page_is_waited_for_after_the_plugin_was_given_up()
    {
        var slow = new TaskCompletionSource();
        var one = new One("book", new());
        one.Pages.Answers = slow.Task;
        var made = one.Made();
        for (var i = 0; i < 20000 && !one.Pages.HasPress; i++) await Task.Delay(1);
        Assert.True(one.Pages.HasPress);
        await one.GivesUp();
        await Task.WhenAny(made, Task.Delay(1500));
        Assert.False(made.IsCompleted);
        slow.SetResult();
        await made;
        Assert.Equal((BookingAt.Pressed, 1), (one.Steps[^1].At, one.Pages.Pressed.Count));
    }

    /// <summary>Taken back while the plugin has it: the page never gets it. Once the page has it, it can't be taken back, and that is said.</summary>
    [Theory]
    [MemberData(nameof(Three))]
    public async Task Taken_back_it_is_never_made_and_once_made_it_is_not_taken_back(string which)
    {
        bool? before = null, after = null;
        var plugin = new PressingAirline();
        var one = new One(which, plugin);
        plugin.Does = async (form, ct) =>
        {
            before = one.TakeBack();
            return await plugin.Press(form, ct);
        };
        await one.Made();
        Assert.True(before);
        Assert.Empty(one.Pages.Pressed);
        // The session took it back and says why: the window claims nothing of its own.
        Assert.DoesNotContain(one.Steps, s => s.At is BookingAt.NotPressed or BookingAt.CantTell or BookingAt.Pressed);
        Assert.Null(one.Over);

        var two = new One(which, plugin);
        plugin.Does = async (form, ct) =>
        {
            var said = await plugin.Press(form, ct);
            after = two.TakeBack();
            return said;
        };
        await two.Made();
        Assert.False(after);
        Assert.Single(two.Pages.Pressed);
    }

    /// <summary>Taken back between the question and the yes: the yes counts for nothing.</summary>
    [Theory]
    [MemberData(nameof(Three))]
    public async Task A_yes_taken_back_before_it_arrives_is_none(string which)
    {
        var plugin = new PressingAirline();
        var one = new One(which, plugin);
        one.Asking = () => Assert.True(one.TakeBack());
        await one.Made();
        Assert.Equal((1, 0, 0), (one.Yeses, plugin.Asked, one.Pages.Pressed.Count));
    }

    /// <summary>
    /// Point 1 and X37: the page gets the core's own text, made from what was judged, and the plugin what was judged. No number of a
    /// booking, no username and no address is among that.
    /// </summary>
    [Fact]
    public async Task The_plugin_is_given_the_judged_values_and_the_page_the_core_s_command()
    {
        var plugin = new PressingAirline();
        var book = await new One("book", plugin).Made();
        Assert.Equal(new BookingHandOver("XEXA", "XEXB", "X-EXMP", "XMP900", Support.At(3600), null), plugin.Booked);
        Assert.Equal(["Callsign", "DepartsAt", "From", "Network", "Registration", "To"], typeof(BookingHandOver).GetProperties().Select(p => p.Name).Order());
        Assert.Equal(BookingCommand.Press(Values, (BookingLook)Form(book.Pages.Address)), Assert.Single(book.Pages.Pressed));
        var move = await new One("jumpseat", plugin).Made();
        Assert.Equal(JumpseatCommand.Act("press", JumpseatStepsTests.Ask, JumpseatStepsTests.Chosen), Assert.Single(move.Pages.Pressed));
        var change = await new One("switch", plugin).Made();
        Assert.Equal(AirlineCommand.Pick(new("902", "Sample Air", "EXB", "EXB0001"), 1, "/select"), Assert.Single(change.Pages.Pressed));
        Assert.Equal(("XEXA", "Sample Air"), (plugin.Moved, plugin.Switched));
    }

    /// <summary>
    /// Point 5: two presses are open at once, and the plugin asks for the first where it was called for the second. The first page gets
    /// the first press, and the second one none, with nothing said to be pressed there.
    /// </summary>
    [Theory]
    [InlineData("book", "jumpseat")]
    [InlineData("book", "switch")]
    [InlineData("jumpseat", "book")]
    [InlineData("jumpseat", "switch")]
    [InlineData("switch", "book")]
    [InlineData("switch", "jumpseat")]
    public async Task A_form_of_one_press_is_good_for_no_other(string first, string second)
    {
        var plugin = new PressingAirline();
        TaskCompletionSource<IOpenForm> open = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource over = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Answer<string>? said = null;
        plugin.Does = async (form, ct) =>
        {
            if (open.TrySetResult(form))
            {
                await over.Task;
                return Answer.CantTell<ActState>("no");
            }
            said = await (await open.Task).PressAsync(ct);
            return Answer.Of(ActState.Done);
        };
        One one = new(first, plugin), two = new(second, plugin);
        one.Pages.Says = """{"done":true,"airline":"same","mine":"first"}""";
        var held = Task.Run(one.Made);
        await open.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await two.Made();
        over.SetResult();
        await held;
        Assert.Contains("first", said!.Is(out var json) ? json : "");
        Assert.Empty(two.Pages.Pressed);
        Assert.Single(one.Pages.Pressed);
        if (second == "book") Assert.True(two.Steps[^1].NoPart);
        if (second == "jumpseat") Assert.False(two.Over!.Pressed);
        if (second == "switch") Assert.Equal(AirlineSwitchAt.NotPressed, two.Switched);
        // And it is the first that knows of its press.
        if (first == "book") Assert.Equal(BookingAt.Pressed, one.Steps[^1].At);
        Assert.False(one.TakeBack());
    }
}
