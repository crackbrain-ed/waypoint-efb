using System.ComponentModel;
using System.Diagnostics;
using WayPoint.Core.Apps;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>Running or not, from the process list. It touches no process.</summary>
/// <param name="processName">The name of a program's process, or null for what is no program.</param>
public sealed class ProcessWatch(Func<string, string?> processName) : IProgramWatch, IAppWatch
{
    /// <summary>A process of the file's name at the file's path. One whose path can't be read is "can't tell".</summary>
    IReadOnlyDictionary<string, bool?> IAppWatch.Running(IReadOnlyList<string> paths) => paths
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToDictionary(p => p, RunsFrom, StringComparer.OrdinalIgnoreCase);

    private static bool? RunsFrom(string path)
    {
        try
        {
            var found = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path));
            bool? runs = false;
            foreach (var process in found)
            {
                using (process)
                {
                    using var handle = ToolProcess.Open(process.Id, out var error);
                    if (handle.IsInvalid)
                    {
                        if (error != ToolProcess.ErrorInvalidParameter && runs != true) runs = null;
                    }
                    else if (ToolProcess.Ended(handle)) continue;
                    else if (ToolProcess.PathOf(handle) is not { } at) runs = runs == true ? true : null;
                    else if (ToolProcess.SamePath(at, path)) runs = true;
                }
            }
            return runs;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or ArgumentException or NotSupportedException) { return null; }
    }

    public bool AsAdministrator(string path)
    {
        try
        {
            var seen = false;
            foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
                using (process)
                {
                    using var handle = ToolProcess.Open(process.Id, out _);
                    if (handle.IsInvalid || ToolProcess.Ended(handle)) continue;
                    seen |= ToolProcess.PathOf(handle) is { } at && ToolProcess.SamePath(at, path) && ToolProcess.NeedsRights(handle) == true;
                }
            return seen;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or ArgumentException or NotSupportedException) { return false; }
    }

    public bool? Alive(AppRun run)
    {
        using var handle = ToolProcess.Open(run.ProcessId, out var error);
        if (handle.IsInvalid) return error == ToolProcess.ErrorInvalidParameter ? false : null;
        if (ToolProcess.Ended(handle)) return false;
        return ToolProcess.MadeAt(handle) is { } made ? made == run.MadeAt : null;
    }

    public IReadOnlyDictionary<string, bool?> Running(IEnumerable<string> tools) =>
        tools.ToDictionary(t => t, t => processName(t) is { } name ? Runs(name) : null);

    /// <summary>When the program was started; null when it does not run, runs twice or can't be read.</summary>
    public DateTimeOffset? StartedAt(string tool)
    {
        if (processName(tool) is not { } name) return null;
        try
        {
            var found = Process.GetProcessesByName(name);
            try
            {
                if (found is not [var only]) return null;
                using var handle = ToolProcess.Open(only.Id, out _);
                return !handle.IsInvalid && ToolProcess.MadeAt(handle) is { } made ? DateTimeOffset.FromFileTime(made).ToUniversalTime() : null;
            }
            finally { foreach (var process in found) process.Dispose(); }
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or ArgumentOutOfRangeException) { return null; }
    }

    /// <summary>Whether a process of this name runs, whoever started it and wherever its file is.</summary>
    public static bool? Runs(string name)
    {
        try
        {
            var found = Process.GetProcessesByName(name);
            foreach (var process in found) process.Dispose();
            return found.Length > 0;
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { return null; }
    }
}
