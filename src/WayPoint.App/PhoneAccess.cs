using System.Net;
using WayPoint.Core.Lock;

namespace WayPoint.App;

public sealed record PhoneProblem(string Code, string Message, string? Fix = null);

public sealed record PhoneView(
    bool On, bool Listening, bool PinSet, string Here, int Port, IReadOnlyList<HomeAddress> Addresses, string? Address, string? Url,
    string? Firewall, string? Fix, int Devices, PhoneProblem? Problem, bool CantTell);

/// <summary>A refusal: the status, the code and message, and the one-line fix when there is one.</summary>
public sealed record PhoneRefusal(int Status, string Code, string Message, string? Fix = null);

public sealed record PhoneAnswer(PhoneView? View, PhoneRefusal? Refusal);

/// <summary>
/// The switch for phones and tablets. A device is never open without a PIN that can be read: the switch won't turn on
/// without one, and removing the PIN turns it off. A refusal changes nothing.
/// </summary>
public sealed class PhoneAccess
{
    private readonly PhoneListener _listener;
    private readonly SetupService _setup;
    private readonly PinLock _pin;
    private readonly IHomeNetwork _network;
    private readonly IFirewallCheck _firewall;
    private readonly Func<int> _port;
    private readonly string _exePath;
    private readonly Action<string> _log;
    private readonly SemaphoreSlim _toggles = new(1, 1);
    private volatile PhoneProblem? _problem;
    private Task _pending = Task.CompletedTask;

    public PhoneAccess(PhoneListener listener, SetupService setup, PinLock pin, IHomeNetwork network, IFirewallCheck firewall,
        Func<int> port, string exePath, Action<string> log)
    {
        (_listener, _setup, _pin, _network, _firewall, _port, _exePath, _log) = (listener, setup, pin, network, firewall, port, exePath, log);
        // The tray removes the PIN on the window's thread: the listener is stopped without making it wait.
        _pin.PinRemoved += () => _pending = Task.Run(async () =>
        {
            try { await TurnOffAsync(); }
            catch (Exception e) { _log($"Phone access didn't turn off: {e.GetType().Name}"); }
        });
    }

    /// <summary>Ends when the turn-off started by a PIN removal has finished.</summary>
    public Task Settled => _pending;

    public async Task<PhoneAnswer> TurnOnAsync(string? address)
    {
        await _toggles.WaitAsync();
        try { return await TurnOnLocked(address); }
        finally { _toggles.Release(); }
    }

    private async Task<PhoneAnswer> TurnOnLocked(string? address)
    {
        var noPin = NoPin();
        if (noPin is not null) return new PhoneAnswer(null, noPin);
        var ranked = HomeAddresses.Rank(_network.Read());
        if (ranked.Count == 0) return new PhoneAnswer(null, new PhoneRefusal(409, "no-address", "This PC has no home-network address now. Connect it to your network, then " + (_setup.Settings.PhoneAccess ? "switch phone access off and on again." : "try again.")));
        var chosen = address is null ? (ranked.FirstOrDefault(a => a.Preferred) ?? ranked[0]) : ranked.FirstOrDefault(a => a.Address == address);
        if (chosen is null) return new PhoneAnswer(null, new PhoneRefusal(400, "bad-address", "Choose one of this PC's home-network addresses."));

        var before = _listener.Serving;
        var started = await _listener.StartAsync(new IPEndPoint(IPAddress.Parse(chosen.Address), _port()));
        if (!started.Ok)
        {
            var fix = started.Fix == PhoneListener.SwitchOn && _setup.Settings.PhoneAccess ? "Switch phone access off and on again." : started.Fix;
            _problem = new PhoneProblem(started.Code!, started.Message!, fix);
            return new PhoneAnswer(null, new PhoneRefusal(503, started.Code!, started.Message!, fix));
        }
        // The PIN may have been removed while the listener started.
        if (!_pin.PinHeld)
        {
            await _listener.CloseAsync();
            return new PhoneAnswer(null, NoPin() ?? new PhoneRefusal(409, "no-pin", NoPinText));
        }
        if (await _setup.PhoneAccessAsync(true, chosen.Address) != SetupResult.Ok)
        {
            // A refusal leaves the listener as it was: the address that served before serves again.
            await _listener.CloseAsync();
            var again = before is null || (await _listener.StartAsync(before)).Ok;
            var told = again
                ? _setup.Blocked ? _setup.NotSaved : "wayPoint can't save the setting. Nothing was changed."
                : "wayPoint can't save the setting, and phones were disconnected.";
            if (!again) _problem = new PhoneProblem("settings-unavailable", told);
            return new PhoneAnswer(null, new PhoneRefusal(503, "settings-unavailable", told));
        }
        _problem = null;
        return new PhoneAnswer(View("pc"), null);
    }

    private const string NoPinText = "Set a PIN first. Phones and tablets need it to open wayPoint.";

    private PhoneRefusal? NoPin() =>
        _pin.PinHeld ? null
            : _pin.PinSet ? new PhoneRefusal(409, "no-pin", "wayPoint can't read the PIN. Set it again first.")
            : new PhoneRefusal(409, "no-pin", NoPinText);

    /// <summary>The network is closed first, even when the setting can't be saved.</summary>
    public async Task TurnOffAsync()
    {
        await _toggles.WaitAsync();
        try
        {
            await _listener.CloseAsync();
            if (await _setup.PhoneAccessAsync(false, null) != SetupResult.Ok)
            {
                _problem = new PhoneProblem("settings-unavailable", _setup.Blocked
                    ? "Phones are disconnected, but wayPoint can't save the setting. Check for a full disk or a write-protected file, then try again."
                    : "Phones are disconnected, but wayPoint can't save the setting.");
                return;
            }
            _problem = null;
        }
        finally { _toggles.Release(); }
    }

    /// <summary>Once at start, after the PC's listener stands.</summary>
    public async Task RestoreAsync()
    {
        if (!_setup.Settings.PhoneAccess) return;
        if (!_pin.PinSet)
        {
            await TurnOffAsync();
            return;
        }
        var saved = _setup.Settings.PhoneAddress;
        var present = saved is not null && HomeAddresses.Rank(_network.Read()).Any(a => a.Address == saved);
        var answer = await TurnOnAsync(present ? saved : null);
        // A failure stays a problem to show; the switch stays on.
        if (answer.Refusal is { } refusal) _problem = new PhoneProblem(refusal.Code, refusal.Message, refusal.Fix);
    }

    public PhoneView SignOut()
    {
        _pin.EndDevices();
        return View("pc");
    }

    public PhoneView View(string here)
    {
        var settings = _setup.Settings;
        var serving = _listener.Serving;
        var port = serving?.Port ?? _port();
        var addresses = HomeAddresses.Rank(_network.Read());
        var listening = serving is not null;
        var address = settings.PhoneAddress;
        string? firewall = null, fix = null;
        if (listening)
        {
            var guess = _firewall.Check(port, _exePath);
            firewall = guess switch { FirewallGuess.Open => "open", FirewallGuess.LikelyBlocked => "likely-blocked", _ => "cant-tell" };
            if (guess != FirewallGuess.Open) fix = FirewallRules.FixCommand(port);
        }
        return new PhoneView(settings.PhoneAccess, listening, _pin.PinSet, here, port, addresses, address,
            serving is null ? null : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"http://{serving.Address}:{serving.Port}/"),
            firewall, fix, _pin.Devices, _problem, settings.PhoneAccess && addresses.Count == 0);
    }
}
