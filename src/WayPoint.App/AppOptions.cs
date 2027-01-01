using System.Globalization;
using System.Net;
using System.Text.Json;
using WayPoint.Core.Replay;
using WayPoint.Core.Sim;
using WayPoint.Plugins;

namespace WayPoint.App;

public sealed class OptionsException(string message) : Exception(message);

public sealed record AppOptions
{
    public string Bind { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 9317;
    public SimSourceKind Sim { get; init; } = SimSourceKind.Real;
    public string? Fixture { get; init; }
    public double Speed { get; init; } = 1;
    public double From { get; init; }
    public string? Data { get; init; }
    /// <summary>Which case the invented planning page plays, on the fake source only.</summary>
    public string PlanPage { get; init; } = "ok";
    /// <summary>Which case the invented airline's pages play, on the fake source only.</summary>
    public string BookPage { get; init; } = "ok";
    /// <summary>Which case the network's invented filing page plays, on the fake source only.</summary>
    public string FilePage { get; init; } = "ok";
    /// <summary>Which script starting the tools plays, on the fake source only.</summary>
    public string Starting { get; init; } = "all-start";
    /// <summary>Which script the tracker plays, on the fake source only.</summary>
    public string TrackerScript { get; init; } = "example";
    /// <summary>Which invented history the network serves, on the fake source only.</summary>
    public string NetworkHistory { get; init; } = "normal";
    /// <summary>So many seconds after it first connected, the scripted client drops the connection; 0 for never. On the fake source only.</summary>
    public double ClientDrop { get; init; }
    /// <summary>What the network shows of the plan once connected again after that drop, on the fake source only.</summary>
    public string DropPlan { get; init; } = "kept";
    public static readonly IReadOnlyList<string> DropPlans = ["kept", "gone", "other", "unreadable"];
    /// <summary>How many earlier example flights to write into the replay's store, on the fake source only.</summary>
    public int History { get; init; }

    /// <summary>Connect with the SELCAL code of the plan. Off until the client's form for it is proven.</summary>
    public bool PassSelcal { get; init; }

    /// <summary>--reset: Reset settings before starting, for a start that breaks. The logbook stays.</summary>
    public bool Reset { get; init; }

    /// <summary>--tray: a start without the start picture and without the window, as Windows does it at sign-in. The tray icon opens the window.</summary>
    public bool Tray { get; init; }
    public const string TraySwitch = "--tray";
    /// <summary>--back: wayPoint started itself again after a crash. As --tray, and it brings nothing to the front.</summary>
    public bool Back { get; init; }
    public const string BackSwitch = "--back";
    private static bool IsBack(string arg) => arg.Equals(BackSwitch, StringComparison.OrdinalIgnoreCase);
    internal static bool IsTray(string arg) => arg.Equals(TraySwitch, StringComparison.OrdinalIgnoreCase) || IsBack(arg);

    /// <summary>The example logbook written for the fake source; null for none.</summary>
    public string? Logbook { get; init; }

    /// <summary>The replay always has its own folder, so example data never mixes with real flights.</summary>
    public string DataFolder
    {
        get
        {
            var root = Data ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "wayPoint");
            return Path.GetFullPath(Sim == SimSourceKind.Replay ? Path.Combine(root, "replay") : root);
        }
    }

    /// <summary>
    /// Where a start that ends on its own arguments writes why: the folder it named, else nowhere. A test run or a mistyped
    /// command never writes into the pilot's log. Without arguments, or by Windows at sign-in, it is the pilot's own start, and its log.
    /// </summary>
    public static string? FailedLogFolder(string[] args)
    {
        if (args.All(IsTray)) return new AppOptions().DataFolder;
        var at = Array.FindIndex(args, a => a.Split('=', 2)[0].Equals("--data", StringComparison.OrdinalIgnoreCase));
        if (at < 0) return null;
        var data = args[at].Split('=', 2) is [_, var said] ? said : at + 1 < args.Length ? args[at + 1] : "";
        try { return data.Length == 0 ? null : Path.GetFullPath(data); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    public string Database => Path.Combine(DataFolder, "waypoint.sqlite");

    private static readonly string[] Keys = ["bind", "port", "sim", "fixture", "speed", "from", "data", "plan-page", "book-page", "file-page", "starting", ProgramNames.TrackerScript, "history", "logbook", ProgramNames.NetworkHistory, ProgramNames.PassSelcal, ProgramNames.ClientDrop, "drop-plan"];

    /// <param name="settings">The text of appsettings.json, if there is one. The command line wins.</param>
    public static AppOptions Parse(string[] args, string? settings = null)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (settings is not null)
        {
            try
            {
                using var doc = JsonDocument.Parse(settings);
                foreach (var p in doc.RootElement.EnumerateObject())
                    if (p.Value.ValueKind == JsonValueKind.Object)
                        foreach (var inner in p.Value.EnumerateObject()) Add(values, $"{p.Name}:{inner.Name}", inner.Value.GetRawText());
                    else Add(values, p.Name, p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText());
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
                throw new OptionsException($"appsettings.json can't be read: {e.Message}");
            }
        }
        var (reset, tray) = (false, false);
        for (var i = 0; i < args.Length; i++)
        {
            // The switches with no value.
            if (IsTray(args[i]))
            {
                tray = true;
                continue;
            }
            if (args[i].Equals("--reset", StringComparison.OrdinalIgnoreCase))
            {
                reset = true;
                continue;
            }
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) throw new OptionsException($"Unknown argument '{args[i]}'.");
            var parts = args[i][2..].Split('=', 2);
            if (parts.Length == 1 && i + 1 >= args.Length) throw new OptionsException($"--{parts[0]} needs a value.");
            Add(values, parts[0], parts.Length == 2 ? parts[1] : args[++i]);
        }

        var options = new AppOptions
        {
            Bind = values.GetValueOrDefault("bind", "127.0.0.1"),
            Port = (int)Number(values, "port", 9317, 0, 65535),
            Sim = values.GetValueOrDefault("sim", "real").ToLowerInvariant() switch
            {
                "real" => SimSourceKind.Real,
                "fake" => SimSourceKind.Replay,
                var other => throw new OptionsException($"--sim is real or fake, not '{other}'."),
            },
            Fixture = values.GetValueOrDefault("fixture"),
            Speed = Number(values, "speed", 1, 0.1, 10000),
            From = Number(values, "from", 0, 0, 1e7),
            Data = values.GetValueOrDefault("data"),
            PlanPage = values.GetValueOrDefault("plan-page", "ok").ToLowerInvariant(),
            BookPage = values.GetValueOrDefault("book-page", "ok").ToLowerInvariant(),
            FilePage = values.GetValueOrDefault("file-page", "ok").ToLowerInvariant(),
            Starting = values.GetValueOrDefault("starting", "all-start").ToLowerInvariant(),
            TrackerScript = values.GetValueOrDefault(ProgramNames.TrackerScript, "example").ToLowerInvariant(),
            NetworkHistory = values.GetValueOrDefault(ProgramNames.NetworkHistory, "normal").ToLowerInvariant(),
            ClientDrop = Number(values, ProgramNames.ClientDrop, 0, 0, 1e5),
            DropPlan = values.GetValueOrDefault("drop-plan", "kept").ToLowerInvariant(),
            History = (int)Number(values, "history", 0, 0, 20),
            Logbook = values.GetValueOrDefault("logbook")?.ToLowerInvariant(),
            Reset = reset,
            Tray = tray,
            Back = args.Any(IsBack),
            PassSelcal = values.GetValueOrDefault(ProgramNames.PassSelcal, "false").ToLowerInvariant() switch
            {
                "true" => true,
                "false" => false,
                var other => throw new OptionsException($"{ProgramNames.PassSelcal} is true or false, not '{other}'."),
            },
        };
        if (!IsLoopback(options.Bind))
            throw new OptionsException($"--bind {options.Bind} is refused: only this PC is served this way. To open wayPoint on a phone or tablet, turn it on in Settings › Phone and tablet.");
        if (options.Sim == SimSourceKind.Replay && options.Fixture is null)
            throw new OptionsException("--sim fake needs --fixture <path>.");
        if (options.Sim != SimSourceKind.Replay && values.ContainsKey("history"))
            throw new OptionsException("--history goes with --sim fake only.");
        if (options.Logbook is { } book)
        {
            if (options.Sim != SimSourceKind.Replay) throw new OptionsException("--logbook goes with --sim fake only.");
            if (values.ContainsKey("history")) throw new OptionsException("--logbook and --history don't go together.");
            if (!ExampleLogbook.Sets.Contains(book))
                throw new OptionsException($"--logbook is one of {string.Join(", ", ExampleLogbook.Sets)}, not '{book}'.");
        }
        if (options.Sim != SimSourceKind.Replay && values.ContainsKey("plan-page"))
            throw new OptionsException("--plan-page goes with --sim fake only.");
        if (!FakePlanPage.Modes.Contains(options.PlanPage))
            throw new OptionsException($"--plan-page is one of {string.Join(", ", FakePlanPage.Modes)}, not '{options.PlanPage}'.");
        if (options.Sim != SimSourceKind.Replay && values.ContainsKey("book-page"))
            throw new OptionsException("--book-page goes with --sim fake only.");
        if (!FakeBookingPages.Modes.Contains(options.BookPage))
            throw new OptionsException($"--book-page is one of {string.Join(", ", FakeBookingPages.Modes)}, not '{options.BookPage}'.");
        if (options.Sim != SimSourceKind.Replay && values.ContainsKey("file-page"))
            throw new OptionsException("--file-page goes with --sim fake only.");
        if (!FakeFilingPage.Modes.Contains(options.FilePage))
            throw new OptionsException($"--file-page is one of {string.Join(", ", FakeFilingPage.Modes)}, not '{options.FilePage}'.");
        if (options.Sim != SimSourceKind.Replay && values.ContainsKey("starting"))
            throw new OptionsException("--starting goes with --sim fake only.");
        if (!WayPoint.Core.Starting.StartingScript.Names.Contains(options.Starting))
            throw new OptionsException($"--starting is one of {string.Join(", ", WayPoint.Core.Starting.StartingScript.Names)}, not '{options.Starting}'.");
        if (options.Sim != SimSourceKind.Replay && values.ContainsKey(ProgramNames.TrackerScript))
            throw new OptionsException($"--{ProgramNames.TrackerScript} goes with --sim fake only.");
        if (!WayPoint.Core.Tracking.ScriptedTracker.Names.Contains(options.TrackerScript))
            throw new OptionsException($"--{ProgramNames.TrackerScript} is one of {string.Join(", ", WayPoint.Core.Tracking.ScriptedTracker.Names)}, not '{options.TrackerScript}'.");
        if (options.Sim != SimSourceKind.Replay && values.ContainsKey(ProgramNames.NetworkHistory))
            throw new OptionsException($"--{ProgramNames.NetworkHistory} goes with --sim fake only.");
        var histories = WayPoint.Core.Network.FixtureNetwork.Histories;
        if (!histories.Contains(options.NetworkHistory))
            throw new OptionsException($"--{ProgramNames.NetworkHistory} is one of {string.Join(", ", histories)}, not '{options.NetworkHistory}'.");
        foreach (var name in new[] { ProgramNames.ClientDrop, "drop-plan" })
            if (options.Sim != SimSourceKind.Replay && values.ContainsKey(name)) throw new OptionsException($"--{name} goes with --sim fake only.");
        if (!DropPlans.Contains(options.DropPlan))
            throw new OptionsException($"--drop-plan is one of {string.Join(", ", DropPlans)}, not '{options.DropPlan}'.");
        return options;
    }

    public static bool IsLoopback(string bind) =>
        bind.Equals("localhost", StringComparison.OrdinalIgnoreCase) || (IPAddress.TryParse(bind, out var ip) && IPAddress.IsLoopback(ip));

    private static void Add(Dictionary<string, string> values, string key, string value)
    {
        if (!Keys.Contains(key, StringComparer.OrdinalIgnoreCase)) throw new OptionsException($"Unknown setting '{key}'.");
        values[key] = value;
    }

    private static double Number(Dictionary<string, string> values, string key, double fallback, double min, double max)
    {
        if (!values.TryGetValue(key, out var text)) return fallback;
        if (!double.TryParse(text, CultureInfo.InvariantCulture, out var v) || !(v >= min && v <= max))
            throw new OptionsException($"--{key} must be a number from {min} to {max}, not '{text}'.");
        return v;
    }
}
