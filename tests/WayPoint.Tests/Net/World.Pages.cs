using System.Net;
using System.Text;
using System.Text.Json;
using WayPoint.Core.Outside;
using WayPoint.Core.Pages;

namespace WayPoint.Tests.Net;

/// <summary>One core's windows, on the three sites and on the pages of plugins. The forms are those of <see cref="ScriptedWindow"/>; what is around them is as hard as the sites are.</summary>
internal sealed class PageStand(World world, string core) : IPageWindowHost
{
    private readonly ScriptedPages _forms = new();
    private readonly List<PageStandWindow> _windows = [];

    public Func<bool> MayShow { get; set; } = () => true;
    public IReadOnlyList<PageStandWindow> Windows { get { lock (world.Gate) return [.. _windows]; } }

    /// <summary>What the page of a plugin says to a look, by its address.</summary>
    public Func<Uri, object?>? PluginSays { set => _forms.Says = value; }

    private static string SiteOf(Uri address, string? plugin = null) => address.Host == AirlineStand.Host ? "airline"
        : address.Host.EndsWith("simbrief.com", StringComparison.Ordinal) ? "planner" : address.Host.EndsWith("vatsim.net", StringComparison.Ordinal) ? "network" : plugin is not null ? "plugin"
        : throw new InvalidOperationException($"No window belongs on {address.Host}.");

    public OutsideHold? Until(Uri start, int keep = 0) => world.Is(SiteOf(start, ""), "limited")
        ? new(OutsideWhy.Refused, world.Now.AddMinutes(30), TimeSpan.FromMinutes(30), "The site asks to wait.") : null;

    public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
    {
        var site = SiteOf(request.Start, request.Plugin);
        world.Ledger.Add(core, Act.Open, site, request.Start.AbsolutePath);
        PageStandWindow window;
        lock (world.Gate) _windows.Add(window = new(world, core, site, request, (ScriptedWindow)_forms.Open(request, ended)));
        if (Until(request.Start) is not null)
        {
            window.Close();
            ended(PageEnd.Limited);
        }
        return window;
    }

    /// <summary>The pilot signed in: the site opens its pages anew.</summary>
    public void Turned(string site)
    {
        foreach (var window in Windows.Where(w => w.Site == site && !w.Closed)) window.Load(window.Request.Start);
    }

    public void CloseAll()
    {
        foreach (var window in Windows) window.Close();
    }

    public void Dispose() => CloseAll();
}

internal sealed class PageStandWindow : IPageWindow
{
    /// <summary>A page takes this long until its script can run.</summary>
    public const int Loads = 1;

    private readonly World _world;
    private readonly string _core;
    private readonly ScriptedWindow _form;
    private TimeSpan _ready;
    private int _document;
    private (int Document, bool Read)? _looked;

    public PageStandWindow(World world, string core, string site, PageRequest request, ScriptedWindow form)
    {
        (_world, _core, Site, Request, _form) = (world, core, site, request, form);
        Load(request.Start);
    }

    public string Site { get; }
    public PageRequest Request { get; }
    public Uri Address { get; private set; } = null!;
    public int Document => _document;
    public bool Closed { get; private set; }
    /// <summary>As it was when the page came: one that is open still looks signed in once the sign-in has ended.</summary>
    public bool SignedIn { get; private set; }
    private bool Session => !_world.Is(Site, "out", "expired");
    /// <summary>A press went out on this page, and nothing ever comes back from it.</summary>
    public bool Silent { get; set; }
    /// <summary>The site's own page for a form it takes no more.</summary>
    public bool Expired { get; set; }
    public AirlineForm Typed { get; private set; } = null!;

    /// <summary>The site itself opens another page in the window.</summary>
    public void Load(Uri address)
    {
        lock (_world.Gate)
        {
            SignedIn = Session;
            Address = Site != "airline" ? address : !SignedIn ? new(address, "/login") : _world.Is("airline", "choose") ? new(address, "/select") : _world.Airline.Leads(address);
            (Typed, Expired, Silent) = (_world.Airline.Page(), false, false);
            _ready = _world.Ran + TimeSpan.FromSeconds(Loads);
            if (_document++ > 0) _form.Load(address);
        }
    }

    /// <summary>The pilot signs in here. Of a form that goes out twice the second is answered as expired, and that answer stands.</summary>
    public void SignsIn(bool twice)
    {
        lock (_world.Gate)
        {
            _world.Set($"{Site}.in");
            Expired = twice;
        }
    }

    /// <summary>What the site makes of something sent to it. After its sign-in ended it takes nothing and shows the sign-in.</summary>
    public bool Sends()
    {
        if (!Session) Load(Address);
        return SignedIn;
    }

    /// <summary>In the ledger before anything comes of it.</summary>
    public void Presses(string what, bool never = false) => _world.Ledger.Add(_core, never ? Act.Never : Act.Press, Site, what);

    public Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
    {
        using var asked = JsonDocument.Parse(command);
        lock (_world.Gate)
        {
            if (Closed || Silent || (document is { } d && d != _document)) return Task.FromResult<PageAnswer?>(null);
            if (!acts) Looked();
            if (_world.Is("internet", "off") || _world.Is(Site, "down") || _world.Ran < _ready) return Say(null);
            if (_world.Is(Site, "check")) return Task.FromResult<PageAnswer?>(new(_document, Address, null) { Check = true });
            if (Site == "airline")
            {
                var said = _world.Airline.Answer(this, asked.RootElement);
                return Silent ? Task.FromResult<PageAnswer?>(null) : Say(JsonSerializer.Serialize(said, JsonSerializerOptions.Web));
            }
            if (Expired) return Say("""{"ready":true,"signIn":false,"robot":false,"origin":0,"errors":0,"buttons":0,"usable":0,"fields":{},"airframes":[]}""");
            (_form.SignIn, _form.Buttons) = (!SignedIn, SignedIn && !_world.Is(Site, "changed") ? 1 : 0);
            var clicks = _form.Clicks;
            var answer = _form.AskAsync(command, acts, document);
            if (_form.Clicks == clicks) return answer;
            Presses(Site switch { "planner" => "plan", "network" => "file", _ => Address.AbsolutePath });
            if (Site == "planner") _world.Planner.Pressed(this);
            else if (Site == "network") _world.Network.Pressed(this, Session);
            return answer;
        }

        Task<PageAnswer?> Say(string? json) => Task.FromResult<PageAnswer?>(new(_document, Address, json));
    }

    private void Looked()
    {
        var gone = _world.Is("internet", "off") || _world.Is(Site, "down", "check");
        if (!gone && _world.Ran < _ready) return;
        var now = (_document, !gone && SignedIn && !Expired && !_world.Is(Site, "choose", "changed"));
        if (Site == "plugin" || _looked == now) return;
        _looked = now;
        _world.Ledger.Add(_core, Act.Read, Site, now.Item2 ? Ledger.Page : Ledger.NoPage);
    }

    public string? Field(string name) => _form.Fields.GetValueOrDefault(name);

    public void Go(Uri address)
    {
        if (Closed) return;
        _world.Ledger.Add(_core, Act.Go, Site, address.AbsolutePath);
        Load(address);
    }

    public void Front() { if (!Closed) _world.Ledger.Add(_core, Act.Front, Site, Address.AbsolutePath); }
    public void Hide() { }

    public void Close()
    {
        if (Closed) return;
        Closed = true;
        _form.Close();
        _world.Ledger.Add(_core, Act.Close, Site, Address.AbsolutePath);
    }

    /// <summary>The pilot closes it, which only hides it: it still answers.</summary>
    public void PilotHides()
    {
        _world.Ledger.Add(Ledger.Pilot, Act.Close, Site, Address.AbsolutePath);
        Request.Hidden?.Invoke();
    }

    public void Crash()
    {
        Closed = true;
        _form.Ended(PageEnd.Crashed);
    }
}

/// <summary>What the services answer over HTTP: <see cref="PinnedWeb"/>, and before it what the world has another word on.</summary>
internal sealed class WebStand(World world, string core) : HttpMessageHandler
{
    private readonly HttpMessageInvoker _pinned = new(new PinnedWeb(world.Clock));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var to = request.RequestUri!;
        var part = to.Host switch { "www.simbrief.com" => "planner", "aviationweather.gov" => "weather", _ when to.Host.EndsWith("vatsim.net", StringComparison.Ordinal) => "network", _ => to.Host };
        world.Ledger.Add(core, Act.Ask, part, $"{request.Method} {to.Host}{to.AbsolutePath.Replace(PinnedWeb.Member, "{member}", StringComparison.Ordinal)}");
        (HttpStatusCode Status, string Body)? own;
        lock (world.Gate)
        {
            if (world.Is("internet", "off")) throw new HttpRequestException(HttpRequestError.NameResolutionError, "no internet");
            own = part switch
            {
                "planner" => world.Planner.Says(to),
                "network" => world.Network.Says(to),
                "weather" when world.Is("weather", "unread") => (HttpStatusCode.OK, "<html>no data</html>"),
                _ => null,
            };
        }
        return own is not { } said ? _pinned.SendAsync(request, ct)
            : Task.FromResult(new HttpResponseMessage(said.Status) { Content = new StringContent(said.Body, Encoding.UTF8, "application/json"), RequestMessage = request });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _pinned.Dispose();
        base.Dispose(disposing);
    }
}
