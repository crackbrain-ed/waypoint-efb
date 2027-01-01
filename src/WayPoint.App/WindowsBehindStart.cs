using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WayPoint.App;

/// <summary>
/// The plain start of a program, without the shell, but its window comes up without the front, which
/// <see cref="ProcessStartInfo"/> has no word for. A program that puts itself in front still does.
/// </summary>
internal static class WindowsBehindStart
{
    private const int UsesShow = 1;
    private const short ShownNotActive = 4;

    /// <summary>The caller lets the handle go. It fails with Windows' own error, as the plain start does.</summary>
    public static (int Id, SafeProcessHandle Handle) Start(ProcessStartInfo info)
    {
        var start = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Flags = UsesShow, Show = ShownNotActive };
        var command = $"\"{info.FileName}\"{(info.Arguments.Length > 0 ? " " + info.Arguments : "")}\0";
        // The file is named by itself too: nothing in the command line can make Windows take another one.
        if (!CreateProcess(info.FileName, command.ToCharArray(), 0, 0, inherit: false, 0, 0, info.WorkingDirectory, ref start, out var made))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        CloseHandle(made.Thread);
        return (made.Id, new SafeProcessHandle(made.Process, ownsHandle: true));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, MoreSize;
        public nint More, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Made
    {
        public nint Process, Thread;
        public int Id, ThreadId;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(string program, char[] command, nint security, nint threadSecurity, bool inherit, uint flags,
        nint environment, string folder, ref StartupInfo start, out Made made);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
