using System.Text.Json;
using WayPoint.Core.Booking;
using WayPoint.Core.Booking.Lists;
using WayPoint.Core.Pages;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Plugins.Vamsys;

namespace WayPoint.Tests.Plugins;

/// <summary>The built-in airline's plugin with a press of the test's own: what it reads and declares is the real one's.</summary>
internal sealed class PressingAirline : IPlugin, IAirline, IAirlinePages, IBookingPage, IJumpseatPage, IBooksFlights, IJumpseats, ISwitchesAirlines
{
    private readonly VamsysPlugin _own = new();
    private PluginRegistry? _registry;
    public int Asked;
    /// <summary>What the plugin side of the core logged of it.</summary>
    public IEnumerable<string> Log = [];
    /// <summary>What it does with the press; null: as the real one.</summary>
    public Func<IOpenForm, CancellationToken, Task<Answer<ActState>>>? Does;
    public BookingHandOver? Booked;
    public string? Moved, Switched;

    public PluginManifest Manifest => _own.Manifest;
    public AirlineFacts Facts => ((IAirline)_own).Facts;
    public void Start(IPluginHost host) { }
    public Answer<AirlineLook> Read(string address, string json) => ((IAirlinePages)_own).Read(address, json);
    public Answer<AirlineEventsLook> ReadEvents(string address, string json) => ((IAirlinePages)_own).ReadEvents(address, json);
    Answer<BookingLook> IBookingPage.Read(string json) => ((IBookingPage)_own).Read(json);
    Answer<JumpseatLook> IJumpseatPage.Read(string json) => ((IJumpseatPage)_own).Read(json);

    public Task<Answer<ActState>> BookAsync(BookingHandOver flight, IOpenForm page, CancellationToken ct)
    {
        Booked = flight;
        return Do(page, ct);
    }

    public Task<Answer<ActState>> JumpseatAsync(string airport, IOpenForm page, CancellationToken ct)
    {
        Moved = airport;
        return Do(page, ct);
    }

    public Task<Answer<ActState>> SwitchAsync(string airline, IOpenForm page, CancellationToken ct)
    {
        Switched = airline;
        return Do(page, ct);
    }

    /// <summary>As the real one presses.</summary>
    public Task<Answer<ActState>> Press(IOpenForm page, CancellationToken ct) => ((IJumpseats)_own).JumpseatAsync("XEXA", page, ct);

    private Task<Answer<ActState>> Do(IOpenForm page, CancellationToken ct)
    {
        Interlocked.Increment(ref Asked);
        return Does is { } does ? does(page, ct) : Press(page, ct);
    }

    /// <summary>The airline as the core has it with this plugin in use.</summary>
    /// <param name="clock">What its calls are timed with.</param>
    public AirlineSource? At(BookingSite site, TimeProvider? clock = null)
    {
        if (_registry is null) (_registry, Log) = TestPlugin.Started([this], new() { Elsewhere = TimeSpan.FromSeconds(10) }, clock);
        var roles = new FlightRoles(_registry);
        Assert.Equal(RoleChoice.Chosen, roles.Choose<IAirline>(Manifest.Id));
        return new(_registry.Filling<IAirline>().Single(), _registry.Filling<IAirlinePages>().Single(), VamsysPages.At(site)!.Place)
        {
            Booking = _registry.Filling<IBookingPage>().Single(), Jumpseat = _registry.Filling<IJumpseatPage>().Single(), Roles = roles,
        };
    }
}

/// <summary>One window of the airline that shows what the test says and counts its presses.</summary>
internal sealed class PressedPages : IPageWindowHost, IPageWindow
{
    public const string Base = "https://airline.example/phoenix/flight-center/";
    public Uri Address = new(Base + "routes");
    /// <summary>What a look returns.</summary>
    public Func<Uri, object> Looks = _ => new { };
    /// <summary>What the page says to a press; null: nothing.</summary>
    public string? Says = """{"done":true}""";
    /// <summary>With it the page does not answer the press before this is over.</summary>
    public Task Answers = Task.CompletedTask;
    public bool Breaks, Closed;
    private int _document = 1;
    public readonly List<string> Pressed = [];
    public bool HasPress { get { lock (Pressed) return Pressed.Count > 0; } }

    public Func<bool> MayShow { get; set; } = () => true;
    public IPageWindow Open(PageRequest request, Action<PageEnd> ended)
    {
        (Address, Closed) = (request.Start, false);
        return this;
    }

    public async Task<PageAnswer?> AskAsync(string command, bool acts, int? document = null)
    {
        using var asked = JsonDocument.Parse(command);
        var what = asked.RootElement.GetProperty("do").GetString();
        if (what is not ("press" or "pick")) return new(_document, Address, what is "look" or "list" ? JsonSerializer.Serialize(Looks(Address), JsonSerializerOptions.Web) : """{"done":true}""");
        lock (Pressed) Pressed.Add(command);
        if (Breaks) throw new InvalidOperationException("Invented failure.");
        await Answers;
        return Says is null ? null : new(_document, Address, Says);
    }

    public void Go(Uri address) => (Address, _document) = (address, _document + 1);
    public void Front() { }
    public void Hide() { }
    public void Close() => Closed = true;
    public void Dispose() { }
}
