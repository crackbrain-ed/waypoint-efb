using System.Security.Cryptography;
using System.Text.Json;

namespace WayPoint.Core.Lock;

/// <summary>A phone's or tablet's session: only the hash of its token is kept.</summary>
public sealed record DeviceRecord(string Hash, DateTimeOffset Expires);

public interface IDeviceStore
{
    /// <summary>Empty when nothing is kept or the file can't be read: every device then enters the PIN again.</summary>
    IReadOnlyList<DeviceRecord> Load();
    /// <summary>False when nothing was changed.</summary>
    bool Save(IReadOnlyList<DeviceRecord> records);
}

/// <summary>devices.dat in the data folder: the sessions, protected, replaced whole.</summary>
public sealed class FileDeviceStore(string folder, IProtector protector, Action<string> log) : IDeviceStore
{
    private sealed record Stored(int Version, List<DeviceRecord>? Sessions);

    private string Path_ => Path.Combine(folder, "devices.dat");

    public IReadOnlyList<DeviceRecord> Load()
    {
        try
        {
            byte[] kept;
            try { kept = File.ReadAllBytes(Path_); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return []; }
            var stored = JsonSerializer.Deserialize<Stored>(protector.Unprotect(kept));
            if (stored is { Version: 1, Sessions: { } sessions } && sessions.All(s => s is { Hash.Length: > 0 })) return sessions;
            log("The device file is not valid.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            log($"The device file can't be read: {e.GetType().Name}");
        }
        return [];
    }

    public bool Save(IReadOnlyList<DeviceRecord> records)
    {
        var temp = Path_ + ".tmp";
        try
        {
            Directory.CreateDirectory(folder);
            var plain = JsonSerializer.SerializeToUtf8Bytes(new Stored(1, records.ToList()));
            File.WriteAllBytes(temp, protector.Protect(plain));
            File.Move(temp, Path_, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            log($"The device file can't be written: {e.GetType().Name}");
            return false;
        }
    }
}
