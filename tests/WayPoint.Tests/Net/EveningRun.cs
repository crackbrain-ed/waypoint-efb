using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Recording;
using WayPoint.Core.Reset;
using WayPoint.Core.Session;

namespace WayPoint.Tests.Net;

/// <param name="Wrong">What is not the core's: a line of the script that could not be played, or a check of this run that did not hold.</param>
/// <param name="Hung">The step that never ended.</param>
internal sealed record Played(Script Script, int Steps, IReadOnlyList<Break> Breaks, IReadOnlyList<string> Wrong, string? Hung, World World, IReadOnlyList<Moment> Moments, IReadOnlyList<string> Log)
{
    public bool Red => Breaks.Count > 0 || Wrong.Count > 0 || Hung is not null;
    public IReadOnlyList<string> Timeline => _timeline ??= RunReport.Timeline(this);
    private IReadOnlyList<string>? _timeline;
}

/// <summary>One core of the evening through all its starts.</summary>
internal sealed class Copy(string name, TempFolder folder, Version version)
{
    public string Name => name;
    public TempFolder Folder { get; set; } = folder;
    public Version Version { get; set; } = version;
    public LiveCore? Core { get; set; }
    public StoreEye Eye { get; set; } = new(folder.Path);
    public int Run { get; set; }
    /// <summary>It ended and never comes back.</summary>
    public bool Gone { get; set; }
    /// <summary>The step it is started again.</summary>
    public int? Back { get; set; }
}

/// <summary>Plays one script on one world, second by second, and has every step judged by the rules.</summary>
internal sealed partial class EveningRun : IAsyncDisposable
{
    /// <summary>An end has to stand that long, or what comes a moment later is never seen.</summary>
    public const int Stands = 60, Unchanged = 120;

    private readonly Script _script;
    private readonly List<Copy> _copies = [];
    private readonly List<TempFolder> _left = [];
    private readonly List<Moment> _moments = [];
    private readonly List<string> _wrong = [], _log = [];
    private readonly PressWatch _watch;
    private readonly HashSet<int> _held = [];
    private readonly Dictionary<Scene, int> _played = [], _ready = [];
    private string? _pressedOn, _question;
    private int _step, _since;
    /// <summary>What a person read from the record of each path, from the moment it was flown.</summary>
    private readonly List<(DateTimeOffset From, PathTruth? Head)> _paths = [];
    /// <summary>How many acts there were when the line before was played.</summary>
    private int _acts;

    public World World { get; }
    /// <summary>The PC's own time for one step. It ends a run that hangs, and never lets one pass.</summary>
    public TimeSpan Guard { get; set; }
    public IReadOnlyList<Copy> Copies => _copies;
    /// <summary>The one whose page the pilot has open: the first, until it is gone for good.</summary>
    private Copy First => _copies.FirstOrDefault(c => !c.Gone) ?? _copies[0];

    private EveningRun(Script script, World world, TimeSpan guard)
    {
        (_script, World, Guard) = (script, world, guard);
        _watch = new(who => _copies.FirstOrDefault(c => c.Name == who)?.Eye);
        world.Ledger.Heard = _watch.Heard;
        world.Ledger.Flight = who => who == Ledger.Pilot ? _pressedOn : _copies.FirstOrDefault(c => c.Name == who)?.Core?.State.Flight?.Id;
    }

    /// <param name="each">Told after each step.</param>
    public static async Task<Played> Play(Script script, Func<EveningRun, int, Task>? each = null)
    {
        // It is still looked at once the run is over.
        var world = new World();
        // Longer than what waits inside a step, so that this one gets to say what it waited for.
        await using var run = new EveningRun(script, world, 2 * Support.Hung);
        return await run.Go(each);
    }

    private async Task<Played> Go(Func<EveningRun, int, Task>? each)
    {
        string? hung = null;
        var over = false;
        try
        {
            for (; _step <= _script.Limit && !over && _wrong.Count == 0; _step++)
            {
                await (_step == 0 ? Begin() : Second()).WaitAsync(Guard);
                if (each is not null) await each(this, _step).WaitAsync(Guard);
                over = Ended();
            }
        }
        catch (TimeoutException e) { hung = $"hung at step {_step}: {e.Message}"; }
        _step = Math.Min(_step - (hung is null ? 1 : 0), _script.Limit);
        foreach (var copy in _copies) _log.AddRange(copy.Core?.Log ?? []);
        var log = Ledger.InOrder(_log, l => AtOnce().IsMatch(l) ? l.Split(' ')[0] : null, l => l).ToList();
        _wrong.AddRange(Failures());
        List<Break> breaks = [];
        if (hung is null)
        {
            // The last look is at everything that is kept.
            foreach (var copy in _copies.Where(c => !c.Gone)) await Note(copy, track: true);
            breaks.AddRange(new Evening(World.Truth, World.Ledger.All, _moments) { Unwritten = _watch.Unwritten, Paths = _paths }.Breaks(over));
            if (!over && _wrong.Count == 0) breaks.Add(new("5b", _step, "end", Late()));
            _wrong.AddRange(_script.Lasts.Where(w => !Holds(w)).Select(w => $"at its end it was not so: {string.Join(' ', w)}"));
            _wrong.AddRange(_script.Expects.Where((_, i) => !_held.Contains(i)).Where(e => over || e.By <= _step).Select(e => $"by step {e.By} it was not so: {string.Join(' ', e.Words)}"));
            if (over && _step - (_script.End.Kind == "question" ? Unchanged : Stands) > _script.End.By) _wrong.Add($"its end was to come by step {_script.End.By}");
        }
        return new(_script, _step, [.. breaks.OrderBy(b => b.Step)], _wrong, hung, World, _moments, log);
    }

    /// <summary>What a core wrote down of its own that failed, and went on: none of it belongs to an evening that went well, but what its script names.</summary>
    private IEnumerable<string> Failures()
    {
        var said = _log.Select(l => l[(l.IndexOf(' ') + 1)..]).ToList();
        return said.Where(l => SaysFailed(l) && !_script.Fails.Any(f => l.Contains(f, StringComparison.Ordinal))).GroupBy(l => l, (line, all) => $"the core said that something failed, {all.Count()} times: {line}")
            .Concat(_script.Fails.Where(f => !said.Any(l => l.Contains(f, StringComparison.Ordinal))).Select(f => $"the core never said \"{f}\", and the script expects it"));
    }

    /// <summary>Whether a line of the program's log says that something did not work. Any "not" does, but for the two that tell of its own rules.</summary>
    internal static bool SaysFailed(string line) => Failed().IsMatch(line) && !Meant().IsMatch(line);

    [GeneratedRegex(@"Exception\b|\bnot\b|\bcan't\b|\b(?:fail(?:s|ed)?|errors?|broke|refused|rejected|unreadable|stuck|crashed|lost)\b|\bno (?:answer|press was made|flight is told|runway is known)\b|\bstopped:|\b(?:is|was|were) (?:empty|full|dropped)\b|\banswer(?:ed)? \d|\bstatus \d|\bended (?:early|with)\b|HRESULT|0x[0-9A-F]{8}", RegexOptions.IgnoreCase)]
    private static partial Regex Failed();

    /// <summary>A route left out for a plugin the core has no use for, and a call that waits for its turn.</summary>
    [GeneratedRegex(@"^The route \S+ of plugin \S+ is not used: wayPoint has nothing to do there\.$|: not asked, the next turn is at ")]
    private static partial Regex Meant();

    /// <summary>What a core writes of the programs it starts and closes all at once.</summary>
    [GeneratedRegex(@"^\S+ (Asking \S+ to close\.|\S+ is left open|Starting \S+[.:])")]
    private static partial Regex AtOnce();

    private static PathTruth? Head(string flight) => File.Exists(Path.Combine(AppContext.BaseDirectory, "fixtures", flight + ".head.json")) ? PathTruth.Read(flight) : null;

    /// <summary>It says where the evening stands: one that stops elsewhere is another break.</summary>
    private string Late() => (_script.Scenes.FirstOrDefault(s => !_played.ContainsKey(s)) is { } next
        ? $"the evening is not at its end by its limit: line {next.Line} was never played{(next.Due.When is { } when ? $", as no state showed {string.Join(' ', when)}" : "")}"
        : $"the evening is not at its end by its limit: it was to be {_script.End.Kind}{(_script.End.Question is { } q ? " " + q : "")}") + $"; {Where()}";

    private string Where()
    {
        if (First.Core?.State is not { } state) return "no core runs";
        string Word(string at) => state.Flight?.Asks.FirstOrDefault(a => $"ask {a.Id}" == at)?.Activity?.At is { } word ? $"{at} {word}" : at;
        string All(IEnumerable<string> ats) => string.Join(", ", ats.Distinct().Select(Word)) is { Length: > 0 } all ? all : "nothing";
        return $"msfs {World.At("msfs")}, flight {state.Flight?.Status.ToString() ?? "none"}, asked: {All(Waits.Questions(state).Select(q => q.At))}, waits: {All(Waits.All(state).Select(w => w.At))}";
    }

    private async Task Begin()
    {
        foreach (var state in _script.Start) World.Set(state);
        await Add("core", World.Pc.Folder);
        await Look();
    }

    private async Task Add(string name, TempFolder folder)
    {
        var copy = new Copy(name, folder, Version.Parse(PcStand.Own));
        _copies.Add(copy);
        await Up(copy);
    }

    private async Task Up(Copy copy)
    {
        (copy.Back, copy.Run) = (null, copy.Run + 1);
        copy.Core = await LiveCore.Start(World, World.Join(copy.Name), copy.Folder.Path, copy.Version);
    }

    private async Task Down(Copy copy)
    {
        if (copy.Core is not { } core) return;
        copy.Core = null;
        core.Seat.End();
        await core.DisposeAsync();
        _log.AddRange(core.Log);
    }

    /// <summary>What was on the disk at that moment is all that is left; what the core still writes goes to the folder that is thrown away.</summary>
    private async Task Crash(Copy copy)
    {
        var next = new TempFolder();
        Take(Directory.GetFiles(copy.Folder.Path, "*", SearchOption.AllDirectories), copy.Folder.Path, next.Path);
        await Down(copy);
        _left.Add(copy == _copies[0] ? World.Pc.Moves(next) : copy.Folder);
        copy.Folder = next;
        copy.Eye.Dispose();
        copy.Eye = new(next.Path);
    }

    /// <summary>The core still runs: a file of its store that goes meanwhile is one the disk no longer has.</summary>
    internal static void Take(IEnumerable<string> files, string from, string to)
    {
        foreach (var file in files)
        {
            var at = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(at)!);
            try { File.Copy(file, at, true); }
            catch (FileNotFoundException) { }
        }
    }

    private async Task Second()
    {
        World.Clock.Advance(TimeSpan.FromSeconds(1));
        World.Sim.Second();
        foreach (var copy in _copies.Where(c => c.Back <= _step)) await Up(copy);
        Scene? before = null;
        foreach (var scene in _script.Scenes)
        {
            if (!_played.ContainsKey(scene) && IsDue(scene, before))
            {
                (_played[scene], _acts) = (_step, World.Ledger.All.Count);
                await Do(scene);
                if (_wrong.Count > 0) return;
            }
            before = scene;
        }
        if (_script.Pilot is "willing" or "refusing" && First.Core is { } first && PilotHand.Answers(World, first.State, _script.Pilot == "willing") is var (word, values, does))
        {
            if (does is not null) World.Set(does); else await Press(first, word, values, "the pilot");
        }
        foreach (var copy in _copies) if (copy.Core is { } core) await core.Second();
        if (World.Answer())
            foreach (var copy in _copies) if (copy.Core is { } core) await core.Settle();
        await Look();
    }

    private bool IsDue(Scene scene, Scene? before)
    {
        var due = scene.Due;
        if (due.At is not null) return due.At <= _step && Holds();
        if (before is not null && !_played.ContainsKey(before)) return false;
        if (!_ready.TryGetValue(scene, out var since))
        {
            if (!Holds()) return false;
            _ready[scene] = since = due.When is null && due.Mark is null && before is not null ? _played[before] : _step;
        }
        return since + (due.After ?? 0) <= _step;

        bool Holds() => (due.Mark is not { } mark || World.Is("msfs", Script.Marks[mark])) && (due.When is not { } when || when.All(Shows));
    }

    private bool Shows(string word)
    {
        var (what, value) = (word.Split('=')[0], word[(word.IndexOf('=') + 1)..]);
        if (Script.Done(word) is var (act, on, did)) return World.Ledger.All.Skip(_acts).Any(e => e.Who != Ledger.Pilot && (e.Act == act || (act, e.Act) == (Act.Open, Act.Go)) && e.On == on && (did is null || e.What == did));
        if (First.Core?.State is not { } state) return false;
        return what switch
        {
            "ask" => state.Flight is { } asked && Waits.Open(asked).Any(a => a.Id == value) || Waits.Questions(state).Any(q => q.At == $"ask {value}"),
            "stage" => state.Flight?.Stages.LastOrDefault()?.Id is { } stage && stage.ToString().Equals(value, StringComparison.OrdinalIgnoreCase),
            "flight" => value == "none" ? state.Flight is null : value == "completed" ? state.Flight is { Status: FlightStatus.Completed or FlightStatus.EndOpen } : state.Flight?.Status.ToString().Equals(value, StringComparison.OrdinalIgnoreCase) == true,
            "found" => state.Found?.Rows.Any(r => r.Case.ToString().Equals(value, StringComparison.OrdinalIgnoreCase)) == true,
            "offers" => PilotHand.Find(World, state, value, new Dictionary<string, string>()) is not null,
            "tracker" => World.Tracker.Open is not null == (value == "records"),
            _ => World.At(what) == value,
        };
    }

    private async Task Do(Scene scene)
    {
        var copy = _copies.FirstOrDefault(c => c.Name == scene.Values.GetValueOrDefault("on", "core"));
        switch (scene.Deed)
        {
            case Deed.Fly:
                var path = scene.Values.GetValueOrDefault("with", _script.Flight);
                World.Sim.Fly(path, Whole(scene, "from") ?? 0);
                _paths.Add((World.Now, Head(path)));
                break;
            case Deed.World:
                if (scene.Values.GetValueOrDefault("for") is { } time) World.Pc.Sleeps = TimeSpan.FromMinutes(double.Parse(time.TrimEnd('m'), System.Globalization.CultureInfo.InvariantCulture));
                var settings = World.Pc.Settings;
                World.Set(scene.What);
                if (scene.Values.GetValueOrDefault("page") is { } page) World.Tracker.Show(page);
                if (Whole(scene, "late") is { } late) World.Network.Late = TimeSpan.FromSeconds(late);
                if (settings != World.Pc.Settings && First.Core is { } first) await first.Saved(World.Pc.Settings);
                break;
            case Deed.Core when scene.What == "second": await Add("second", new()); break;
            case Deed.Core when scene.What == "copy": World.Pc.KeepCopy(); break;
            case Deed.Core:
                if (copy?.Core is null) { _wrong.Add($"line {scene.Line}: no such core runs"); break; }
                if (scene.What is "crash" or "gone") await Crash(copy); else await Down(copy);
                if (scene.What == "update") copy.Version = new(copy.Version.Major, copy.Version.Minor + 1, 0);
                await Note(copy, track: true);
                if (scene.What == "gone") copy.Gone = true;
                else if (Whole(scene, "for") is { } steps) copy.Back = _step + steps; else await Up(copy);
                break;
            case Deed.Press:
                if (copy?.Core is not { } core) _wrong.Add($"line {scene.Line}: no such core runs"); else await Press(core, scene.What, scene.Values, $"line {scene.Line}");
                break;
        }
    }

    private static int? Whole(Scene scene, string name) => scene.Values.TryGetValue(name, out var value) ? int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) : null;

    private async Task Press(LiveCore core, string word, IReadOnlyDictionary<string, string> values, string by)
    {
        if (PilotHand.Find(World, core.State, word, values) is not { } offer)
        {
            _wrong.Add($"{by}: the state offers no \"{word}\"{string.Concat(values.Select(v => $" {v.Key}={v.Value}"))}");
            return;
        }
        // A new flight has no name yet.
        _pressedOn = offer.Word is Words.Dispatch or Words.FlyBooking or Words.ItsPlan ? null : core.State.Flight?.Id;
        World.Ledger.Add(Ledger.Pilot, Act.Press, Words.On, offer.Word, core.Seat.Name);
        if (word == Words.Reset)
        {
            await Erase(_copies.Single(c => c.Core == core));
            return;
        }
        if (await core.Post(offer.Path, offer.Body) is { } refused) _wrong.Add($"{by}: \"{word}\" was refused: {refused}");
        await core.Settle();
    }

    /// <summary>"Erase everything": the folder is emptied between two starts, as the program does it before it opens a file. The pilot has set wayPoint up as before.</summary>
    private async Task Erase(Copy copy)
    {
        await Down(copy);
        copy.Eye.Dispose();
        if (new FolderReset(copy.Folder.Path).Run(ResetKind.Everything).Failed is { Count: > 0 } stayed) _wrong.Add($"not erased: {string.Join(", ", stayed)}");
        copy.Eye = new(copy.Folder.Path);
        await Up(copy);
    }

    /// <summary>One moment for each core.</summary>
    private async Task Look()
    {
        // Of one that is gone for good the look when it ended is the last.
        foreach (var copy in _copies.Where(c => !c.Gone)) await Note(copy, track: false);
        for (var i = 0; i < _script.Expects.Count; i++)
            if (_step <= _script.Expects[i].By && Holds(_script.Expects[i].Words)) _held.Add(i);
    }

    private async Task Note(Copy copy, bool track)
    {
        var page = copy.Core is { } core ? await core.Page() : default;
        var kept = copy.Eye.Read(track);
        var seen = Moment.Of(World, _step, copy.Name, copy.Run, copy.Core?.State, page.Text, kept, down: copy.Core is null);
        // The same text for each second of a whole evening is more than a test can hold.
        _moments.Add(page.Same ? seen with { Page = "the state", Other = [] } : seen);
    }

    /// <summary>"found booking XEXA XEXB", "1 bookings", "0 filings".</summary>
    private bool Holds(IReadOnlyList<string> words)
    {
        var truth = World.Truth;
        if (words is ["found", "booking", var from, var to])
            return First.Core?.State.Found?.Rows.Any(r => (r.From, r.To) == (from, to)) == true || truth.Bookings.Any(b => !b.Gone && (b.From, b.To) == (from, to) && First.Core?.State.Flight is { } flight
                && (JsonSerializer.Serialize(flight.Asks, Snapshot.Json).Contains(b.Number, StringComparison.Ordinal) || flight.Plan is { } plan && truth.Plans.Any(p => p.RequestId == plan.RequestId && p.StaticId.EndsWith($"-{b.Number}", StringComparison.Ordinal))));
        if (words is [var count, var what] && int.TryParse(count, out var n))
            return n == what switch
            {
                "bookings" => truth.Bookings.Count, "plans" => truth.Plans.Count, "filings" => truth.Filings.Count, "trackings" => truth.Trackings.Count, "reports" => truth.Reports.Count,
                _ => throw new InvalidDataException($"Nothing counts {what}."),
            };
        throw new InvalidDataException($"No check says \"{string.Join(' ', words)}\".");
    }

    private bool Ended()
    {
        if (_script.Scenes.Any(s => !_played.ContainsKey(s)) || First.Core?.State is not { } state) return Not();
        var (questions, waits) = (Waits.Questions(state), Waits.All(state));
        if (_script.End is { Kind: "question", Question: var asked })
        {
            if (questions is not [var one] || one.At != $"ask {asked}" && one.At != asked || waits.Count > 0) return Not();
            var now = JsonSerializer.Serialize(state.Flight?.Asks.FirstOrDefault(a => $"ask {a.Id}" == one.At), Snapshot.Json);
            if (now != _question) (_question, _since) = (now, _step);
            return _step - _since >= Unchanged;
        }
        if (_script.End.Kind == "gate")
        {
            if (state.Flight is not { Status: FlightStatus.Open, Start: not null } || !World.Is("msfs", "gate") || questions.Count + waits.Count > 0) return Not();
        }
        else if (state.Flight is { Status: FlightStatus.Open or FlightStatus.Interrupted } || questions.Count + waits.Count > 0 || _script.Flight != "none" && World.Sim.Up || Stopped() != (_script.End.Kind == "skipped") && !(_script.End.Kind == "done" && state.Flight is null && Rule2.EndedByPilot(new(World.Truth, World.Ledger.All, _moments), World.Clock.GetUtcNow()))) return Not();
        if (_question is null) (_question, _since) = ("", _step);
        return _step - _since >= Stands;

        bool Stopped() => World.Ledger.All.LastOrDefault(e => Evening.Says(e, Words.Dispatch, Words.StopDispatch, Words.EndFlight))?.What is Words.StopDispatch or Words.EndFlight;

        bool Not()
        {
            _question = null;
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        // A step that hangs may hold its core for good: the folders go when the test run ends.
        try { foreach (var copy in _copies) await Down(copy).WaitAsync(Support.Hung); }
        catch (TimeoutException) { return; }
        foreach (var copy in _copies)
        {
            copy.Eye.Dispose();
            if (copy != _copies[0]) copy.Folder.Dispose();
        }
        foreach (var folder in _left) folder.Dispose();
        World.Dispose();
    }
}
