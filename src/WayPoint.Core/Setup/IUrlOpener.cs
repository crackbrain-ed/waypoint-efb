using System.Text.RegularExpressions;

namespace WayPoint.Core.Setup;

public interface IUrlOpener
{
    void Open(Uri address);

    /// <summary>A link the pilot clicked in wayPoint's own window, or pressed in the tablet: any https address without user info.</summary>
    /// <returns>Whether Windows took it.</returns>
    bool OpenClicked(Uri address);

    /// <summary>The pilot's saved airline site, read when an address is to be opened. Set once by the worker.</summary>
    Func<AirlineSite?> Airline { get; set; }
}

/// <summary>For a replay and the tests: logs the address and opens nothing.</summary>
public sealed class RecordingUrlOpener(Action<string>? log = null) : IUrlOpener
{
    private readonly List<Uri> _opened = [];

    public Func<AirlineSite?> Airline { get; set; } = () => null;

    /// <summary>The plugins, whose networks declare their filing pages.</summary>
    public Func<Plugins.PluginRegistry?> Plugins { get; init; } = () => null;

    /// <summary>True after an airline address, false after a SimBrief planning page.</summary>
    public bool LastWasAirline { get; private set; }

    public IReadOnlyList<Uri> Opened { get { lock (_opened) return _opened.ToList(); } }

    /// <summary>The static_id of the last planning page asked for.</summary>
    public string? LastStaticId { get; private set; }

    /// <summary>The static_id the invented planning page last made a plan with.</summary>
    public string? LastMadeStaticId { get; private set; }

    /// <summary>The invented page made a plan, as the pilot's browser would have.</summary>
    public void PlanMade(string staticId) => (LastStaticId, LastMadeStaticId, LastWasAirline) = (staticId, staticId, false);

    /// <summary>The booking the invented airline pages took, and when: the airline then has a plan.</summary>
    public (string Number, DateTimeOffset At)? Booking { get; private set; }

    public void BookingMade(string number, DateTimeOffset at) => Booking = (number, at);

    private readonly List<Uri> _clicked = [];

    public IReadOnlyList<Uri> Clicked { get { lock (_clicked) return _clicked.ToList(); } }

    // Neither the address nor its host is logged.
    public bool OpenClicked(Uri address)
    {
        lock (_clicked) _clicked.Add(address);
        return true;
    }

    public void Open(Uri address)
    {
        lock (_opened) _opened.Add(address);
        LastWasAirline = Airline()?.Covers(address) == true;
        if (Regex.Match(address.Query, @"[?&]static_id=([^&]+)") is { Success: true } m) LastStaticId = Uri.UnescapeDataString(m.Groups[1].Value);
        // The filing address carries the flight in its query: only the page is named.
        var shown = LastWasAirline ? address.AbsoluteUri
            : Network.FilingLink.Is(Plugins(), address) ? address.GetLeftPart(UriPartial.Path)
            : Regex.Replace(address.ToString(), @"(username|userid|static_id|pilot)=[^&]*", "$1=…");
        log?.Invoke($"Would open {shown}");
    }
}
