using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using WayPoint.Core.Sim;
using WayPoint.Core.Starting;

namespace WayPoint.App;

/// <summary>Starts MSFS 2024, the way the copy on this PC is started.</summary>
public interface ISimStart
{
    StartResult Start();
}

/// <summary>The calls a test stands in for.</summary>
/// <param name="Open">Hands a protocol address to Windows.</param>
/// <param name="AppIds">The application ids of the installed package of a family.</param>
/// <param name="Activate">Starts an application by its id, with no arguments.</param>
internal sealed record SimCalls(Func<SimCopy> Copy, Action<string> Open, Func<string, IReadOnlyList<string>> AppIds, Action<string> Activate);

/// <summary>
/// The Steam copy is opened by its fixed address, the one case where Windows' shell is used; the Store copy by the
/// installed package's own application id. Nothing from outside the program reaches either call.
/// </summary>
public sealed class WindowsSimStart : ISimStart
{
    internal const string SteamAddress = "steam://rungameid/2537590";
    public const string StorePackage = "Microsoft.Limitless_8wekyb3d8bbwe";

    /// <summary>Where that copy keeps its own <c>UserCfg.opt</c>; null without a copy. The Steam copy's place is assumed, not tried.</summary>
    internal static string? UserConfig(SimCopy copy) => copy switch
    {
        SimCopy.Store => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", StorePackage, "LocalCache", "UserCfg.opt"),
        SimCopy.Steam => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft Flight Simulator 2024", "UserCfg.opt"),
        _ => null,
    };

    private readonly SimCalls _calls;

    public WindowsSimStart(SimSourceKind kind) : this(kind, null) { }

    internal WindowsSimStart(SimSourceKind kind, SimCalls? calls)
    {
        if (kind != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may start the sim.");
        _calls = calls ?? new(WindowsProgramDetector.Sim, Open, ApplicationIds, Activate);
    }

    public StartResult Start()
    {
        try
        {
            switch (_calls.Copy())
            {
                case SimCopy.Steam:
                    _calls.Open(SteamAddress);
                    return StartResult.Started;
                case SimCopy.Store:
                    // With none, several or a foreign one, which to start can't be told.
                    if (_calls.AppIds(StorePackage) is not [{ } id] || !id.StartsWith(StorePackage + "!", StringComparison.OrdinalIgnoreCase))
                        return StartResult.NoFile;
                    _calls.Activate(id);
                    return StartResult.Started;
                default:
                    return StartResult.NoFile;
            }
        }
        catch (Exception e) when (e is Win32Exception or COMException or InvalidOperationException or InvalidCastException)
        {
            return StartResult.Refused;
        }
    }

    private static void Open(string address) => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose();

    private const int InsufficientBuffer = 122;

    /// <summary>The folder of the one installed package of a family, or null. Only asked.</summary>
    internal static string? PackageFolder(string family)
    {
        if (PackageName(family) is not { } package) return null;
        uint length = 0;
        if (GetPackagePathByFullName(package, ref length, 0) != InsufficientBuffer) return null;
        var buffer = Marshal.AllocHGlobal(checked((int)length * sizeof(char)));
        try { return GetPackagePathByFullName(package, ref length, buffer) == 0 ? Marshal.PtrToStringUni(buffer) : null; }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static IReadOnlyList<string> ApplicationIds(string family) => PackageName(family) is { } package ? IdsOf(package) : [];

    private static string? PackageName(string family)
    {
        uint count = 0, length = 0;
        if (GetPackagesByPackageFamily(family, ref count, null, ref length, 0) != InsufficientBuffer) return null;
        var names = new nint[count];
        var buffer = Marshal.AllocHGlobal(checked((int)length * sizeof(char)));
        try
        {
            if (GetPackagesByPackageFamily(family, ref count, names, ref length, buffer) != 0 || count != 1) return null;
            return Marshal.PtrToStringUni(names[0]);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static IReadOnlyList<string> IdsOf(string package)
    {
        if (OpenPackageInfoByFullName(package, 0, out var info) != 0) return [];
        try
        {
            uint length = 0;
            if (GetPackageApplicationIds(info, ref length, 0, out var count) != InsufficientBuffer) return [];
            var buffer = Marshal.AllocHGlobal(checked((int)length));
            try
            {
                if (GetPackageApplicationIds(info, ref length, buffer, out count) != 0) return [];
                return Enumerable.Range(0, checked((int)count))
                    .Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, i * nint.Size))!).ToList();
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        finally { _ = ClosePackageInfo(info); }
    }

    private static void Activate(string id)
    {
        var manager = (IApplicationActivationManager)new ActivationManager();
        Marshal.ThrowExceptionForHR(manager.ActivateApplication(id, null, 0, out _));
    }

    [ComImport, Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C")]
    private class ActivationManager;

    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        // The first of the interface's methods; the others are not used.
        [PreserveSig]
        int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.LPWStr)] string? arguments,
            int options, out uint process);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackagesByPackageFamily(string family, ref uint count, nint[]? names, ref uint length, nint buffer);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetPackagePathByFullName(string package, ref uint length, nint path);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int OpenPackageInfoByFullName(string package, uint reserved, out nint info);

    [DllImport("kernel32.dll")]
    private static extern int GetPackageApplicationIds(nint info, ref uint length, nint buffer, out uint count);

    [DllImport("kernel32.dll")]
    private static extern int ClosePackageInfo(nint info);
}
