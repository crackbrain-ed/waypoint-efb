using System.ComponentModel;
using System.Diagnostics;
using WayPoint.Core.Apps;
using WayPoint.Core.Setup;

namespace WayPoint.App;

/// <summary>Running or not, from the process list. It touches no process.</summary>
public sealed class ProcessWatch : IProgramWatch, IAppWatch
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

    public bool? Alive(AppRun run)
    {
        using var handle = ToolProcess.Open(run.ProcessId, out var error);
        if (handle.IsInvalid) return error == ToolProcess.ErrorInvalidParameter ? false : null;
        if (ToolProcess.Ended(handle)) return false;
        return ToolProcess.MadeAt(handle) is { } made ? made == run.MadeAt : null;
    }

    public IReadOnlyDictionary<ToolId, bool?> Running(IEnumerable<ToolId> tools) =>
        tools.ToDictionary(t => t, t => Tools.ProcessName(t) is { } name ? Runs(name) : null);

    /// <summary>Whether a process of this name runs, whoever started it and wherever its file is.</summary>
    public bool? Runs(string name)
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
