using System.Drawing;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using System.Windows.Forms;
using WayPoint.App;
using WayPoint.Core.Pages;
using WayPoint.Core.Plans;
using WayPoint.Core.Setup;

namespace WayPoint.Tests;

/// <summary>Needs the real WebView2 runtime; skipped, with the reason, where there is none.</summary>
internal sealed class RuntimeFactAttribute : FactAttribute
{
    public RuntimeFactAttribute()
    {
        try { CoreWebView2Environment.GetAvailableBrowserVersionString(); }
        catch (Exception e) { Skip = $"No WebView2 runtime: {e.GetType().Name}"; }
    }
}

/// <summary>
/// The tests that start a real browser run in a fixed number of lanes: one at a time in each, the lanes beside each other and
/// beside the other tests. Mostly they wait, for the pages and for the product's own times. Without a limit, each with its
/// own browser processes, they would starve a PC of a few cores, and the product's time limits would be run out by the load,
/// not by a fault. Each test has a profile folder, a UI thread, a host and ports of its own. Balance the lanes by time.
/// </summary>
internal static class WebView2Tests
{
    /// <summary>
    /// The one lane of the tests that ask what is on the screen: visible, on top, minimised, full screen. A window that some
    /// other lane opens for the pilot can take the focus, which none of these asks for.
    /// </summary>
    public const string Shown = "WebView2 shown windows";
    public const string Cases = "WebView2 booking cases";
    public const string Changes = "WebView2 booking and changing pages";
    public const string Pilot = "WebView2 pilot's part and switches";
    public const string Lists = "WebView2 airline lists";
    public const string Jumpseat = "WebView2 jumpseats";

    public static readonly string[] Lanes = [Shown, Cases, Changes, Pilot, Lists, Jumpseat];
}

internal sealed class RuntimeTheoryAttribute : TheoryAttribute
{
    public RuntimeTheoryAttribute() => Skip = new RuntimeFactAttribute().Skip;
}

/// <summary>A UI thread of its own, as the tray's is: STA with a message loop.</summary>
internal sealed class UiThread : IDisposable
{
    private readonly Thread _thread;
    private readonly ApplicationContext _context = new();
    private Control _marshal = null!;

    public UiThread()
    {
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            _marshal = new Control();
            _ = _marshal.Handle;
            ready.Set();
            Application.Run(_context);
        }) { IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
    }

    public void Post(Action action)
    {
        try { _marshal.BeginInvoke(action); }
        catch (InvalidOperationException) { }
    }

    /// <summary>Runs on the thread and waits for it.</summary>
    public T Run<T>(Func<T> work) => (T)_marshal.Invoke(work);

    public void Stop()
    {
        Post(() => _context.ExitThread());
        _thread.Join(TimeSpan.FromSeconds(10));
    }

    public void Dispose() => Stop();
}

/// <summary>Pages of the test's own on 127.0.0.1.</summary>
internal sealed class LocalPages : IAsyncDisposable
{
    private WebApplication _web = null!;
    public Uri Origin { get; private set; } = null!;
    /// <summary>How often the icon the page names was asked for.</summary>
    public int IconAsked;

    public static async Task<LocalPages> Start(Func<string, string>? page = null, byte[]? icon = null, Func<string, int>? status = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0));
        var pages = new LocalPages { _web = builder.Build() };
        pages._web.MapGet("/file", () => Results.File([1, 2, 3], "application/octet-stream", "x.bin"));
        // A security check as Cloudflare serves one: the same address, 403, and a header that names it.
        pages._web.MapGet("/checked", (HttpContext http) =>
        {
            if (http.Request.Cookies.ContainsKey("passed")) return Results.Content("<!doctype html><p>behind the check</p>", "text/html");
            http.Response.Headers["cf-mitigated"] = "challenge";
            return Results.Content("<!doctype html><title>Just a moment...</title><script>setTimeout(function () { document.cookie = 'passed=1'; location.reload(); }, 3000)</script>",
                "text/html", statusCode: 403);
        });
        pages._web.MapGet("/check/{status:int}", (HttpContext http, int status) =>
        {
            http.Response.Headers["cf-mitigated"] = "challenge";
            return Results.Content("<!doctype html><p>a check that stays</p>", "text/html", statusCode: status);
        });
        pages._web.MapGet("/away", () => Results.Redirect("https://example.invalid/redirected"));
        if (icon is not null)
            pages._web.MapGet("/icon.png", () =>
            {
                Interlocked.Increment(ref pages.IconAsked);
                return Results.Bytes(icon, "image/png");
            });
        pages._web.MapGet("/204", () => Results.NoContent());
        pages._web.MapGet("/{**path}", (string? path) => Results.Content(page?.Invoke(path ?? "") ?? "<!doctype html><p>page</p>", "text/html",
            statusCode: status?.Invoke(path ?? "") ?? 200));
        await pages._web.StartAsync();
        pages.Origin = new(pages._web.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
        return pages;
    }

    public ValueTask DisposeAsync() => _web.DisposeAsync();
}

[Collection(WebView2Tests.Shown)]
public sealed class WebViewPageHostTests : IDisposable
{
    private const string Eval = "function (command) { return eval(command.js); }";
    private readonly TempFolder _folder = new(browser: true);
    private readonly UiThread _ui = new();
    private readonly RecordingUrlOpener _opener = new();

    public void Dispose()
    {
        _ui.Dispose();
        _folder.Dispose();
    }

    private WebViewPageHost Host_(bool localOnly = true) => new(_folder.Path, _ui.Post, _opener, localOnly);

    private static IPageWindow Open(WebViewPageHost host, LocalPages pages, List<PageEnd>? ends = null, string script = Eval, string path = "/") =>
        host.Open(new("Test", new Uri(pages.Origin, path), new PageRules([pages.Origin]), script), e => ends?.Add(e));

    private static async Task<PageAnswer> Js(IPageWindow window, string js, bool acts = false)
    {
        var until = DateTime.UtcNow + Support.Hung;
        while (true)
        {
            var answer = await window.AskAsync(JsonSerializer.Serialize(new { js }), acts);
            if (answer?.Json is not null) return answer;
            Assert.True(DateTime.UtcNow < until, "no answer from the page");
            await Task.Delay(50);
        }
    }

    [RuntimeFact]
    public async Task The_profile_is_in_the_data_folder_and_a_cookie_outlives_the_host()
    {
        await using var pages = await LocalPages.Start();
        using (var first = Host_())
        {
            var window = Open(first, pages);
            await Js(window, "document.cookie = 'kept=1; max-age=3600'; 1");
            await Task.Delay(1000);
            _ui.Run(() => { first.Dispose(); return 0; });
        }
        Assert.True(Directory.Exists(Path.Combine(_folder.Path, "window-profile")));
        await Task.Delay(2000);
        using var second = Host_();
        var again = await Js(Open(second, pages), "document.cookie");
        Assert.Contains("kept=1", again.Json);
    }

    [RuntimeFact]
    public async Task What_is_not_allowed_is_refused_and_nothing_of_the_programs_own_goes_to_the_browser()
    {
        await using var pages = await LocalPages.Start();
        using var host = Host_();
        var window = Open(host, pages);
        var first = await Js(window, "1");
        foreach (var address in new[] { "https://example.invalid/", "http://example.invalid/", "file:///C:/Windows/win.ini", "custom-thing:x", "/away" })
        {
            await Js(window, $"setTimeout(function () {{ location.href = '{address}'; }}, 100); 1");
            await Task.Delay(700);
            Assert.Equal(pages.Origin.Authority, (await Js(window, "location.host")).Address.Authority);
        }
        // A pop-up elsewhere that the pilot did not click: no window, and nothing in the browser.
        Assert.Contains("null", (await Js(window, "String(window.open('https://example.invalid/popup'))")).Json);
        await Js(window, "window.permission = ''; Notification.requestPermission().then(function (r) { permission = r; }); 1", acts: true);
        await Task.Delay(1500);
        Assert.Contains("denied", (await Js(window, "permission")).Json);
        await Js(window, "location.href = '/file'; 1");
        await Task.Delay(700);
        Assert.Contains("page", (await Js(window, "document.body.textContent")).Json);
        window.Go(new Uri("https://example.invalid/own"));
        await Task.Delay(500);
        Assert.Equal(first.Address.Authority, (await Js(window, "1")).Address.Authority);
        Assert.Empty(_opener.Clicked);
    }

    [RuntimeTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_shown_window_is_on_top_only_when_wayPoint_is(bool onTop)
    {
        await using var pages = await LocalPages.Start();
        using var host = Host_();
        (host.MayShow, host.OnTop) = (() => true, () => onTop);
        var window = (WebViewPageHost.Window)Open(host, pages);
        await Js(window, "1");
        window.Front();
        await DesktopRig.Until(() => _ui.Run(() => window.Visible), "shown");
        Assert.Equal(onTop, DesktopRig.Topmost(_ui.Run(() => window.Handle)));
    }

    [RuntimeTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_window_that_only_tells_something_is_shown_without_the_front_and_a_press_brings_it(bool onTop)
    {
        await using var pages = await LocalPages.Start();
        using var host = Host_();
        (host.MayShow, host.OnTop) = (() => true, () => onTop);
        var window = (WebViewPageHost.Window)Open(host, pages);
        await Js(window, "1");
        var activated = 0;
        _ui.Run(() => { ((Form)Control.FromHandle(window.Handle)!).Activated += (_, _) => activated++; return 0; });
        window.ShowBehind();
        await DesktopRig.Until(() => _ui.Run(() => window.Visible), "shown");
        Assert.Equal((0, onTop), (_ui.Run(() => activated), DesktopRig.Topmost(_ui.Run(() => window.Handle))));
        window.Hide();
        await DesktopRig.Until(() => !_ui.Run(() => window.Visible), "hidden");
        window.Front();
        await DesktopRig.Until(() => _ui.Run(() => window.Visible && activated > 0), "brought to the front");
        var handle = _ui.Run(() => window.Handle);
        DesktopRig.Place(handle, !onTop);
        Assert.Equal(!onTop, DesktopRig.Topmost(handle));
        window.Front();
        await DesktopRig.Until(() => DesktopRig.Topmost(handle) == onTop, $"on top: {onTop}");
    }

    [RuntimeTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_window_hidden_on_a_screen_that_has_gone_is_shown_on_one_there_is(bool snapped)
    {
        await using var pages = await LocalPages.Start();
        using var host = Host_();
        host.MayShow = () => true;
        var window = (WebViewPageHost.Window)Open(host, pages);
        await Js(window, "1");
        window.Front();
        await DesktopRig.Until(() => _ui.Run(() => window.Visible), "shown");
        var form = _ui.Run(() => (Form)Control.FromHandle(window.Handle)!);
        window.Hide();
        await DesktopRig.Until(() => !_ui.Run(() => window.Visible), "hidden");
        // As a screen that was unplugged leaves it.
        var last = Screen.AllScreens.MaxBy(s => s.Bounds.Right)!.Bounds;
        // Snapped beside the shared edge, only the invisible border reaches onto the screen that stays.
        _ui.Run(() => form.Location = snapped ? new(last.Right - 7, last.Top + 100) : new(30000, 100));

        window.Front();
        await DesktopRig.Until(() => _ui.Run(() => window.Visible), "shown again");

        Assert.True(_ui.Run(() =>
        {
            var client = form.RectangleToScreen(form.ClientRectangle);
            return Screen.AllScreens.Any(s => System.Drawing.Rectangle.Intersect(s.WorkingArea, client).Width >= 100);
        }));
    }

    [RuntimeFact]
    public async Task A_sites_security_check_is_left_alone_and_is_no_refusal()
    {
        await using var pages = await LocalPages.Start();
        using var host = Host_();
        var answered = new List<int>();
        var window = host.Open(new("Test", new Uri(pages.Origin, "/checked?raw=(A%20B-C/D)%0A"), new PageRules([pages.Origin]), Eval)
            { Answered = status => { lock (answered) answered.Add(status); } }, _ => { });
        PageAnswer? check = null;
        await Until(() => (check = window.AskAsync("""{"js":"document.title = 'touched'"}""", acts: false).Result) is { Check: true });
        Assert.Null(check!.Json);
        var after = await Js(window, "document.body.textContent");
        Assert.Contains("behind the check", after.Json);
        Assert.False(after.Check);
        lock (answered) Assert.Equal([200], answered);
    }

    // A window whose sign-in is on another host than its start. A page there named by a number answers with it.
    private sealed class SigningIn(LocalPages site, LocalPages signIn, WebViewPageHost host) : IAsyncDisposable
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Log = [];
        public IPageWindow Window = null!;
        public required Func<int> Starts;
        public int Turns;
        // An address the window may load, where nothing listens.
        public required Uri Gone;
        public Func<Task<bool>> Turn = () => Task.FromResult(true);

        public static async Task<SigningIn> Open(WebViewPageHostTests of, int start = 200, Func<Uri, string>? form = null, bool turnsPages = false)
        {
            SigningIn made = null!;
            var starts = 0;
            var signIn = await LocalPages.Start(status: path => int.TryParse(path, out var status) ? status : 404);
            var site = await LocalPages.Start(path => { if (path != "form") return ""; Interlocked.Increment(ref starts); return form?.Invoke(signIn.Origin) ?? "<!doctype html><p>form</p>"; }, status: _ => start);
            var gone = await LocalPages.Start();
            await gone.DisposeAsync();
            made = new(site, signIn, new(of._folder.Path, of._ui.Post, of._opener, localOnly: true, line => made.Log.Enqueue(line))) { Starts = () => Volatile.Read(ref starts), Gone = gone.Origin };
            made.Window = made.Host.Open(new("Test", new Uri(site.Origin, "/form?secret=XMARKER"), new PageRules([site.Origin, signIn.Origin, gone.Origin]), Eval)
                { OnlyTurnsPages = turnsPages, Turn = () => { Interlocked.Increment(ref made.Turns); return made.Turn(); } }, _ => { });
            return made;
        }

        public WebViewPageHost Host => host;
        public Uri Address(string path) => new(signIn.Origin, path);

        // Waits until the page stands. Its answer was judged by then: an ask is answered only once it has loaded.
        public Task At(string path) => Until(() => Window.AskAsync("""{"js":"1"}""", acts: false).Result is { } a && (a.Json is not null || a.Check || a.Down)
            && a.Address.AbsolutePath == path);

        // Waits until the start was loaded so often, and stands.
        public async Task Started(int times)
        {
            await Until(() => Starts() >= times);
            await At("/form");
            Assert.Equal(times, Starts());
            // As the job gave it, with all it carries.
            Assert.Contains("XMARKER", (await Js(Window, "location.search")).Json);
        }

        public Task Send(string path) => Js(Window, $"location.href = '{Address(path)}'; 1");

        // The page moves on by itself, as a form that is sent does.
        public async Task Go(string path)
        {
            await Send(path);
            await At(path);
        }

        public async ValueTask DisposeAsync()
        {
            host.Dispose();
            await site.DisposeAsync();
            await signIn.DisposeAsync();
        }
    }

    [RuntimeFact]
    public async Task A_sign_in_that_has_expired_opens_the_windows_start_again_once_until_the_pilot_presses()
    {
        await using var w = await SigningIn.Open(this);
        await w.Started(1);
        await w.Send("/419");
        await w.Started(2);
        Assert.Equal(1, w.Turns);
        // Expired once more: it stays, with no way round in circles.
        await w.Go("/419");
        Assert.Equal(1, w.Turns);
        w.Window.Again();
        await w.Started(3);
        Assert.Equal(2, w.Turns);
        // The button gives back the one reopen that needs no press.
        await w.Send("/419");
        await w.Started(4);
        Assert.Equal(3, w.Turns);
        Assert.Equal(Enumerable.Repeat("The window opens its start again: the page answered 419.", 3), w.Log);
    }

    [RuntimeFact]
    public async Task An_expired_page_after_the_pilots_own_press_on_the_page_opens_the_start_once_more()
    {
        await using var w = await SigningIn.Open(this);
        (w.Host.AtTheWindow, w.Host.Pressed) = (() => true, () => true);
        await w.Started(1);
        await w.Send("/419");
        await w.Started(2);
        await w.Send("/419");
        await w.Started(3);
        Assert.Equal(2, w.Turns);
    }

    [RuntimeFact]
    public async Task A_press_made_while_the_page_was_loading_is_none_on_that_page()
    {
        var pressed = 0;
        await using var w = await SigningIn.Open(this, form: _ =>
        {
            Interlocked.Exchange(ref pressed, 1);
            return "<!doctype html><p>form</p>";
        });
        (w.Host.AtTheWindow, w.Host.Pressed) = (() => true, () => Interlocked.Exchange(ref pressed, 0) == 1);
        await w.Started(1);
        await w.Send("/419");
        await w.Started(2);
        await w.Go("/419");
        Assert.Equal(1, w.Turns);
    }

    // The start moves on to an expired page by itself, for ever.
    [RuntimeTheory]
    [InlineData(false, 1)]
    [InlineData(true, WebViewPageHost.MostReopens)]
    public async Task A_page_that_moves_by_itself_is_no_press_and_even_presses_do_not_open_the_start_for_ever(bool presses, int most)
    {
        await using var w = await SigningIn.Open(this, form: signIn => $"<!doctype html><script>setTimeout(function () {{ location.href = '{new Uri(signIn, "/419")}'; }}, 500)</script>");
        (w.Host.AtTheWindow, w.Host.Pressed) = (() => true, () => presses);
        await Until(() => w.Starts() > most);
        await w.At("/419");
        Assert.Equal((most, most), (w.Turns, w.Log.Count));
    }

    [RuntimeFact]
    public async Task A_security_check_answered_419_does_not_use_up_the_one_reopen()
    {
        await using var w = await SigningIn.Open(this);
        await w.Go("/check/419");
        w.Window.Go(w.Address("/419"));
        await w.Started(2);
        Assert.Equal(1, w.Turns);
    }

    [RuntimeFact]
    public async Task A_page_that_did_not_load_is_opened_afresh_by_the_pilots_press()
    {
        await using var w = await SigningIn.Open(this);
        await w.Started(1);
        await Js(w.Window, $"location.href = '{new Uri(w.Gone, "/x")}'; 1");
        // Before the page has failed the press finds nothing to open again, and after it only the first does.
        await Until(() =>
        {
            w.Window.Again();
            return w.Starts() == 2;
        });
        await w.Started(2);
        Assert.Equal("The window opens its start again: the page did not load.", Assert.Single(w.Log));
    }

    // An answer with no page leaves the one before it standing, good or bad.
    [RuntimeTheory]
    [InlineData("/200", 0)]
    [InlineData("/404", 1)]
    public async Task A_move_that_brings_no_page_changes_nothing(string stands, int turns)
    {
        await using var w = await SigningIn.Open(this);
        await w.Go(stands);
        var document = (await Js(w.Window, "1")).Document;
        await w.Send("/204");
        // Asked with an answer again only once that move is over.
        await Until(() => w.Window.AskAsync("""{"js":"1"}""", acts: false).Result is { Json: not null } a && a.Document > document);
        w.Window.Again();
        if (turns > 0) await w.Started(2);
        else await Js(w.Window, "1");
        Assert.Equal(turns, w.Turns);
    }

    [RuntimeTheory]
    [InlineData("/500", true)]
    [InlineData("/599", true)]
    [InlineData("/404", false)]
    public async Task A_page_is_down_by_its_own_status_and_never_by_that_of_a_picture_or_a_script(string path, bool down)
    {
        await using var w = await SigningIn.Open(this, form: other => $"<!doctype html><img src='{other}500'><script src='{other}503'></script><iframe src='{other}500'></iframe><p>form</p>");
        await w.Started(1);
        Assert.False((await Js(w.Window, "1")).Down);
        await w.Send(path);
        PageAnswer? stands = null;
        await Until(() => (stands = w.Window.AskAsync("""{"js":"1"}""", acts: false).Result) is { } a && a.Address.AbsolutePath == path && (a.Down || a.Json is not null));
        Assert.Equal((down, down), (stands!.Down, stands.Json is null));
        w.Window.Again();
        await w.Started(2);
        Assert.False((await Js(w.Window, "1")).Down);
    }

    [RuntimeFact]
    public async Task The_programs_own_notice_is_no_error()
    {
        await using var w = await SigningIn.Open(this);
        await w.Go("/404");
        await Js(w.Window, "location.href = 'https://accounts.google.com/o/oauth2/v2/auth?client_id=example'; 1");
        await Until(() => w.Window.AskAsync("""{"js":"document.body.innerText"}""", acts: false).Result?.Json?.Contains("doesn't allow") == true);
        w.Window.Again();
        Assert.Contains("doesn't allow", (await Js(w.Window, "document.body.innerText")).Json);
        Assert.Equal(0, w.Turns);
    }

    [RuntimeFact]
    public async Task Two_presses_while_a_turn_is_waited_for_take_no_second_one()
    {
        await using var w = await SigningIn.Open(this);
        var turn = new TaskCompletionSource<bool>();
        w.Turn = () => turn.Task;
        await w.Go("/500");
        w.Window.Again();
        w.Window.Again();
        await w.At("/500");
        Assert.Equal(1, w.Turns);
        turn.SetResult(true);
        await w.Started(2);
        Assert.Equal(1, w.Turns);
    }

    [RuntimeFact]
    public async Task A_page_the_job_has_just_asked_for_is_not_replaced_by_the_start()
    {
        await using var w = await SigningIn.Open(this);
        await w.Go("/500");
        w.Window.Go(w.Address("/200"));
        w.Window.Again();
        await w.At("/200");
        Assert.Equal(0, w.Turns);
    }

    [RuntimeFact]
    public async Task A_window_that_only_turns_pages_opens_its_start_again_by_the_pilots_press_alone()
    {
        await using var w = await SigningIn.Open(this, turnsPages: true);
        await Js(w.Window, "1", acts: true);
        await w.Go("/419");
        Assert.Equal(0, w.Turns);
        w.Window.Again();
        await w.Started(2);
        Assert.Equal(1, w.Turns);
    }

    [RuntimeFact]
    public async Task A_start_that_always_answers_419_is_opened_again_once()
    {
        await using var w = await SigningIn.Open(this, start: 419);
        await w.Started(2);
        Assert.Equal((1, 1), (w.Turns, w.Log.Count));
    }

    [RuntimeFact]
    public async Task After_a_press_of_wayPoints_own_nothing_is_opened_again()
    {
        await using var w = await SigningIn.Open(this);
        await Js(w.Window, "1", acts: true);
        await w.Go("/419");
        w.Window.Again();
        await w.At("/419");
        Assert.Equal(0, w.Turns);
    }

    [RuntimeTheory]
    [InlineData("/200")]
    [InlineData("/422")]
    [InlineData("/check/419")]
    [InlineData("/check/403")]
    [InlineData("/401")]
    [InlineData("/403")]
    [InlineData("/429")]
    public async Task A_page_the_pilot_may_work_on_or_a_refusal_401_403_429_only_comes_to_the_front(string path)
    {
        await using var w = await SigningIn.Open(this);
        await w.Go(path);
        w.Window.Again();
        await w.At(path);
        Assert.Equal(0, w.Turns);
    }

    [RuntimeFact]
    public async Task Another_error_is_opened_afresh_only_when_the_pilot_presses()
    {
        await using var w = await SigningIn.Open(this);
        await w.Go("/500");
        w.Window.Front();
        await w.At("/500");
        Assert.Equal(0, w.Turns);
        w.Window.Again();
        await w.Started(2);
        Assert.Equal(1, w.Turns);
    }

    [RuntimeTheory]
    [InlineData(false, false, null)]
    [InlineData(true, true, null)]
    [InlineData(true, false, "/200")]
    [InlineData(true, false, "/500")]
    public async Task No_turn_at_the_site_or_a_page_or_press_that_came_meanwhile_leaves_the_window_as_it_is(bool may, bool press, string? page)
    {
        await using var w = await SigningIn.Open(this);
        // Completed on the test's thread: what follows is posted before the next ask.
        var turn = new TaskCompletionSource<bool>();
        w.Turn = () => turn.Task;
        await w.Go("/419");
        Assert.Equal(1, w.Turns);
        if (press) await Js(w.Window, "1", acts: true);
        if (page is not null) await w.Go(page);
        turn.SetResult(may);
        await w.At(page ?? "/419");
        Assert.Empty(w.Log);
    }

    [RuntimeFact]
    public async Task A_hidden_windows_page_runs_as_a_shown_one_does()
    {
        await using var pages = await LocalPages.Start();
        using var host = Host_();
        var window = (WebViewPageHost.Window)Open(host, pages);
        await Js(window, "window.frames_ = 0; (function f() { frames_++; requestAnimationFrame(f); })(); 1");
        // Frames are counted until there are more than ten: a page throttled as hidden runs none at all, a busy PC only runs them later.
        var seen = "";
        for (var until = DateTime.UtcNow + Support.Hung; !seen.Contains("true") && DateTime.UtcNow < until; await Task.Delay(100))
            seen = (await Js(window, "document.visibilityState + ' ' + (frames_ > 10)")).Json!;
        Assert.Contains("visible true", seen);
        Assert.False(_ui.Run(() => window.Visible));
    }

    [RuntimeFact]
    public async Task The_browsers_helpers_are_off()
    {
        await using var pages = await LocalPages.Start();
        using var host = Host_();
        var window = (WebViewPageHost.Window)Open(host, pages);
        await Js(window, "1");
        Assert.All((await window.SettingsAsync())!, s => Assert.False(s.Value, s.Key));
    }

    [RuntimeFact]
    public async Task A_hidden_window_answers_and_disposing_is_prompt_also_after_the_loop_has_ended()
    {
        await using var pages = await LocalPages.Start();
        var host = Host_();
        var ends = new List<PageEnd>();
        var window = (WebViewPageHost.Window)Open(host, pages, ends);
        await Js(window, "1");
        Assert.False(_ui.Run(() => window.Visible));
        _ui.Stop();
        var disposing = Task.Run(host.Dispose);
        Assert.Same(disposing, await Task.WhenAny(disposing, Task.Delay(5000)));
        Assert.Empty(ends);
    }

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private static async Task Until(Func<bool> done)
    {
        var until = DateTime.UtcNow + Support.Hung;
        while (!done())
        {
            Assert.True(DateTime.UtcNow < until, "timed out");
            await Task.Delay(50);
        }
    }

    [RuntimeFact]
    public async Task A_new_window_is_never_shown()
    {
        await using var pages = await LocalPages.Start();
        using var host = Host_();
        host.MayShow = () => true;
        var window = (WebViewPageHost.Window)Open(host, pages);
        await Js(window, "1");
        // Longer than the timer that follows the lock.
        await Task.Delay(1200);
        window.Hide();
        Assert.False(_ui.Run(() => window.Visible));
        Assert.Equal(0, host.Shows);
    }

    [RuntimeTheory]
    [InlineData(0x0010, 0)] // WM_CLOSE, as another program sends it
    [InlineData(0x0112, 0xF060)] // WM_SYSCOMMAND SC_CLOSE, as the X does
    public async Task A_close_that_is_not_wayPoints_own_hides_is_told_once_and_the_page_still_answers(int message, int wParam)
    {
        await using var pages = await LocalPages.Start();
        using var host = Host_();
        host.MayShow = () => true;
        var ends = new List<PageEnd>();
        var hidden = 0;
        var window = (WebViewPageHost.Window)host.Open(new("Test", pages.Origin, new PageRules([pages.Origin]), Eval,
            () => Interlocked.Increment(ref hidden)), ends.Add);
        window.Front();
        await Js(window, "1");
        await Until(() => _ui.Run(() => window.Visible));
        PostMessage(_ui.Run(() => window.Handle), (uint)message, wParam, 0);
        await Until(() => Volatile.Read(ref hidden) > 0);
        // It stays hidden: the pilot closed it, so it is wanted no more.
        await Task.Delay(1200);
        Assert.False(_ui.Run(() => window.Visible));
        Assert.Equal(1, Volatile.Read(ref hidden));
        Assert.Empty(ends);
        await Js(window, "1");
        window.Front();
        await Until(() => _ui.Run(() => window.Visible));
    }

    [RuntimeFact]
    public async Task Wanted_and_MayShow_together_decide_what_is_on_the_screen()
    {
        await using var pages = await LocalPages.Start();
        using var host = Host_();
        var may = false;
        host.MayShow = () => Volatile.Read(ref may);
        var window = (WebViewPageHost.Window)Open(host, pages);
        // Asked for before the browser is up: remembered.
        window.Front();
        await Js(window, "1");
        Assert.False(_ui.Run(() => window.Visible));
        Assert.Equal(0, host.Shows);
        Volatile.Write(ref may, true);
        await Until(() => _ui.Run(() => window.Visible));
        Volatile.Write(ref may, false);
        await Until(() => !_ui.Run(() => window.Visible));
        await Js(window, "1");
        Volatile.Write(ref may, true);
        await Until(() => _ui.Run(() => window.Visible));
        window.Hide();
        await Until(() => !_ui.Run(() => window.Visible));
        await Task.Delay(1200);
        Assert.False(_ui.Run(() => window.Visible));
    }

    [RuntimeFact]
    public async Task A_profile_that_cannot_be_used_is_not_available()
    {
        await using var pages = await LocalPages.Start();
        File.WriteAllText(Path.Combine(_folder.Path, "window-profile"), "a file where the folder is to be");
        using var host = Host_();
        var ends = new List<PageEnd>();
        Open(host, pages, ends);
        for (var i = 0; i < 200 && ends.Count == 0; i++) await Task.Delay(50);
        Assert.Equal([PageEnd.NotAvailable], ends);
    }

    /// <summary>A browser on its way out holds the profile for a moment; another set of arguments makes that certain here.</summary>
    [RuntimeFact]
    public async Task A_browser_refused_while_another_one_closes_is_tried_again()
    {
        await using var pages = await LocalPages.Start();
        using var first = Host_();
        var held = Open(first, pages);
        await Js(held, "1");
        var log = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var second = new WebViewPageHost(_folder.Path, _ui.Post, _opener, localOnly: false, log.Enqueue);
        var ends = new List<PageEnd>();
        var window = Open(second, pages, ends);
        for (var i = 0; i < 200 && log.IsEmpty; i++) await Task.Delay(50);
        Assert.Contains(log, l => l.StartsWith("The browser did not start, trying again", StringComparison.Ordinal));
        held.Close();
        Assert.Equal("2", (await Js(window, "1 + 1")).Json);
        Assert.Empty(ends);
    }

    [RuntimeFact]
    public async Task The_script_clicks_the_one_button_and_nothing_else()
    {
        const string html = """
            <!doctype html><script>window.clicks = [];</script>
            <input name="orig" value="XEXA">
            <button onclick="clicks.push('cookies')">Accept all</button>
            <button onclick="clicks.push('signin')">Sign in</button>
            <button onclick="clicks.push('plan')">Generate Flight Plan</button>
            <button style="display:none" onclick="clicks.push('hidden')">Generate Flight</button>
            <button disabled onclick="clicks.push('disabled')">Generate Flight</button>
            <a href="#" onclick="clicks.push('link')">Generate Flight</a>
            <input type="submit" value=" generate flight " onclick="clicks.push('one')">
            """;
        await using var pages = await LocalPages.Start(_ => html);
        using var host = Host_();
        var both = "function (command) { return command.js ? eval(command.js) : (" + Plugins.SimBriefPlugged.Script + ")(command); }";
        var window = Open(host, pages, script: both);
        PageAnswer? answer = null;
        for (var i = 0; i < 200 && (answer = await window.AskAsync(PlanPageScript.Look(["orig"]), false))?.Json is null; i++) await Task.Delay(50);
        var look = Plugins.SimBriefPlugged.Read(answer!.Json!)!;
        Assert.Equal((1, "XEXA", false), (look.Buttons, look.Fields["orig"], look.SignIn));

        var wrong = await window.AskAsync(PlanPageScript.Press(new Dictionary<string, string> { ["orig"] = "XZZZ" }, look.Origin), true);
        Assert.False(PlanPageScript.Pressed(wrong!.Json!));
        var old = await window.AskAsync(PlanPageScript.Press(new Dictionary<string, string> { ["orig"] = "XEXA" }, look.Origin + 1), true);
        Assert.False(PlanPageScript.Pressed(old!.Json!));
        var right = await window.AskAsync(PlanPageScript.Press(new Dictionary<string, string> { ["orig"] = "XEXA" }, look.Origin), true);
        Assert.True(PlanPageScript.Pressed(right!.Json!));
        Assert.Equal("[\"one\"]", (await Js(window, "clicks")).Json);
    }

    [RuntimeFact]
    public async Task A_shown_window_fits_a_page_larger_than_itself_with_no_scrollbar_and_stops_at_the_cap()
    {
        var wide = 1180;
        await using var pages = await LocalPages.Start(path => path == "huge"
            ? "<!doctype html><body style='margin:0'><div style='width:6000px;height:6000px'></div>"
            : $"<!doctype html><body style='margin:0'><div style='width:{wide}px;height:860px'></div>");
        using var host = Host_();
        (host.MayShow, host.OnTop) = (() => true, () => false);
        var window = (WebViewPageHost.Window)Open(host, pages);
        await Js(window, "1");
        window.Front();
        await DesktopRig.Until(() => _ui.Run(() => window.Visible), "shown");
        await DesktopRig.Until(() => _ui.Run(() => window.Fits) > 0, "fitted");
        await Task.Delay(300);
        var form = _ui.Run(() => (Form)Control.FromHandle(window.Handle)!);
        var work = _ui.Run(() => Screen.FromControl(form).WorkingArea);
        var size = _ui.Run(() => form.Size);
        var cap = new Size(work.Width * 9 / 10, work.Height * 9 / 10);
        Assert.True(size.Width <= Math.Max(cap.Width, 1100) && size.Height <= Math.Max(cap.Height, 820), $"{size} within {cap}");
        // Where the screen has room, the page shows whole: nothing to scroll.
        var room = (await Js(window, "JSON.stringify([innerWidth - document.documentElement.scrollWidth, innerHeight - document.documentElement.scrollHeight])")).Json!;
        if (size.Width < cap.Width && size.Height < cap.Height) Assert.Equal("\"[0,0]\"", room);
        // A page far larger than the screen: the window stops at nine tenths of it.
        var fits = _ui.Run(() => window.Fits);
        window.Go(new Uri(pages.Origin, "/huge"));
        await DesktopRig.Until(() => _ui.Run(() => window.Fits) > fits, "fitted again");
        await Task.Delay(300);
        size = _ui.Run(() => form.Size);
        Assert.Equal(new Size(Math.Max(cap.Width, 1100), Math.Max(cap.Height, 820)), new Size(Math.Max(size.Width, 1100), Math.Max(size.Height, 820)));
    }

    [RuntimeFact]
    public async Task A_pop_up_of_the_site_loads_in_the_same_window_and_one_elsewhere_is_not_opened_unasked()
    {
        await using var pages = await LocalPages.Start(path => path == "second-step" ? "<!doctype html><p>code</p>" : "<!doctype html><p>page</p>");
        using var host = Host_();
        var window = (WebViewPageHost.Window)Open(host, pages);
        await Js(window, "1");
        await Js(window, $"setTimeout(function () {{ window.open('https://help.example/register'); window.open('{pages.Origin}second-step'); }}, 100); 1");
        await DesktopRig.Until(() => _ui.Run(() => window.Popups.Count) > 0, "the pop-up went somewhere");
        var until = DateTime.UtcNow.AddSeconds(20);
        while ((await Js(window, "location.pathname")).Address.AbsolutePath != "/second-step")
        {
            Assert.True(DateTime.UtcNow < until, "the pop-up loaded in the window");
            await Task.Delay(100);
        }
        // Not the pilot's click: nothing goes to the browser.
        Assert.Empty(_opener.Clicked);
    }

    [RuntimeFact]
    public async Task A_move_to_Google_sign_in_is_stopped_and_the_window_says_what_to_do_instead()
    {
        await using var pages = await LocalPages.Start();
        using var host = Host_();
        var window = (WebViewPageHost.Window)Open(host, pages);
        await Js(window, "setTimeout(function () { location.href = 'https://accounts.google.com/o/oauth2/v2/auth?client_id=example'; }, 100); 1");
        await DesktopRig.Until(() => _ui.Run(() => window.Refused.Count) > 0, "the sign-in stopped");
        var until = DateTime.UtcNow.AddSeconds(20);
        string text;
        while (!(text = (await Js(window, "document.body ? document.body.innerText : ''")).Json!).Contains("doesn't allow"))
        {
            Assert.True(DateTime.UtcNow < until, text);
            await Task.Delay(100);
        }
        Assert.Contains("Google doesn't allow signing in from inside other apps.", text);
        Assert.Contains("Back to sign-in", text);
        Assert.Empty(_opener.Clicked);
        // Back to sign-in: the page the pilot was on.
        await Js(window, "document.querySelector('button').click(); 1", acts: true);
        until = DateTime.UtcNow.AddSeconds(20);
        while ((await Js(window, "location.host")).Address.Authority != pages.Origin.Authority)
        {
            Assert.True(DateTime.UtcNow < until, "back to the sign-in page");
            await Task.Delay(100);
        }
    }

    [RuntimeFact]
    public async Task Use_my_browser_instead_in_the_notice_is_told_once_and_only_from_the_notice()
    {
        await using var pages = await LocalPages.Start();
        using var host = Host_();
        var told = 0;
        var window = (WebViewPageHost.Window)host.Open(new("Test", pages.Origin, new PageRules([pages.Origin]), Eval) { Browser = () => Interlocked.Increment(ref told) }, _ => { });
        // A page that names the notice's address itself gets nothing.
        await Js(window, $"location.href = '{EmbeddedSignIn.UseBrowser}'; 1");
        await Task.Delay(500);
        Assert.Equal(0, Volatile.Read(ref told));
        await Js(window, "setTimeout(function () { location.href = 'https://accounts.google.com/o/oauth2/v2/auth?client_id=example'; }, 100); 1");
        var until = DateTime.UtcNow.AddSeconds(20);
        while (!(await Js(window, "document.querySelector('.wp-embedded-refusal__open') ? 'notice' : ''")).Json!.Contains("notice"))
        {
            Assert.True(DateTime.UtcNow < until, "no notice");
            await Task.Delay(100);
        }
        await Js(window, "document.querySelector('.wp-embedded-refusal__open').click(); 1", acts: true);
        await DesktopRig.Until(() => Volatile.Read(ref told) == 1, "the choice was told");
        Assert.Empty(_opener.Clicked);
    }

    /// <summary>The tests without the real browser: they run beside all others.</summary>
    public sealed class WithoutBrowser : IDisposable
    {
        /// <summary>The class's own data folder, opener and UI thread.</summary>
        private readonly WebViewPageHostTests _pages = new();
        public void Dispose() => _pages.Dispose();

        [Fact]
        public void Without_a_UI_thread_or_with_a_real_host_on_the_fake_source_nothing_opens()
        {
            List<PageEnd> ends = [];
            var request = new PageRequest("Test", new Uri("https://example.invalid/"), new PageRules([new Uri("https://example.invalid")]), Eval);
            var local = _pages.Host_();
            local.Open(request, ends.Add);
            new WebViewPageHost(_pages._folder.Path, null, _pages._opener, localOnly: false).Open(request, ends.Add);
            Assert.Equal([PageEnd.NotAvailable, PageEnd.NotAvailable], ends);
            Assert.Contains("MAP * ~NOTFOUND, EXCLUDE 127.0.0.1", local.BrowserArguments);
            Assert.False(Directory.Exists(local.ProfileFolder));
        }

        [Fact]
        public void A_window_grows_to_its_page_at_its_scale_and_stops_at_nine_tenths_of_the_working_area()
        {
            var work = new Rectangle(0, 0, 2000, 1200);
            var window = new Rectangle(100, 100, 1100, 820);
            var client = new Size(1084, 781);
            // A page wider and taller than the window, at 100%: the window takes it whole, frame included, and is centred.
            var grown = WebViewPageHost.Window.Fitted(window, client, new(1300, 900), 1.0, work);
            Assert.Equal(new Size(1316, 939), grown.Size);
            Assert.Equal(new Point((2000 - 1316) / 2, (1200 - 939) / 2), grown.Location);
            // At 150% a page of 800 by 520 needs 1200 by 780 pixels inside the frame: wider, and no lower than it was.
            Assert.Equal(new Size(1216, 820), WebViewPageHost.Window.Fitted(window, client, new(800, 520), 1.5, work).Size);
            // A page far larger stops at 90%.
            Assert.Equal(new Size(1800, 1080), WebViewPageHost.Window.Fitted(window, client, new(4000, 3000), 1.0, work).Size);
            // A page that fits leaves the window where it is.
            Assert.Equal(window, WebViewPageHost.Window.Fitted(window, client, new(1084, 781), 1.0, work));
            // On a screen smaller than the window it is kept to the screen.
            var small = new Rectangle(0, 0, 1000, 700);
            Assert.Equal(new Size(1000, 700), WebViewPageHost.Window.Fitted(window, client, new(1600, 1200), 1.0, small).Size);
        }

        [Fact]
        public void Google_Apple_and_Facebook_sign_ins_are_known_and_the_notice_names_the_windows_site()
        {
            Assert.Equal("Google", EmbeddedSignIn.Refuses(new Uri("https://accounts.google.com/o/oauth2/v2/auth?client_id=x")));
            Assert.Equal("Apple", EmbeddedSignIn.Refuses(new Uri("https://appleid.apple.com/auth/authorize")));
            Assert.Equal("Facebook", EmbeddedSignIn.Refuses(new Uri("https://www.facebook.com/login.php")));
            Assert.Null(EmbeddedSignIn.Refuses(new Uri("https://www.google.com/search?q=x")));
            Assert.Null(EmbeddedSignIn.Refuses(new Uri("https://vamsys.io/login")));
            // The airline says its own name: its plugin declares it, and each of its windows carries it.
            Assert.Equal("vAMSYS", VamsysPages.At(new(new Uri("https://vamsys.io/")))!.Place!.Account);
            // At an address of the airline's own there is no such name, as before.
            Assert.Null(VamsysPages.Place.Account);
            Assert.Equal("airline", EmbeddedSignIn.Unnamed);
            Assert.Contains("Sign in with your VATSIM email and password instead.", EmbeddedSignIn.Page("Google", "VATSIM"));
            Assert.Contains("Back to sign-in", EmbeddedSignIn.Page("Google", "VATSIM"));
        }
    }
}
