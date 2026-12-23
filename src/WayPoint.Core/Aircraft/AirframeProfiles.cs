using System.Text.Json;
using WayPoint.Core.Outside;
using WayPoint.Core.Setup;

namespace WayPoint.Core.Aircraft;

/// <summary>One entry of the planner's public airframe list: figures made for one aircraft add-on, sent as the type.</summary>
/// <param name="AircraftId">The planner's type it stands under; not always the ICAO type.</param>
public sealed record AirframeProfile(string Id, string Name, string AircraftId, string? Icao)
{
    /// <summary>What is offered for a type: by the planner's own type or by the ICAO type of the profile.</summary>
    public static IReadOnlyList<AirframeProfile> For(IReadOnlyList<AirframeProfile> all, string type) =>
        [.. all.Where(p => p.AircraftId == type || p.Icao == type).DistinctBy(p => p.Id)];
}

/// <param name="All">Null when there is no answer, and then <paramref name="Why"/> says so for the log.</param>
public sealed record ProfilesRead(IReadOnlyList<AirframeProfile>? All, string? Why);

/// <summary>Where the list comes from. Nothing about the pilot is asked.</summary>
public interface IProfileSource
{
    Task<ProfilesRead> ReadAsync(CancellationToken ct);
}

/// <param name="ReadAt">When the planner gave the list. Null: it could not be read now, and there is no copy of it either.</param>
/// <param name="Answered">False: the last try brought nothing, and <paramref name="Held"/> says so when wayPoint may not ask.</param>
public sealed record ProfilesKept(DateTimeOffset? ReadAt, IReadOnlyList<AirframeProfile> All, bool Answered = true, OutsideHold? Held = null);

/// <summary>
/// The list, fetched when Fly first needs it and then at most once a day, with a copy in the data folder. No answer, or one that
/// is not the list: the copy serves, however old; without one it can't be read. The next try is then ten minutes away.
/// </summary>
/// <param name="planner">The plugin that gives the list: its copy is its own.</param>
/// <param name="site">The site the list is counted at.</param>
public sealed class ProfileShelf(IProfileSource source, string folder, string planner, TimeProvider clock, Action<string> log, OutsideCalls? outside = null, string? site = null)
{
    /// <summary>What the file of every planner ends with, after its id.</summary>
    public const string FileEnd = "-profiles.json";
    public static readonly TimeSpan Fresh = TimeSpan.FromDays(1), RetryAfter = TimeSpan.FromMinutes(10);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Copy(DateTimeOffset At, List<AirframeProfile>? Profiles);

    private readonly SemaphoreSlim _one = new(1, 1);
    private Copy? _copy;
    private bool _looked;
    private DateTimeOffset? _tried;
    private int _tries;
    private bool _failed;
    private string Path_ => Path.Combine(folder, planner + FileEnd);

    /// <summary>A name for the pass; null for an id the list does not hold.</summary>
    public string? NameOf(string id) => _copy?.Profiles?.FirstOrDefault(p => p.Id == id)?.Name;

    public bool Holds(string id) => NameOf(id) is not null;

    /// <param name="again">The pilot pressed: read now, however young the copy is. One under way serves.</param>
    public async Task<ProfilesKept> ReadAsync(CancellationToken ct, bool again = false)
    {
        var tries = Volatile.Read(ref _tries);
        await _one.WaitAsync(ct);
        try
        {
            var now = clock.GetUtcNow();
            if (!_looked) (_looked, _copy) = (true, Load());
            // A copy from the future is a clock that was set back: it is read again.
            var fresh = _copy is { } kept && now - kept.At is var age && age >= TimeSpan.Zero && age < Fresh;
            if (again ? tries == _tries : !fresh && (_tried is not { } tried || now - tried >= RetryAfter || now < tried))
            {
                (_tried, _failed) = (now, true);
                var read = await source.ReadAsync(ct);
                if (read.All is { } all)
                {
                    _failed = false;
                    Save(_copy = new(now, [.. all]));
                }
                else log($"The airframe list was not read, it is left as it was: {read.Why}");
                _tries++;
            }
            return new(_copy?.At, _copy?.Profiles ?? [], !_failed, _failed ? outside?.Until(site ?? OutsideSites.NotDeclared) : null);
        }
        finally { _one.Release(); }
    }

    private Copy? Load()
    {
        try
        {
            var copy = JsonSerializer.Deserialize<Copy>(File.ReadAllText(Path_), Json);
            return copy?.Profiles is { } all && all.All(p => p is { Name.Length: > 0, AircraftId: not null } && FlightPick.ParseAirframe(p.Id) is not null) ? copy : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private void Save(Copy copy)
    {
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path_ + ".tmp", JsonSerializer.Serialize(copy, Json));
            File.Move(Path_ + ".tmp", Path_, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"The airframe list was not kept: {e.GetType().Name}"); }
    }
}

/// <summary>The pilot's own saved airframes, as the planner's page listed them last, kept for the next start with the name they belong to.</summary>
/// <param name="planner">The plugin whose page lists them: the file is its own.</param>
public sealed class SavedAirframesFile(string folder, string planner, Action<string> log)
{
    /// <summary>What the file of every planner ends with, after its id.</summary>
    public const string FileEnd = "-airframes.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Stored(string Pilot, List<Plans.RawAirframe>? Airframes);

    private string Path_ => Path.Combine(folder, planner + FileEnd);
    private readonly object _gate = new();
    private IReadOnlyList<Plans.RawAirframe> _listed = [];

    /// <summary>As the planner's page listed them last. In memory only, until they are saved.</summary>
    public IReadOnlyList<Plans.RawAirframe> Listed
    {
        get { lock (_gate) return _listed; }
    }

    /// <summary>Told when <see cref="Listed"/> has changed.</summary>
    public Action Changed { get; set; } = () => { };

    /// <summary>What a look at the planning page listed. A page that lists none takes nothing back.</summary>
    public void Seen(IReadOnlyList<Plans.RawAirframe> seen)
    {
        if (seen.Count > 0) Hold(seen);
    }

    public void Forget() => Hold([]);

    private void Hold(IReadOnlyList<Plans.RawAirframe> airframes)
    {
        lock (_gate)
        {
            if (airframes.SequenceEqual(_listed)) return;
            _listed = airframes;
        }
        Changed();
    }

    /// <summary>Nothing for another pilot's.</summary>
    public IReadOnlyList<Plans.RawAirframe> Load(string? pilot)
    {
        if (pilot is null) return [];
        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(Path_), Json);
            return stored?.Pilot == pilot && stored.Airframes is { } all && all.All(a => a is { Value: not null, Text: not null }) ? all : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return []; }
    }

    /// <summary>An empty list takes the file away.</summary>
    public void Save(string? pilot, IReadOnlyList<Plans.RawAirframe> airframes)
    {
        try
        {
            if (pilot is null || airframes.Count == 0)
            {
                File.Delete(Path_);
                return;
            }
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path_ + ".tmp", JsonSerializer.Serialize(new Stored(pilot, [.. airframes]), Json));
            File.Move(Path_ + ".tmp", Path_, true);
        }
        catch (DirectoryNotFoundException) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"Your own airframes were not kept: {e.GetType().Name}"); }
    }
}
