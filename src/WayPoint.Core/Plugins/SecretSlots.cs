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
/// The secrets of the plugins, each in a file of the data folder. The file goes by the plugin's id, which no two have; nothing a plugin
/// declares names it. No plugin is handed a slot, and nothing lists them.
/// </summary>
public sealed class SecretSlots(string folder, IProtector protector, Action<string> log)
{
    /// <summary>The folder of the data folder with one file for each. A reset takes it away whole.</summary>
    public const string Folder = "keys";

    /// <summary>How the file of a secret ends, behind the plugin's id.</summary>
    internal const string FileEnd = ".dat";

    /// <summary>The file of a plugin's secret that stands in the data folder itself; null when it has none there.</summary>
    internal static string? FileBeside(PluginManifest plugin) => ManifestCheck.IsId(plugin.Id)
        && plugin.Settings?.FirstOrDefault(s => s?.Kind == SettingKind.Secret) is { ShowsEnding: true } ? plugin.Id + FileEnd : null;

    /// <summary>
    /// The key the questions of this plugin may carry: an airline's alone. The real flights are asked by a client of their own, which counts
    /// what each question costs, and no other kind of plugin has a key put on what it asks.
    /// </summary>
    public SecretKey? OfAirline(PluginRegistry? plugins, PluginManifest plugin) => plugins?.Programs.Fills<IAirline>(plugin.Id) == true ? For(plugin)?.Load() : null;

    /// <summary>The slot of the secret this plugin declares; null when it declares none, may not have one or its name is not its own.</summary>
    public ISecretSlot? For(PluginManifest plugin)
    {
        if (!plugin.Capabilities.Contains(Capability.Secret) || !ManifestCheck.IsId(plugin.Id)
            || plugin.Settings.FirstOrDefault(s => s.Kind == SettingKind.Secret) is not { Saved: { } saved } secret || !Setup.PluginNames.May(plugin, saved)) return null;
        // The one key from before there were plugins stays where it is: it is the one whose ending is shown.
        return new FileSecretSlot(Path.Combine(secret.ShowsEnding ? folder : Path.Combine(folder, Folder), plugin.Id + FileEnd), plugin.Name, protector, log);
    }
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
