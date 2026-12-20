using System.Runtime.InteropServices;

/// <summary>Runs a program on a desktop of its own that no screen shows, with this program's output. Its windows, real ones, come up there.</summary>
internal static class HiddenDesktop
{
    private const uint NoErrorWindows = 0x0001 | 0x0002, AllAccess = 0x10000000;

    /// <returns>The program's exit code; 3 when it could not be started there.</returns>
    public static int Run(string program, IEnumerable<string> args)
    {
        // Inherited: Windows shows no report window when the program crashes.
        SetErrorMode(NoErrorWindows);
        var name = $"wayPoint-test-{Environment.ProcessId}";
        // Open until this process ends, after the program has.
        if (CreateDesktop(name, null, 0, 0, AllAccess, 0) == 0) return 3;
        var start = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = name };
        var command = string.Join(' ', args.Prepend(program).Select(a => $"\"{a}\""));
        if (!CreateProcess(program, command.ToCharArray().Append('\0').ToArray(), 0, 0, true, 0, 0, null, ref start, out var process)) return 3;
        WaitForSingleObject(process.Process, uint.MaxValue);
        return GetExitCodeProcess(process.Process, out var code) ? code : 3;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size;
        public string? Reserved, Desktop, Title;
        public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, ReservedSize;
        public nint ReservedBytes, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public nint Process, Thread;
        public int ProcessId, ThreadId;
    }

    [DllImport("kernel32.dll")]
    private static extern uint SetErrorMode(uint mode);

    [DllImport("user32.dll", EntryPoint = "CreateDesktopW", CharSet = CharSet.Unicode)]
    private static extern nint CreateDesktop(string name, string? device, nint mode, int flags, uint access, nint security);

    [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode)]
    private static extern bool CreateProcess(string program, char[] command, nint security, nint threadSecurity, bool inherit, uint flags,
        nint environment, string? folder, ref StartupInfo start, out ProcessInfo process);

    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(nint handle, uint milliseconds);

    [DllImport("kernel32.dll")]
    private static extern bool GetExitCodeProcess(nint process, out int code);
}
