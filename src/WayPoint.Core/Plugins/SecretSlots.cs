using System.Security.Cryptography;
using System.Text;
using WayPoint.Core.Lock;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

/// <summary>Where one plugin's secret is kept.</summary>
public interface ISecretSlot
{
    SecretKey? Load();
    /// <summary>False when nothing was changed.</summary>
    bool Save(SecretKey key);
    /// <summary>False when nothing was changed. Removing a missing file is success.</summary>
    bool Remove();
}

/// <summary>
/// The secrets of the plugins, each in a file of the data folder. Which file a saved value has is the core's own list; a
/// declaration only picks its own entry. No plugin is handed a slot, and nothing lists them.
/// </summary>
/// <param name="files">By the name of the saved value.</param>
public sealed class SecretSlots(string folder, IReadOnlyDictionary<string, string> files, IProtector protector, Action<string> log)
{
    /// <summary>The slot of the secret this plugin declares; null when it declares none, may not have one or it is on no list.</summary>
    public ISecretSlot? For(PluginManifest plugin) =>
        plugin.Capabilities.Contains(Capability.Secret) && plugin.Settings.FirstOrDefault(s => s.Kind == SettingKind.Secret)?.Saved is { } saved
            && files.TryGetValue(saved, out var file) ? new FileSecretSlot(Path.Combine(folder, file), plugin.Name, protector, log) : null;
}

/// <summary>One file: the secret, protected, replaced whole.</summary>
/// <param name="name">Whose it is, for the log.</param>
public sealed class FileSecretSlot(string file, string name, IProtector protector, Action<string> log) : ISecretSlot
{
    public SecretKey? Load()
    {
        try
        {
            byte[] kept;
            try { kept = File.ReadAllBytes(file); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
            return SecretKey.Parse(Encoding.UTF8.GetString(protector.Unprotect(kept)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            log($"{name} key unreadable: {e.GetType().Name}");
            return null;
        }
    }

    public bool Save(SecretKey key)
    {
        var temp = file + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(temp, protector.Protect(Encoding.UTF8.GetBytes(key.Value)));
            File.Move(temp, file, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            log($"{name} key not saved: {e.GetType().Name}");
            return false;
        }
    }

    public bool Remove()
    {
        try
        {
            File.Delete(file);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"{name} key not removed: {e.GetType().Name}");
            return false;
        }
    }
}
