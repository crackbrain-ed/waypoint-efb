using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;
using WayPoint.Core.Apps;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>
/// The programs of this PC, only read: Start menu shortcuts, the uninstall list, the sim's exe.xml and what runs with
/// a window. A shortcut or key that can't be read is skipped.
/// </summary>
public sealed class WindowsAppSources : IAppSources, IAppFiles
{
    public WindowsAppSources(SimSourceKind kind)
    {
        if (kind != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may look for programs.");
    }

    public string WindowsFolder => Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    public IReadOnlyList<AppShortcut> Shortcuts()
    {
        List<AppShortcut> found = [];
        // The shell's link object wants a single-threaded apartment.
        var thread = new Thread(() =>
        {
            foreach (var folder in new[] { Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Programs })
                Read(Environment.GetFolderPath(folder), found);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        return found;
    }

    private static void Read(string folder, List<AppShortcut> found)
    {
        if (folder.Length == 0) return;
        string[] links;
        try
        {
            links = Directory.GetFiles(folder, "*.lnk",
                new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        foreach (var link in links)
        {
            object? shell = null;
            try
            {
                shell = new ShellLink();
                // Loaded only, never resolved: resolving can search the PC and ask.
                ((IPersistFile)shell).Load(link, 0);
                var target = new StringBuilder(32 * 1024);
                var arguments = new StringBuilder(32 * 1024);
                ((IShellLinkW)shell).GetPath(target, target.Capacity, 0, 0);
                ((IShellLinkW)shell).GetArguments(arguments, arguments.Capacity);
                if (target.Length > 0)
                    found.Add(new(Path.GetFileNameWithoutExtension(link), target.ToString(), arguments.ToString()));
            }
            catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException) { }
            finally
            {
                if (shell is not null) Marshal.FinalReleaseComObject(shell);
            }
        }
    }

    private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public IReadOnlyList<AppRecord> Installed()
    {
        List<AppRecord> found = [];
        foreach (var (hive, path) in new[]
        {
            (RegistryHive.CurrentUser, Uninstall), (RegistryHive.LocalMachine, Uninstall),
            (RegistryHive.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
        })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
                using var key = root.OpenSubKey(path, writable: false);
                if (key is null) continue;
                foreach (var name in key.GetSubKeyNames())
                {
                    try
                    {
                        using var entry = key.OpenSubKey(name, writable: false);
                        if (entry?.GetValue("DisplayName") is string display)
                            found.Add(new(display, entry.GetValue("DisplayIcon") as string, entry.GetValue("InstallLocation") as string, entry.GetValue("DisplayVersion") as string));
                    }
                    catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { }
                }
            }
            catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { }
        }
        return found;
    }

    public string? SimStartList()
    {
        var store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Packages", WindowsSimStart.StorePackage);
        // The Steam copy's place is assumed, not tried.
        var file = Directory.Exists(store)
            ? Path.Combine(store, "LocalCache", "exe.xml")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft Flight Simulator 2024", "exe.xml");
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > Core.Apps.SimStartList.MaxLength) throw new IOException("exe.xml is too large.");
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return Core.Apps.SimStartList.Decode(bytes);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return null; }
    }

    public IReadOnlyList<AppProcess> RunningNow()
    {
        List<AppProcess> found = [];
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id == Environment.ProcessId || process.MainWindowHandle == 0) continue;
                    using var handle = ToolProcess.Open(process.Id, out _);
                    if (!handle.IsInvalid && ToolProcess.PathOf(handle) is { } path) found.Add(new(process.ProcessName, path));
                }
                // It ended while it was read.
                catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
            }
        }
        return found;
    }

    public bool Exists(string path) => OnFixedDrive(path) && File.Exists(path);

    internal static bool OnFixedDrive(string path)
    {
        if (path.Length < 4 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] is not ('\\' or '/')) return false;
        try { return new DriveInfo(path[..3]).DriveType == DriveType.Fixed; }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { return false; }
    }

    public IReadOnlyList<string> Folders(string folder)
    {
        try { return OnFixedDrive(folder) ? Directory.GetDirectories(folder) : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private sealed class HeldFile(FileStream stream, string sha256) : IAppFile
    {
        public string Sha256 => sha256;
        public void Dispose() => stream.Dispose();
    }

    public IAppFile? Open(string path)
    {
        if (!OnFixedDrive(path)) return null;
        FileStream? stream = null;
        try
        {
            // Shared for reading only, so no one can write or replace it while it is held.
            stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return new HeldFile(stream, Convert.ToHexStringLower(SHA256.HashData(stream)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            stream?.Dispose();
            return null;
        }
    }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink;

    // The interface's methods up to the last one used, in their order.
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int length, nint found, uint flags);
        void GetIDList(out nint list);
        void SetIDList(nint list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int length);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder folder, int length);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int length);
    }
}
