using System.Text.Json;
using System.Text.RegularExpressions;
using WayPoint.Core.Outside;

namespace WayPoint.Core.Aircraft;

/// <summary>One entry of SimBrief's public airframe list: figures made for one aircraft add-on, sent as the type.</summary>
/// <param name="AircraftId">The SimBrief type it stands under; not always the ICAO type.</param>
public sealed record SimBriefProfile(string Id, string Name, string AircraftId, string? Icao);

/// <summary>SimBrief's public airframe list, as wayPoint keeps it. No add-on, maker or type is named here: all of it is SimBrief's.</summary>
public static partial class ProfileCatalogue
{
    private const int Longest = 100, Most = 2000;

    [GeneratedRegex(@"\b(X-?Plane|P3D|Prepar3D|FSX|FS9)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OtherSim();

    /// <summary>The profiles of the list that fit MSFS or name no sim; null when it is not SimBrief's list.</summary>
    public static IReadOnlyList<SimBriefProfile>? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            List<SimBriefProfile> found = [];
            var types = 0;
            foreach (var type in doc.RootElement.EnumerateObject())
            {
                if (type.Value.ValueKind != JsonValueKind.Object || Text(type.Value, "aircraft_id") is not { } aircraft
                    || !type.Value.TryGetProperty("airframes", out var airframes) || airframes.ValueKind != JsonValueKind.Array) continue;
                types++;
                foreach (var a in airframes.EnumerateArray())
                {
                    if (a.ValueKind != JsonValueKind.Object || FlightPick.ParseAirframe(Text(a, "airframe_internal_id")) is not { } id
                        // SimBrief's own default: that is the plain type.
                        || id == aircraft) continue;
                    var name = Text(a, "airframe_comments") ?? Text(a, "airframe_name");
                    if (name is null || (OtherSim().IsMatch(name) && !name.Contains("MSFS", StringComparison.OrdinalIgnoreCase))) continue;
                    found.Add(new(id, name.Length > Longest ? name[..Longest].TrimEnd() : name, aircraft, FlightPick.ParseType(Text(a, "airframe_icao"))));
                    if (found.Count == Most) return found;
                }
            }
            return types == 0 ? null : found;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    /// <summary>What is offered for a type: by SimBrief's own type or by the ICAO type of the profile.</summary>
    public static IReadOnlyList<SimBriefProfile> For(IReadOnlyList<SimBriefProfile> all, string type) =>
        [.. all.Where(p => p.AircraftId == type || p.Icao == type).DistinctBy(p => p.Id)];

    private static string? Text(JsonElement of, string name) =>
        of.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()?.Trim() is { Length: > 0 } text ? text : null;
}

/// <summary>Where the list comes from: its text, or null when there is no answer.</summary>
public interface IProfileSource
{
    Task<string?> ReadAsync(CancellationToken ct);
}

/// <summary>One GET of the public list. Nothing about the pilot is sent.</summary>
public sealed class HttpProfileSource(HttpClient http, string version, Action<string> log) : IProfileSource
{
    public static readonly Uri Address = new("https://www.simbrief.com/api/inputs.airframes.json");
    private const int MostBytes = 16 * 1024 * 1024;

    public async Task<string?> ReadAsync(CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Address);
            request.Headers.UserAgent.ParseAdd($"wayPoint/{version}");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MostBytes)
            {
                log($"SimBrief's airframe list: status {(int)response.StatusCode}");
                return null;
            }
            return await response.Content.ReadAsStringAsync(limit.Token);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException)
        {
            ct.ThrowIfCancellationRequested();
            log($"SimBrief's airframe list: {e.GetType().Name}");
            return null;
        }
    }
}

/// <summary>The example list of the fixtures.</summary>
public sealed class FixtureProfileSource(string path) : IProfileSource
{
    public int Reads { get; private set; }

    public Task<string?> ReadAsync(CancellationToken ct)
    {
        Reads++;
        return Task.FromResult(File.Exists(path) ? File.ReadAllText(path) : null);
    }
}

/// <param name="ReadAt">When SimBrief gave the list. Null: it could not be read now, and there is no copy of it either.</param>
/// <param name="Answered">False: the last try brought nothing, and <paramref name="Held"/> says so when wayPoint may not ask.</param>
public sealed record ProfilesKept(DateTimeOffset? ReadAt, IReadOnlyList<SimBriefProfile> All, bool Answered = true, OutsideHold? Held = null);

/// <summary>
/// The list, fetched when Fly first needs it and then at most once a day, with a copy in the data folder. No answer, or one that
/// is not the list: the copy serves, however old; without one it can't be read. The next try is then ten minutes away.
/// </summary>
public sealed class ProfileShelf(IProfileSource source, string folder, TimeProvider clock, Action<string> log, OutsideCalls? outside = null)
{
    public const string FileName = "simbrief-profiles.json";
    public static readonly TimeSpan Fresh = TimeSpan.FromDays(1), RetryAfter = TimeSpan.FromMinutes(10);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Copy(DateTimeOffset At, List<SimBriefProfile>? Profiles);

    private readonly SemaphoreSlim _one = new(1, 1);
    private Copy? _copy;
    private bool _looked;
    private DateTimeOffset? _tried;
    private int _tries;
    private bool _failed;
    private string Path_ => Path.Combine(folder, FileName);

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
                if (await source.ReadAsync(ct) is { } text)
                {
                    if (ProfileCatalogue.Parse(text) is { } all)
                    {
                        _failed = false;
                        Save(_copy = new(now, [.. all]));
                    }
                    else log("SimBrief's airframe list is not what wayPoint knows; it is left as it was.");
                }
                _tries++;
            }
            return new(_copy?.At, _copy?.Profiles ?? [], !_failed, _failed ? outside?.Until(Plans.SimBriefAddress.Site) : null);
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
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"SimBrief's airframe list was not kept: {e.GetType().Name}"); }
    }
}

/// <summary>The pilot's own saved airframes, as SimBrief's page listed them last, kept for the next start with the name they belong to.</summary>
public sealed class SavedAirframesFile(string folder, Action<string> log)
{
    public const string FileName = "simbrief-airframes.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Stored(string Pilot, List<Plans.RawAirframe>? Airframes);

    private string Path_ => Path.Combine(folder, FileName);
    private readonly object _gate = new();
    private IReadOnlyList<Plans.RawAirframe> _listed = [];

    /// <summary>As SimBrief's page listed them last. In memory only, until they are saved.</summary>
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
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log($"Your SimBrief airframes were not kept: {e.GetType().Name}"); }
    }
}
