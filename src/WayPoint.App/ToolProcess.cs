using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WayPoint.App;

/// <summary>
/// The checks on a tool's process and its windows, shared by what asks tools to close and what reads the tracker. Nothing
/// here changes anything.
/// </summary>
internal static class ToolProcess
{
    private const uint QueryLimited = 0x1000, Synchronize = 0x0010_0000, TokenQuery = 0x0008;
    private const uint Owner = 4;
    /// <summary>Windows' web view keeps a visible, empty window of this class in the programs that use it.</summary>
    private const string EmptyOfWindows = "Internet Explorer_Hidden";
    private const int TokenElevation = 20, TokenIntegrityLevel = 25;
    public const int ErrorInvalidParameter = 87;

    /// <summary>Held, the handle keeps the process id from passing to another program.</summary>
    /// <param name="error">Windows' reason when the handle is invalid.</param>
    public static SafeProcessHandle Open(int id, out int error)
    {
        var handle = OpenProcess(QueryLimited | Synchronize, false, id);
        error = handle.IsInvalid ? Marshal.GetLastWin32Error() : 0;
        return handle;
    }

    public static bool Ended(SafeProcessHandle handle) => WaitForSingleObject(handle, 0) == 0;

    public static string? PathOf(SafeProcessHandle handle) => ImageOf(handle, 0);

    /// <summary>The same file by Windows' own device name, which no drive letter of one sign-in can turn elsewhere.</summary>
    public static string? DevicePathOf(SafeProcessHandle handle) => ImageOf(handle, 1);

    private static string? ImageOf(SafeProcessHandle handle, uint flags)
    {
        var text = new StringBuilder(32 * 1024);
        var size = text.Capacity;
        return QueryFullProcessImageName(handle, flags, text, ref size) ? text.ToString() : null;
    }

    public static bool SamePath(string one, string other) =>
        string.Equals(Path.GetFullPath(one), Path.GetFullPath(other), StringComparison.OrdinalIgnoreCase);

    /// <summary>When the process was made, or null. With the window it tells one run of a program from the next.</summary>
    public static long? MadeAt(SafeProcessHandle handle) => GetProcessTimes(handle, out var made, out _, out _, out _) ? made : null;

    public static int ProcessOf(nint window) => GetWindowThreadProcessId(window, out var id) == 0 ? 0 : id;

    public static bool Minimised(nint window) => IsIconic(window);

    /// <summary>
    /// The top-level windows of the process's own threads that the pilot can see, minimised ones too, and whether it is asking
    /// something, judged over every visible one, the empty ones too: closing a disabled window, a window over a disabled one or
    /// a standard dialog would be an answer. A thread that ended frees its id for another program's, so each window's own
    /// process is checked.
    /// </summary>
    public static (IReadOnlyList<nint> Windows, bool Asking, IReadOnlyList<nint> Visible) Windows(Process process, Func<nint, int> processOf)
    {
        List<nint> found = [], visible = [];
        var asking = false;
        bool Take(nint window, nint _)
        {
            if (!IsWindowVisible(window) || processOf(window) != process.Id) return true;
            visible.Add(window);
            var owner = GetWindow(window, Owner);
            var kind = new StringBuilder(64);
            _ = GetClassName(window, kind, kind.Capacity);
            asking |= !IsWindowEnabled(window) || (owner != 0 && !IsWindowEnabled(owner)) || kind.ToString() == "#32770";
            if (CanBeSeen(window, kind.ToString())) found.Add(window);
            return true;
        }
        try
        {
            foreach (ProcessThread thread in process.Threads) EnumThreadWindows(thread.Id, Take, 0);
        }
        // The process ended while its threads were read: the wait sees it.
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }
        return (found, asking, visible);
    }

    // The same rule stands in close-helper.c. A minimised window has the size of its title bar.
    private static bool CanBeSeen(nint window, string kind) => !string.Equals(kind, EmptyOfWindows, StringComparison.OrdinalIgnoreCase)
        && GetWindowRect(window, out var at) && at.Right > at.Left && at.Bottom > at.Top;

    /// <summary>Whether the process runs above wayPoint's own level, as an administrator's does; null when unreadable.</summary>
    public static bool? Higher(SafeProcessHandle handle)
    {
        using var own = Process.GetCurrentProcess();
        return Level(handle) is { } theirs && Level(own.SafeHandle) is { } ours ? theirs > ours : null;
    }

    /// <summary>
    /// Whether Windows must be asked before this process can be closed: it runs as administrator and wayPoint does not. Null
    /// when Windows doesn't say. It only reads.
    /// </summary>
    public static bool? NeedsRights(SafeProcessHandle handle)
    {
        using var own = Process.GetCurrentProcess();
        return NeedsRights(Elevated(handle), Elevated(own.SafeHandle));
    }

    internal static bool? NeedsRights(bool? theirs, bool? ours) => theirs == false || ours == true ? false : theirs & !ours;

    private static bool? Elevated(SafeProcessHandle process)
    {
        if (process.IsInvalid || !OpenProcessToken(process, TokenQuery, out var token)) return null;
        using (token) return GetTokenInformation(token, TokenElevation, out var elevated, sizeof(int), out _) ? elevated != 0 : null;
    }

    private static uint? Level(SafeProcessHandle process)
    {
        if (!OpenProcessToken(process, TokenQuery, out var token)) return null;
        using (token)
        {
            _ = GetTokenInformation(token, TokenIntegrityLevel, 0, 0, out var size);
            if (size == 0) return null;
            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (!GetTokenInformation(token, TokenIntegrityLevel, buffer, size, out _)) return null;
                var sid = Marshal.ReadIntPtr(buffer);
                var count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
                return (uint)Marshal.ReadInt32(GetSidSubAuthority(sid, (uint)count - 1));
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }

    private delegate bool EachWindow(nint window, nint state);

    [StructLayout(LayoutKind.Sequential)]
    private struct Edges
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);

    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder name, ref int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetProcessTimes(SafeProcessHandle process, out long made, out long ended, out long kernel, out long user);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(SafeAccessTokenHandle token, int what, nint into, uint length, out uint needed);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(SafeAccessTokenHandle token, int what, out int into, uint length, out uint needed);

    [DllImport("advapi32.dll")]
    private static extern nint GetSidSubAuthorityCount(nint sid);

    [DllImport("advapi32.dll")]
    private static extern nint GetSidSubAuthority(nint sid, uint index);

    [DllImport("user32.dll")]
    private static extern int GetWindowThreadProcessId(nint window, out int process);

    [DllImport("user32.dll")]
    private static extern bool EnumThreadWindows(int thread, EachWindow each, nint state);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(nint window);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out Edges at);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint relation);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder name, int count);
}
