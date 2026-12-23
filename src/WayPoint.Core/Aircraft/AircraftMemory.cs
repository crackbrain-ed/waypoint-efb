using System.Text.Json;
using System.Text.Json.Serialization;

namespace WayPoint.Core.Aircraft;

public sealed record RememberedAircraft(string Registration, string AircraftType);

/// <summary>What wayPoint keeps between flights: the last callsign, and the types the pilot picked once.</summary>
public sealed record AircraftMemory(
    string? Callsign,
    IReadOnlyDictionary<string, string> TypeByRegistration, IReadOnlyDictionary<string, string> TypeByModel)
{
    /// <summary>Stands for the planner's plain type, chosen by the pilot over a profile.</summary>
    public const string DefaultProfile = "default";

    /// <summary>The planner's profile last sent for a registration, and the last one for its type.</summary>
    public IReadOnlyDictionary<string, string> ProfileByRegistration { get; init; } = new Dictionary<string, string>();
    public IReadOnlyDictionary<string, string> ProfileByType { get; init; } = new Dictionary<string, string>();

    /// <summary>The registration's own choice; the type's for one not seen before. Null: none was made.</summary>
    public string? ProfileFor(string? registration, string type) =>
        (registration is not null ? ProfileByRegistration.GetValueOrDefault(registration) : null) ?? ProfileByType.GetValueOrDefault(type);

    public static AircraftMemory Empty { get; } = new(null, new Dictionary<string, string>(), new Dictionary<string, string>());
}

/// <summary>What one accepted planned Start adds to the memory. Immutable: it leaves the session's channel.</summary>
/// <param name="ModelKey">Set only when the registration is a scanned livery whose type was not found.</param>
public sealed record StartRemembered(RememberedAircraft Aircraft, string? Callsign, string? ModelKey, bool KeepCallsign = false)
{
    /// <summary>The profile that was sent, or <see cref="AircraftMemory.DefaultProfile"/>; null keeps what is remembered.</summary>
    public string? Profile { get; init; }

    public AircraftMemory AddTo(AircraftMemory memory)
    {
        var byReg = new Dictionary<string, string>(memory.TypeByRegistration, StringComparer.OrdinalIgnoreCase)
            { [Aircraft.Registration] = Aircraft.AircraftType };
        var byModel = new Dictionary<string, string>(memory.TypeByModel, StringComparer.OrdinalIgnoreCase);
        if (ModelKey is { } key) byModel[key] = Aircraft.AircraftType;
        var next = memory with { Callsign = KeepCallsign ? memory.Callsign : string.IsNullOrEmpty(Callsign) ? null : Callsign, TypeByRegistration = byReg, TypeByModel = byModel };
        return Profile is not { } profile ? next : next with
        {
            ProfileByRegistration = new Dictionary<string, string>(memory.ProfileByRegistration, StringComparer.OrdinalIgnoreCase) { [Aircraft.Registration] = profile },
            ProfileByType = new Dictionary<string, string>(memory.ProfileByType, StringComparer.OrdinalIgnoreCase) { [Aircraft.AircraftType] = profile },
        };
    }

    /// <summary>Model folder plus its required tags, so variants of one folder never share a type.</summary>
    public static string KeyOf(AircraftModel model) => (model.Folder + "|" + (model.RequiredTags ?? "")).ToUpperInvariant();
}

/// <summary>aircraft.json in the data folder, replaced whole through a .tmp as settings.json is.</summary>
public sealed class AircraftMemoryFile(string folder, Action<string> log)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly object _gate = new();
    /// <summary>Additions that could not be written; the next save writes them first, so they hold until the program ends.</summary>
    private readonly List<StartRemembered> _unwritten = [];
    private string Path_ => Path.Combine(folder, "aircraft.json");

    /// <summary>Empty when missing or damaged; null when the file can't be read right now.</summary>
    public AircraftMemory? Load()
    {
        lock (_gate) return LoadNow();
    }

    private AircraftMemory? LoadNow()
    {
        try
        {
            string text;
            try { text = File.ReadAllText(Path_); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return AircraftMemory.Empty; }
            var read = JsonSerializer.Deserialize<Stored>(text, Json);
            if (read is null) { log("The aircraft file is empty; it is read as empty."); return AircraftMemory.Empty; }
            return new(string.IsNullOrWhiteSpace(read.Callsign) ? null : read.Callsign,
                Clean(read.TypeByRegistration), Clean(read.TypeByModel))
                { ProfileByRegistration = Clean(read.ProfileByRegistration), ProfileByType = Clean(read.ProfileByType) };
        }
        catch (JsonException e)
        {
            log($"The aircraft file is unreadable ({e.GetType().Name}); it is read as empty.");
            return AircraftMemory.Empty;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The aircraft file can't be read: {e.GetType().Name}");
            return null;
        }
    }

    /// <summary>Entry by entry, the last of keys that differ only in case winning; a null or empty key or type is dropped.</summary>
    private static Dictionary<string, string> Clean(Dictionary<string, string>? stored)
    {
        var clean = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, value) in stored ?? [])
            if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(value)) clean[key] = value;
        return clean;
    }

    /// <summary>The memory with the addition, as written; null when it could not be read or written (nothing was written then).</summary>
    public AircraftMemory? Update(StartRemembered remembered)
    {
        lock (_gate)
        {
            if (LoadNow() is not { } now) { _unwritten.Add(remembered); return null; }
            var next = remembered.AddTo(_unwritten.Aggregate(now, (memory, earlier) => earlier.AddTo(memory)));
            try
            {
                Write(next);
                _unwritten.Clear();
                return next;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log($"The aircraft file can't be written: {e.GetType().Name}");
                _unwritten.Add(remembered);
                return null;
            }
        }
    }

    /// <summary>For a reset of the settings: the remembered aircraft stay, the planner's profiles chosen for them go. Throws when it can't be written.</summary>
    /// <returns>False when there was none to forget.</returns>
    public bool ForgetProfiles()
    {
        lock (_gate)
        {
            if (LoadNow() is not { } now) throw new IOException("The aircraft file can't be read.");
            if (now.ProfileByRegistration.Count == 0 && now.ProfileByType.Count == 0) return false;
            Write(now with { ProfileByRegistration = new Dictionary<string, string>(), ProfileByType = new Dictionary<string, string>() });
            return true;
        }
    }

    private void Write(AircraftMemory next)
    {
        static Dictionary<string, string>? Kept(IReadOnlyDictionary<string, string> of) => of.Count == 0 ? null : of.ToDictionary(p => p.Key, p => p.Value);
        var temp = Path_ + ".tmp";
        Directory.CreateDirectory(folder);
        File.WriteAllText(temp, JsonSerializer.Serialize(new Stored(next.Callsign,
            next.TypeByRegistration.ToDictionary(p => p.Key, p => p.Value), next.TypeByModel.ToDictionary(p => p.Key, p => p.Value),
            Kept(next.ProfileByRegistration), Kept(next.ProfileByType)), Json));
        File.Move(temp, Path_, true);
    }

    private sealed record Stored(string? Callsign,
        Dictionary<string, string>? TypeByRegistration, Dictionary<string, string>? TypeByModel,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, string>? ProfileByRegistration = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, string>? ProfileByType = null);
}
