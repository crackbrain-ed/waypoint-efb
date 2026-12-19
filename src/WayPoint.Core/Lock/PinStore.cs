using System.Security.Cryptography;
using System.Text.Json;

namespace WayPoint.Core.Lock;

/// <param name="LockAfterMinutes">0 means Never.</param>
public sealed record PinRecord(PinHash Pin, int LockAfterMinutes);

public enum PinFile { None, Held, Unreadable }

public interface IPinStore
{
    (PinFile State, PinRecord? Record) Load();
    /// <summary>False when nothing was changed.</summary>
    bool Save(PinRecord record);
    /// <summary>False when nothing was changed. Deleting a missing file is success.</summary>
    bool Delete();
}

/// <summary>Turns the kept bytes into something only this Windows account can read, and back.</summary>
public interface IProtector
{
    byte[] Protect(byte[] plain);
    /// <exception cref="CryptographicException">The bytes can't be unprotected.</exception>
    byte[] Unprotect(byte[] kept);
}

/// <summary>pin.dat in the data folder: the whole record, protected, replaced whole.</summary>
public sealed class FilePinStore(string folder, IProtector protector, Action<string> log) : IPinStore
{
    public static readonly int[] AllowedMinutes = [0, 1, 5, 15, 30, 60];

    private sealed record Stored(int Version, byte[]? Salt, byte[]? Hash, int Iterations, int LockAfterMinutes);

    private string Path_ => Path.Combine(folder, "pin.dat");

    public (PinFile State, PinRecord? Record) Load()
    {
        byte[] kept;
        try
        {
            // Not File.Exists: it answers "no" for a file it may not look at.
            try { kept = File.ReadAllBytes(Path_); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return (PinFile.None, null); }
            var stored = JsonSerializer.Deserialize<Stored>(protector.Unprotect(kept));
            if (stored is { Version: 1, Salt.Length: >= PinHash.SaltBytes, Hash.Length: PinHash.HashBytes, Iterations: >= 300_000 and <= 10_000_000 }
                && AllowedMinutes.Contains(stored.LockAfterMinutes))
                return (PinFile.Held, new PinRecord(new PinHash(stored.Salt, stored.Hash, stored.Iterations), stored.LockAfterMinutes));
            log("The PIN file is not valid.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            log($"The PIN file can't be read: {e.GetType().Name}");
        }
        return (PinFile.Unreadable, null);
    }

    public bool Save(PinRecord record)
    {
        var temp = Path_ + ".tmp";
        try
        {
            Directory.CreateDirectory(folder);
            var plain = JsonSerializer.SerializeToUtf8Bytes(
                new Stored(1, record.Pin.Salt, record.Pin.Hash, record.Pin.Iterations, record.LockAfterMinutes));
            File.WriteAllBytes(temp, protector.Protect(plain));
            File.Move(temp, Path_, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            log($"The PIN file can't be written: {e.GetType().Name}");
            return false;
        }
    }

    public bool Delete()
    {
        try
        {
            File.Delete(Path_);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The PIN file can't be removed: {e.GetType().Name}");
            return false;
        }
    }
}
