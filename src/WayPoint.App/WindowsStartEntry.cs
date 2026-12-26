using System.Security;
using Microsoft.Win32;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>wayPoint's one value in the list of programs that Windows starts at sign-in. Nothing else of the list can be reached through it.</summary>
internal interface IWindowsStartList
{
    /// <summary>The command it holds; null for none.</summary>
    string? Read();
    void Write(string command);
    void Remove();
}

/// <summary>The real one: "wayPoint" under this user's own Run key.</summary>
internal sealed class WindowsStartList : IWindowsStartList
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "wayPoint";

    public string? Read()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key, writable: false);
        return key?.GetValue(Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString();
    }

    public void Write(string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(Key);
        key.SetValue(Name, command, RegistryValueKind.String);
    }

    public void Remove()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Key, writable: true);
        key?.DeleteValue(Name, throwOnMissingValue: false);
    }
}

/// <summary>
/// "Start with Windows". What is written is this program's own path and <see cref="AppOptions.TraySwitch"/>, and nothing that a
/// setting or an argument says. Only the pilot's own run has the list, and only an installed wayPoint changes it: any other leaves
/// it alone. No path is logged, it may hold the Windows user name.
/// </summary>
internal sealed class WindowsStartEntry
{
    /// <summary>Windows reads no longer command there.</summary>
    internal const int Longest = 260;

    private static readonly string ProgramFile = typeof(WindowsStartEntry).Assembly.GetName().Name + ".exe";

    private readonly IWindowsStartList? _list;
    private readonly string? _command;
    private readonly bool _installed;
    private readonly Action<string> _log;

    private WindowsStartEntry(IWindowsStartList? list, string? program, Action<string> log) =>
        (_list, _command, _installed, _log) = (list, Command(program), Installed(program), log);

    /// <param name="test">A test run, by <see cref="UnseenWindows.Test"/>.</param>
    /// <param name="list">Makes the list; never asked for a run that is not the pilot's own.</param>
    /// <param name="program">The running program's path. An update keeps it: the updater changes what is in its folder.</param>
    public static WindowsStartEntry For(AppOptions options, bool test, Func<IWindowsStartList> list, string? program, Action<string> log) =>
        new(!test && IsPilots(options) ? list() : null, program, log);

    /// <summary>The updater stands beside the program's folder, as in an install and in the portable zip. A build started from its own folder has none.</summary>
    internal static bool Installed(string? program) =>
        Path.GetDirectoryName(Path.GetDirectoryName(program)) is { } root && File.Exists(Path.Combine(root, "Update.exe"));

    /// <summary>The real sim and the usual data folder: no replay, no example flight and no folder of its own.</summary>
    internal static bool IsPilots(AppOptions options) => options is { Sim: SimSourceKind.Real, Fixture: null }
        && Path.TrimEndingDirectorySeparator(options.DataFolder).Equals(new AppOptions().DataFolder, StringComparison.OrdinalIgnoreCase);

    /// <summary>Null for a program that is not wayPoint's own file, as a host that runs it, or whose command is too long for Windows.</summary>
    internal static string? Command(string? program) =>
        program is not null && Path.IsPathFullyQualified(program) && !program.Contains('"') && Path.GetFileName(program).Equals(ProgramFile, StringComparison.OrdinalIgnoreCase)
            && $"\"{program}\" {AppOptions.TraySwitch}" is { Length: <= Longest } command ? command : null;

    /// <summary>
    /// Writes the value where it is missing or differs, or removes it. False: Windows did not take it. A run that is not the
    /// pilot's own changes nothing and says yes. One that is not installed changes nothing either: it can't switch this on, and what
    /// it switches off the installed wayPoint removes at its next start.
    /// </summary>
    public bool Set(bool on)
    {
        if (_list is null) return true;
        if (!_installed)
        {
            if (on) _log("Start with Windows: the entry was not written, this wayPoint is not installed.");
            return !on;
        }
        if (on && _command is null)
        {
            _log("Start with Windows: the entry was not written, this program can't be started that way.");
            return false;
        }
        try
        {
            if (_list.Read() == (on ? _command : null)) return true;
            if (on) _list.Write(_command!);
            else _list.Remove();
            _log($"Start with Windows: the entry was {(on ? "written" : "removed")}.");
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException)
        {
            _log($"Start with Windows: the entry could not be {(on ? "written" : "removed")} ({e.GetType().Name}).");
            return false;
        }
    }

    /// <summary>
    /// For the updater's hooks, which have no options and no log: an uninstall, and a change of version. The next start of a
    /// wayPoint that knows the switch writes the value again; one that doesn't know <see cref="AppOptions.TraySwitch"/> would fail on it.
    /// </summary>
    public static void Leave(bool test, string? program, Func<IWindowsStartList> list) => For(new(), test, list, program, _ => { }).Set(false);
}
