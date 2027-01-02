using System.Runtime.InteropServices;

/// <summary>
/// Bare windows off the screen, each named by what it is like, which Windows itself closes when they are asked to. Each line
/// on the input is answered with the windows that are left.
/// </summary>
internal static class Planted
{
    private const uint Popup = 0x8000_0000, Framed = 0x00CF_0000, ToolWindow = 0x80;
    private const int ShownQuietly = 4, MinimisedQuietly = 7;
    private const string Plain = "wayPoint test plain", EmptyOfWindows = "Internet Explorer_Hidden";

    private static readonly nint Self = NativeLibrary.GetMainProgramHandle();

    static Planted()
    {
        var closes = NativeLibrary.GetExport(NativeLibrary.Load("user32.dll"), "DefWindowProcW");
        foreach (var name in new[] { Plain, EmptyOfWindows, EmptyOfWindows + "2" })
        {
            var kind = new WindowClass { Procedure = closes, Instance = Self, Name = name };
            if (RegisterClass(ref kind) == 0) throw new InvalidOperationException(name);
        }
    }

    public static void Run(string[] names)
    {
        var open = names.Select(name => (Name: name, Window: Show(name))).ToList();
        using var here = new Control();
        _ = here.Handle;
        void Left() => Say(string.Join(' ', open.Where(w => IsWindow(w.Window)).Select(w => $"{w.Name}:{w.Window}")));
        new Thread(() =>
        {
            // Posted, so it comes after every close that was posted before it.
            while (Console.In.ReadLine() is not null) here.BeginInvoke(Left);
        }) { IsBackground = true }.Start();
        here.BeginInvoke(() => Say("ready"));
        Application.Run(new ApplicationContext());
    }

    public static nint Show(string name)
    {
        (string Kind, string Title, uint Style, int Width, int Height) like = name switch
        {
            "hidden" or "titled" or "minimised" or "tool" or "owned" => (Plain, "Example", Framed, 200, 100),
            "untitled" => (Plain, "", Framed, 200, 100),
            "frameless" => (Plain, "Example", Popup, 200, 100),
            "alike" => (EmptyOfWindows + "2", "", Popup, 200, 100),
            "empty" or "question" => (EmptyOfWindows, "", Popup, 200, 100),
            "flat" => (Plain, "Example", Popup, 200, 0),
            "thin" => (Plain, "Example", Popup, 0, 100),
            _ => throw new ArgumentException(name),
        };
        var window = CreateWindow(name == "tool" ? ToolWindow : 0, like.Kind, like.Title, like.Style, -20000, -20000, like.Width, like.Height,
            name == "owned" ? Show("hidden") : 0, 0, Self, 0);
        if (window == 0) throw new InvalidOperationException(name);
        // As a window under an open question is.
        if (name == "question") EnableWindow(window, false);
        if (name != "hidden") ShowWindow(window, name is "minimised" or "frameless" ? MinimisedQuietly : ShownQuietly);
        return window;
    }

    private static void Say(string line)
    {
        Console.Out.WriteLine(line);
        Console.Out.Flush();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass
    {
        public uint Style;
        public nint Procedure;
        public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background;
        public string? Menu;
        public string Name;
    }

    [DllImport("user32.dll", EntryPoint = "RegisterClassW", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClass(ref WindowClass kind);

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindow(uint more, string kind, string title, uint style, int x, int y, int width, int height, nint owner, nint menu, nint instance, nint with);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint window, int command);

    [DllImport("user32.dll")]
    private static extern bool EnableWindow(nint window, bool on);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(nint window);
}
