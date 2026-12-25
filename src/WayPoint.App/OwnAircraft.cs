using WayPoint.Core.Plugins;
using WayPoint.Core.Setup;

namespace WayPoint.App;

public enum OwnAnswer { Ok, Unknown, Changed, TooMuch, NotSaved }

/// <summary>
/// The pilot's own aircraft profiles while wayPoint runs: the folder is read at the start and whenever a page asks how the plugins
/// stand, and what is switched on goes to the session. A file that changed is off from the next look on.
/// </summary>
public sealed class OwnAircraft
{
    private readonly object _gate = new();
    private readonly OwnProfiles _profiles;
    private readonly PluginRegistry _plugins;
    private readonly SetupService _setup;
    private readonly SessionWorker _worker;
    private readonly Action<string> _openFolder, _log;
    private string _said = "";
    private IReadOnlyList<string> _builtIn;

    public OwnAircraft(OwnProfiles profiles, PluginRegistry plugins, SetupService setup, SessionWorker worker, Action<string> openFolder, Action<string> log)
    {
        (_profiles, _plugins, _setup, _worker, _openFolder, _log) = (profiles, plugins, setup, worker, openFolder, log);
        _builtIn = [.. plugins.Profiles.All.Select(p => p.Id)];
        // Also a settings file that could be read only later.
        setup.Changed += Apply;
        Look();
    }

    /// <summary>Reads the folder anew.</summary>
    /// <returns>Each file, with whether it is in use.</returns>
    public IReadOnlyList<(OwnProfile File, bool On)> Look()
    {
        lock (_gate)
        {
            _profiles.Read();
            Apply();
            return _profiles.Files.Select(f => (f, _profiles.Uses(f))).ToList();
        }
    }

    private void Apply()
    {
        lock (_gate)
        {
            // One of wayPoint's own aircraft may have been switched on or off too.
            var builtIn = _plugins.Profiles.All;
            var other = !builtIn.Select(p => p.Id).SequenceEqual(_builtIn);
            if (_profiles.Use(_setup.Settings.OwnProfiles) || other)
            {
                _builtIn = [.. builtIn.Select(p => p.Id)];
                var all = new AircraftProfiles([.. builtIn, .. _profiles.InUse]);
                _ = _worker.Command((s, _) => { s.AircraftProfiles = all; return true; });
            }
            var (files, unused) = (_profiles.Files.Count, _profiles.Files.Count(f => f.Profile is null));
            var says = files == 0 ? "" : $"Aircraft profiles of the pilot's own: {files}, of them {_profiles.InUse.Count} in use and {unused} not usable.";
            if (says != _said && files > 0) _log(says);
            _said = says;
        }
    }

    /// <summary>Switches one of the pilot's files on or off, as it stands in the folder at this press.</summary>
    /// <param name="version">The file as the page showed it: another one is not what the pilot agreed to.</param>
    public async Task<OwnAnswer> SwitchAsync(string id, bool on, string? version)
    {
        IReadOnlyList<OwnProfileOn> there;
        OwnProfileOn mine;
        lock (_gate)
        {
            Look();
            if (_profiles.Files.FirstOrDefault(f => f.Profile is not null && f.Id == id) is not { Profile: { } profile } file) return OwnAnswer.Unknown;
            if (file.Sha256 != version) return OwnAnswer.Changed;
            if (on && !_profiles.Fits(profile)) return OwnAnswer.TooMuch;
            mine = new(file.File, file.Sha256!);
            there = _profiles.Files.Where(f => f.Profile is not null).Select(f => new OwnProfileOn(f.File, f.Sha256!)).ToList();
        }
        // A file that is gone or changed leaves the list with this.
        var saved = await _setup.OwnProfilesAsync(held => [.. held.Where(h => h != mine && there.Contains(h)), .. on ? [mine] : Array.Empty<OwnProfileOn>()]);
        return saved == SetupResult.Ok ? OwnAnswer.Ok : OwnAnswer.NotSaved;
    }

    /// <summary>False when Windows could not open it, or something else stands in its place.</summary>
    public bool OpenFolder()
    {
        try
        {
            if (!_profiles.Make())
            {
                _log("The folder of the aircraft profiles is a link and was not opened.");
                return false;
            }
            _openFolder(_profiles.Folder);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            _log($"The folder of the aircraft profiles could not be opened ({e.GetType().Name}).");
            return false;
        }
    }
}
