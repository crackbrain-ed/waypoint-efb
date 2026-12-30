using WayPoint.Core.Apps;
using WayPoint.Core.Closing;
using WayPoint.Core.NetworkClient;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Setup;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;

namespace WayPoint.Tests.Net;

/// <summary>The programs on the PC: whether they are there and how they run.</summary>
internal sealed class ProgramStand
{
    /// <summary>From the start of a program until it shows among those that run.</summary>
    public const int ComesUp = 2;
    public const string ExampleTool = @"C:\ExampleApps\Example Tool\ExampleTool.exe";

    private readonly World _world;
    private readonly Dictionary<string, string> _is;
    private readonly HashSet<string> _noNumber = [];
    /// <summary>Its version is none wayPoint can read, whether it runs or not.</summary>
    public bool NoNumber(string tool) => _noNumber.Contains(tool);

    public ProgramStand(World world)
    {
        _world = world;
        _is = Support.Programs.All.Where(t => t != ProgramList.Sim).ToDictionary(t => t, _ => "closed");
    }

    /// <summary>The pilot's own apps, those of the other programs among them.</summary>
    public FixedApps Apps { get; } = new(WayPoint.App.Services.KnownApps);

    /// <summary>How a program stands, in the words of the table.</summary>
    public string Mode(string tool) => _is.GetValueOrDefault(tool, "missing");

    public static string PartOf(string tool) => tool switch { "pegasus" => "progTracker", "vpilot" => "progClient", ProgramList.Sim => "msfs", _ => "progOther" };

    public void Set(string part, string id)
    {
        foreach (var tool in _is.Keys.Where(t => PartOf(t) == part).ToList())
        {
            _is[tool] = id;
            if (id == "version") _noNumber.Add(tool); else _noNumber.Remove(tool);
        }
        if (part != "progOther") return;
        if (id == "missing") Apps.Remove(ExampleTool); else Apps.Put(ExampleTool, id == "fileChanged" ? "another file" : "Example Tool");
        Apps.Versions[ExampleTool] = id == "version" ? "no-number" : "1.2.3";
        Apps.SimList = id == "withSim" ? $"<SimBase.Document><Launch.Addon><Name>Example Tool</Name><Path>{ExampleTool}</Path></Launch.Addon></SimBase.Document>" : null;
        Apps.KeepsOpen = id is "admin" or "two" or "otherPlace" or "hung" or "asks";
        Apps.Answer = id switch
        {
            "missing" => AppStartResult.Missing, "admin" => AppStartResult.NeedsAdmin, "fileChanged" => AppStartResult.Changed, "withSim" => AppStartResult.StartedBySim, _ => AppStartResult.Started,
        };
        if (id is "running" or "admin" or "two" or "otherPlace" or "hung" or "asks") Apps.Run(ExampleTool); else Apps.End(ExampleTool);
    }

    // By the name of its process: a second one, one of an administrator and one from another folder look the same.
    public bool Runs(string tool) => tool == ProgramList.Sim ? _world.Sim.Up : Mode(tool) is "running" or "admin" or "two" or "otherPlace" or "hung" or "asks";

    public StartResult Start(string tool)
    {
        if (Runs(tool)) return StartResult.AlreadyRunning;
        if (tool == ProgramList.Sim) _world.After(ComesUp, () => _world.Set("msfs.loading"));
        else if (Mode(tool) == "missing") return StartResult.NoFile;
        // Windows took it, and nothing ever comes.
        else if (Mode(tool) != "noStart") _world.After(ComesUp, () => Comes(tool));
        return StartResult.Started;
    }

    private void Turn(string tool, string id)
    {
        _is[tool] = id;
        if (PartOf(tool) != "progOther") _world.Became(PartOf(tool), id);
    }

    private void Comes(string tool)
    {
        lock (_world.Gate)
        {
            if (Runs(tool)) return;
            Turn(tool, "running");
            if (tool == "pegasus") _world.Tracker.Started();
        }
        if (tool == "vpilot") _world.Client.Changed();
    }

    public ToolClosed Close(string tool)
    {
        ToolClosed Open(LeftOpen why) => new(CloseResult.LeftOpen, why);
        ToolClosed said;
        lock (_world.Gate)
        {
            said = Mode(tool) switch
            {
                "running" => new(CloseResult.Closed), "admin" => Open(LeftOpen.Refused), "otherPlace" => Open(LeftOpen.OtherPlace), "asks" => Open(LeftOpen.Asking),
                "two" or "hung" => Open(LeftOpen.StillOpen), _ => new(CloseResult.NotRunning),
            };
            if (said.Result == CloseResult.Closed) Turn(tool, "closed");
        }
        if (tool == "vpilot") _world.Client.Changed();
        return said;
    }
}

/// <summary>The programs as one core reaches them.</summary>
internal sealed class ProgramHand(World world, string core) : IProgramWatch, IToolStarter, IToolCloser, IProgramDetector, IAppStarter, IAppCloser, IAppFront
{
    private readonly FixedProgramDetector _all = new(Support.Programs);
    private ProgramStand Stand => world.Programs;

    public ProgramList Programs => _all.Programs;
    public string? Executable(string tool) => Stand.Mode(tool) == "missing" ? null : _all.Executable(tool);
    public IReadOnlyList<DetectedTool> Detect()
    {
        lock (world.Gate)
            return [.. _all.Detect().Select(t => t.Id == ProgramList.Sim ? t : Stand.Mode(t.Id) == "missing" ? t with { Found = false, Version = null } : Stand.NoNumber(t.Id) ? t with { Version = "no-number" } : t)];
    }

    public IReadOnlyDictionary<string, bool?> Running(IEnumerable<string> tools)
    {
        lock (world.Gate) return tools.ToDictionary(t => t, t => (bool?)Stand.Runs(t));
    }

    public Task<StartResult> StartAsync(string tool, CancellationToken ct)
    {
        lock (world.Gate)
        {
            world.Ledger.Add(core, Act.Start, ProgramStand.PartOf(tool), tool);
            return Task.FromResult(Stand.Start(tool));
        }
    }

    public Task<ToolClosed> CloseAsync(string tool, string? executable, CancellationToken ct)
    {
        world.Ledger.Add(core, Act.Stop, ProgramStand.PartOf(tool), tool);
        return Task.FromResult(Stand.Close(tool));
    }

    /// <summary>As Windows does it: one that does not run is started, and one that sits in the tray stays there.</summary>
    public async Task<FrontResult> BringAsync(string tool, CancellationToken ct)
    {
        lock (world.Gate)
        {
            world.Ledger.Add(core, Act.Front, ProgramStand.PartOf(tool), tool);
            if (Stand.Runs(tool)) return tool == "pegasus" && world.Tracker.Page == "tray" ? FrontResult.Hidden : FrontResult.Brought;
        }
        return await StartAsync(tool, ct) switch { StartResult.Started or StartResult.AlreadyRunning => FrontResult.Started, StartResult.NoFile => FrontResult.NotFound, _ => FrontResult.Failed };
    }

    public Task<AppStarted> StartAsync(string path, string options, CancellationToken ct)
    {
        world.Ledger.Add(core, Act.Start, "progOther", Path.GetFileName(path));
        return Stand.Apps.StartAsync(path, options, ct);
    }

    public Task<ToolClosed> CloseAsync(AppRun run, CancellationToken ct)
    {
        world.Ledger.Add(core, Act.Stop, "progOther", Path.GetFileName(run.Path));
        return ((IAppCloser)Stand.Apps).CloseAsync(run, ct);
    }
}

/// <summary>The network's client, whom it has online, and what it does with a command.</summary>
internal sealed class ClientStand(World world)
{
    public const string Callsign = "WPT101", Before = "WPT100";
    private const int ToConnect = 2;

    private (string Callsign, DateTimeOffset From, DateTimeOffset? To)? _online, _before;
    private ClientState _state = new ClientState.Disconnected();

    public ClientState State => !world.Programs.Runs("vpilot") || world.Is("client", "none") ? new ClientState.None() : world.Is("client", "old") ? new ClientState.Old() : _state;

    /// <summary>Every core on it hears it.</summary>
    public void Changed() { foreach (var seat in world.Seats) seat.Client.Hears(State); }

    /// <summary>A pilot who connects is not at once in what the network tells of.</summary>
    public static readonly TimeSpan ToShow = TimeSpan.FromSeconds(10);

    /// <summary>Who is connected now, whether or not the network tells of it yet; null for nobody, or for an observer.</summary>
    public string? Connected => _online is { } o && !(o.To <= world.Now) ? o.Callsign : null;

    /// <summary>For a pilot who stepped away the feed lists the connection that ended for so long.</summary>
    public static readonly TimeSpan ToGo = TimeSpan.FromSeconds(30);

    /// <summary>Whom the network has online at that moment, and since when; null for nobody, or for an observer.</summary>
    public (string Callsign, DateTimeOffset Logon)? Online(DateTimeOffset at)
    {
        var stays = world.Is("away", "no") ? TimeSpan.Zero : ToGo;
        foreach (var one in new[] { _online, _before })
            if (one is { } o && o.From + ToShow <= at && !(o.To + stays <= at)) return (o.Callsign, o.From);
        return null;
    }

    public void Set(string id)
    {
        // One that ended is followed by a new one, which begins now.
        var since = _online?.To is null ? _online?.From ?? world.Now.AddMinutes(-5) : world.Now;
        _before = _online is { } o ? o with { To = o.To ?? world.Now } : null;
        _online = id switch { "connected" => (Callsign, since, null), "connectedOther" => (Before, since, null), "dropped" => (Callsign, since, world.Now), _ => null };
        _state = id switch
        {
            "connected" => new ClientState.Connected(Callsign, "XTWN"), "connectedOther" => new ClientState.Connected(Before, "XTWN"), "observer" => new ClientState.Connected("WPT1_OBS", null),
            _ => new ClientState.Disconnected(),
        };
    }

    public void Takes(ClientCommand command)
    {
        if (!world.Is("client", "silent", "refuses")) world.After(ToConnect, () => Done(command));
    }

    private void Done(ClientCommand command)
    {
        lock (world.Gate)
        {
            if (command.Connect) _before = _online;
            _online = command.Connect ? command.Type is null ? null : (command.Callsign!, world.Now, null) : _online is { } o ? (o.Callsign, o.From, world.Now) : null;
            _state = command.Connect ? new ClientState.Connected(command.Callsign!, command.Type) : new ClientState.Disconnected();
            world.Became("client", _state is ClientState.Connected c ? c.Callsign == Callsign ? "connected" : "connectedOther" : "disconnected");
        }
        Changed();
    }
}

/// <summary>One core's link to the client: <see cref="ScriptedClient"/>, which answers in the world's time.</summary>
internal sealed class ClientHand(World world, string core) : IClientLink
{
    private readonly ScriptedClient _inner = new() { Silent = true };

    public ClientState State => _inner.Listening ? world.Client.State : new ClientState.None();
    public int Speaks => State is ClientState.None or ClientState.Old ? 0 : _inner.Speaks;
    public Action Changed { get => _inner.Changed; set => _inner.Changed = value; }
    public Action<AtcSaid> Said { get => _inner.Said; set => _inner.Said = value; }
    public Func<string, bool> Allowed { get => _inner.Allowed; set => _inner.Allowed = value; }
    public void Hears(ClientState state) => _inner.Say(state);

    public void Listen(bool on)
    {
        _inner.Listen(on);
        if (on) Hears(world.Client.State);
    }

    public Task<ClientAnswer> SendAsync(ClientCommand command, FlightRoles? flight, Func<bool> goesOut, CancellationToken ct)
    {
        lock (world.Gate)
        {
            if (State is ClientState.None or ClientState.Old) return Task.FromResult(ClientAnswer.NoAnswer);
            if (command.Connect == State is ClientState.Connected) return Task.FromResult(command.Connect ? ClientAnswer.AlreadyConnected : ClientAnswer.NotConnected);
            _inner.Answer = world.Is("client", "refuses") ? ClientAnswer.SimNotReady : ClientAnswer.Taken;
            var before = _inner.Sent.Count;
            var said = _inner.SendAsync(command, flight, goesOut, ct);
            if (_inner.Sent.Count == before) return said;
            world.Ledger.Add(core, Act.Press, "client", command.Connect ? "connect" : "disconnect");
            world.Client.Takes(command);
            return said;
        }
    }
}

/// <summary>The status of the program that loads the aircraft, on its own port.</summary>
internal sealed class LoaderStand(World world) : ILoopback
{
    public const string PlanBefore = "900000001";

    public void Take(SimSample? sample) { }
    public ILoopbackReader For(PluginManifest plugin) => new Reader(this);

    private int _silent;
    /// <summary>How many wait for an answer that never comes, and were not given up.</summary>
    public int Silent => Volatile.Read(ref _silent);

    private Task<Answer<string>> Status(CancellationToken ct)
    {
        // The plugin that asks never comes back.
        if (world.Is("plugin", "hangs"))
        {
            Interlocked.Increment(ref _silent);
            ct.Register(() => Interlocked.Decrement(ref _silent));
            return new TaskCompletionSource<Answer<string>>().Task;
        }
        if (world.Is("loader", "none")) return Task.FromResult(Answer.CantTell<string>("no answer"));
        var phase = world.At("handling") switch { "called" or "boarding" or "refuelling" or "done" => "Departure", "pushback" => "Pushback", "deboarding" => "Arrival", _ => "Preparation" };
        // At the stand it lets go of the plan.
        var plan = phase == "Arrival" ? "0" : world.Is("loader", "other") ? PlanBefore : world.Planner.Latest?.RequestId ?? "0";
        var called = world.Is("handling", "called", "boarding") ? "[\"Boarding\"]" : world.Is("handling", "refuelling") ? "[\"Refuel\"]" : "[]";
        return Task.FromResult(Answer.Of($$"""
            {"state":"Session","phase":"{{phase}}","ofpId":{{plan}},"profile":"Example profile","profileGsx":"Example profile","aircraftPath":"Example Twinjet","aircraftTitle":"Example Twinjet",
            "externalControl":false,"servicesCalled":{{called}},"servicesQueued":[],"servicesSkipped":[]}
            """));
    }

    private sealed class Reader(LoaderStand of) : ILoopbackReader
    {
        public Task<Answer<string>> GetAsync(string path, CancellationToken ct) => of.Status(ct);
    }
}
