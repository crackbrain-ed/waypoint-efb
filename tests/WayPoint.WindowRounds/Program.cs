using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WayPoint.App;
using WayPoint.Core.Pages;
using WayPoint.Core.Setup;

// WayPoint.WindowRounds <data folder> <case> <rounds>. Exit 0: every round ran. 1: a round failed. Else: it crashed.
// WayPoint.WindowRounds hidden <program> <its arguments>: see HiddenDesktop. And there, crash <data folder> <where> <watch> <press>: see CrashCase.
if (args is ["hidden", var program, .. var its]) return HiddenDesktop.Run(program, its);
// And holds the hand under a name of the test until it is ended: hand <name>.
if (args is ["hand", var mark])
{
    var held = new HandMark(mark);
    Console.WriteLine(held.Take() ? "held" : "not held");
    Thread.Sleep(Timeout.Infinite);
    GC.KeepAlive(held);
}
// And asks before an exit, and wayPoint's own end comes over the question: exit-overtaken.
if (args is ["exit-overtaken"])
{
    var windows = new Thread(() =>
    {
        var post = new WindowsFormsSynchronizationContext();
        using var looks = new System.Windows.Forms.Timer { Interval = 20 };
        looks.Tick += (_, _) => { if (Application.OpenForms.OfType<ExitWindow>().Any(w => w.Visible)) { looks.Stop(); Application.Exit(); } };
        looks.Start();
        var question = new ExitQuestion([() => Task.FromResult<string?>("Example.")], ExitWindow.Ask, () => Console.WriteLine("exit"), Console.WriteLine);
        post.Post(_ => question.Press(() => Console.WriteLine("kept")), null);
        Application.Run();
        Console.WriteLine("over");
    });
    windows.SetApartmentState(ApartmentState.STA);
    windows.Start();
    windows.Join();
    return 0;
}
if (args is ["crash", var at, var where, var watch, var press]) return CrashCase.Run(at, where, watch, press);
if (args.Length != 3 || !int.TryParse(args[2], out var rounds)) return 2;
var (folder, name) = (args[0], args[1]);
// No dialog for an exception on a UI thread: it ends the program and is reported.
Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
// The program's own DPI mode, before any window handle.
Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

var builder = WebApplication.CreateSlimBuilder();
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0));
await using var web = builder.Build();
web.MapGet("/slow", async () =>
{
    await Task.Delay(2000);
    return Results.Content("<!doctype html><p>slow</p>", "text/html");
});
web.MapGet("/", () => Results.Content("<!doctype html><p>page</p>", "text/html"));
await web.StartAsync();
var origin = new Uri(web.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());

// The same numbers on every run.
var random = new Random(1);
var failed = 0;
for (var round = 1; round <= rounds; round++)
{
    try { await Round(); }
    catch (Exception e) when (e is TimeoutException or InvalidOperationException)
    {
        failed++;
        Console.WriteLine($"round {round}: {e.Message}");
    }
    // A controller left behind is tried by the finalizer here, after its UI loop has ended.
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
    Console.WriteLine($"{name} {round}");
}
Console.WriteLine($"done {rounds} failed {failed}");
return failed == 0 ? 0 : 1;

async Task Round()
{
    using var ui = new Loop();
    var ends = new List<PageEnd>();
    using var host = new WebViewPageHost(folder, ui.Post, new RecordingUrlOpener(), localOnly: true);
    const string script = "function (command) { var until = Date.now() + command.busy; while (Date.now() < until) {} return 1; }";
    WebViewPageHost.Window Open(string path = "/") =>
        (WebViewPageHost.Window)host.Open(new("Rounds", new Uri(origin, path), new PageRules([origin]), script), ends.Add);

    switch (name)
    {
        case "open-close":
        {
            var window = Open();
            await Loaded(window);
            window.Close();
            break;
        }
        case "close-starting":
        {
            var window = Open();
            await Task.Delay(random.Next(0, 400));
            window.Close();
            await Task.Delay(300);
            break;
        }
        case "loop-ends-starting":
            Open();
            await Task.Delay(random.Next(0, 400));
            break;
        case "close-loading":
        {
            var window = Open("/slow");
            await Until(() => ui.Run(() => window.Handle) != IntPtr.Zero);
            await Task.Delay(random.Next(200, 1200));
            window.Close();
            break;
        }
        case "close-asked":
        {
            var window = Open();
            await Loaded(window);
            var asked = window.AskAsync("{\"busy\":300}", false);
            await Task.Delay(random.Next(0, 300));
            window.Close();
            await asked;
            break;
        }
        case "two-windows":
        {
            var (first, second) = (Open(), Open());
            await Loaded(first);
            await Loaded(second);
            first.Close();
            await Task.Delay(random.Next(0, 100));
            second.Close();
            break;
        }
        case "loop-ends-open":
            await Loaded(Open());
            break;
        // What the probe of step 5c did: it called the form's closing by reflection, then the loop ended.
        case "closing-by-reflection":
        {
            var window = Open();
            await Loaded(window);
            ui.Run(() =>
            {
                var form = (Form)Control.FromHandle(window.Handle)!;
                typeof(Form).GetMethod("OnFormClosing", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(form, [new FormClosingEventArgs(CloseReason.UserClosing, false)]);
                return 0;
            });
            break;
        }
        // The program's own window, which shows: there is no hidden one.
        case "desktop-open-close":
        case "desktop-dispose-starting":
        {
            var fellBack = 0;
            var lines = new List<string>();
            var window = new DesktopWindow(origin, folder, ui.Post, new RecordingUrlOpener(), localOnly: true,
                lines.Add, _ => { }, () => fellBack++);
            window.Open();
            if (name == "desktop-open-close")
            {
                var until = DateTime.UtcNow.AddSeconds(30);
                while (await window.ScriptAsync("document.body && document.body.textContent") != "\"page\"")
                {
                    if (DateTime.UtcNow > until) throw new TimeoutException("the page did not load");
                    await Task.Delay(20);
                }
                ui.Run(() => { window.Dispose(); return 0; });
                ui.Stop();
            }
            else
            {
                await Task.Delay(random.Next(0, 400));
                // As the program ends: the loop is over before the window goes.
                ui.Stop();
                window.Dispose();
            }
            if (fellBack > 0) throw new InvalidOperationException(string.Join(' ', lines));
            break;
        }
        default:
            throw new ArgumentException($"No case {name}.");
    }
    ui.Stop();
    host.Dispose();
}

static async Task Loaded(WebViewPageHost.Window window)
{
    var until = DateTime.UtcNow.AddSeconds(30);
    while ((await window.AskAsync("{\"busy\":0}", false))?.Json is null)
    {
        if (DateTime.UtcNow > until) throw new TimeoutException("the page did not load");
        await Task.Delay(20);
    }
}

static async Task Until(Func<bool> done)
{
    var until = DateTime.UtcNow.AddSeconds(30);
    while (!done())
    {
        if (DateTime.UtcNow > until) throw new TimeoutException("waited too long");
        await Task.Delay(20);
    }
}

/// <summary>A UI thread as the tray's: STA with a message loop.</summary>
internal sealed class Loop : IDisposable
{
    private readonly Thread _thread;
    private readonly ApplicationContext _context = new();
    private Control _marshal = null!;

    public Loop()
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

    public T Run<T>(Func<T> work) => (T)_marshal.Invoke(work);

    public void Stop()
    {
        if (!_thread.IsAlive) return;
        Post(_context.ExitThread);
        if (!_thread.Join(TimeSpan.FromSeconds(10))) throw new TimeoutException("the loop did not end");
    }

    public void Dispose() => Stop();
}
