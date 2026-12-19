using System.Security.Cryptography;
using System.Text;
using WayPoint.Core.Lock;

namespace WayPoint.Core.RealWorld;

public interface IFr24KeyStore
{
    Fr24Key? Load();
    /// <summary>False when nothing was changed.</summary>
    bool Save(Fr24Key key);
    /// <summary>False when nothing was changed. Removing a missing file is success.</summary>
    bool Remove();
}

/// <summary>fr24.dat in the data folder: the token, protected, replaced whole.</summary>
public sealed class FileFr24KeyStore(string folder, IProtector protector, Action<string> log) : IFr24KeyStore
{
    private string Path_ => Path.Combine(folder, "fr24.dat");

    public Fr24Key? Load()
    {
        try
        {
            byte[] kept;
            try { kept = File.ReadAllBytes(Path_); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
            return Fr24Key.Parse(Encoding.UTF8.GetString(protector.Unprotect(kept)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            log($"Flightradar24 key unreadable: {e.GetType().Name}");
            return null;
        }
    }

    public bool Save(Fr24Key key)
    {
        var temp = Path_ + ".tmp";
        try
        {
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(temp, protector.Protect(Encoding.UTF8.GetBytes(key.Value)));
            File.Move(temp, Path_, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            log($"Flightradar24 key not saved: {e.GetType().Name}");
            return false;
        }
    }

    public bool Remove()
    {
        try
        {
            File.Delete(Path_);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"Flightradar24 key not removed: {e.GetType().Name}");
            return false;
        }
    }
}
