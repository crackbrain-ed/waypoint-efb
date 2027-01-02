using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using System.Xml;
using Microsoft.Win32;
using WayPoint.Core.Notifications;

namespace WayPoint.App;

/// <summary>
/// Windows toast notifications through the system's own WinRT classes, called directly: no package and no SDK projection.
/// wayPoint is registered for the user under its own app id, with the name "wayPoint" and the diamond, so Windows heads
/// each notification with them; no Start menu shortcut is needed for that. A press on the notification or one of its
/// buttons comes back while wayPoint runs, as the arguments wayPoint wrote.
/// </summary>
internal sealed class WindowsToasts : IToastSender
{
    /// <summary>The app user model id the notifications are shown under.</summary>
    public const string AppId = "wayPoint.EFB";
    public const string DisplayName = "wayPoint";
    private const string ManagerClass = "Windows.UI.Notifications.ToastNotificationManager";
    private const string NotificationClass = "Windows.UI.Notifications.ToastNotification";
    private const string XmlClass = "Windows.Data.Xml.Dom.XmlDocument";

    private readonly object _gate = new();
    private readonly Dictionary<string, IntPtr> _shown = [];
    private readonly Action<string> _log;
    private readonly ActivatedHandler _handler;
    private readonly Func<IntPtr> _find;
    private readonly Func<IntPtr, Toast, IntPtr> _send;
    private readonly Func<IntPtr, int> _setting;
    private IntPtr _notifier;
    private bool _broken;

    /// <param name="pressed">Gets the arguments of what was pressed, on a thread of Windows'.</param>
    /// <param name="find">Windows' notifier; a test has its own.</param>
    /// <param name="send">Shows one through it, and gives the notification.</param>
    /// <param name="setting">Reads from it what Windows' settings say; 0 is on.</param>
    public WindowsToasts(Action<string> pressed, Action<string> log, Func<IntPtr>? find = null, Func<IntPtr, Toast, IntPtr>? send = null, Func<IntPtr, int>? setting = null)
    {
        _log = log;
        _handler = new ActivatedHandler(pressed, log);
        (_find, _send, _setting) = (find ?? Notifier, send ?? Send, setting ?? Setting);
    }

    /// <summary>Erase everything: wayPoint's own key under HKCU goes; the next start writes it anew.</summary>
    public static void Unregister(Action<string> log)
    {
        try { Registry.CurrentUser.DeleteSubKeyTree($@"Software\Classes\AppUserModelId\{AppId}", throwOnMissingSubKey: false); }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException)
        {
            log($"Reset: the notification app id could not be removed ({e.GetType().Name}).");
        }
    }

    /// <summary>Puts the name and the diamond where Windows looks for them; the picture beside the exe.</summary>
    public static void Register(string iconPath, Action<string> log)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppId}");
            key.SetValue("DisplayName", DisplayName);
            if (File.Exists(iconPath)) key.SetValue("IconUri", iconPath);
            _ = SetCurrentProcessExplicitAppUserModelID(AppId);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or SecurityException or IOException)
        {
            log($"Notifications: the app id could not be registered ({e.GetType().Name}).");
        }
    }

    /// <summary>The notification's XML: title and body, the buttons, and no sound where the pilot wants none. Every press comes back to wayPoint.</summary>
    internal static string Xml(Toast toast)
    {
        static string E(string text) => SecurityElement.Escape(Allowed(text)) ?? "";
        var actions = string.Concat(toast.Buttons.Select(b => $"<action content=\"{E(b.Label)}\" arguments=\"{E(b.Action)}\" activationType=\"foreground\"/>"));
        // A countdown is gone in seconds: it stays on the screen until then and never waits in the list.
        var scenario = toast.Kind == ToastKind.Countdown ? " scenario=\"reminder\"" : "";
        return $"<toast launch=\"{E(toast.Launch)}\" activationType=\"foreground\"{scenario}><visual><binding template=\"ToastGeneric\">"
            + $"<text>{E(toast.Title)}</text><text>{E(toast.Body)}</text></binding></visual>"
            + (actions.Length > 0 ? $"<actions>{actions}</actions>" : "")
            + (toast.Silent ? "<audio silent=\"true\"/>" : "") + "</toast>";
    }

    /// <summary>Without what XML does not allow: one such character, and Windows would not show the notification.</summary>
    private static string Allowed(string text)
    {
        var kept = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (XmlConvert.IsXmlChar(text[i])) kept.Append(text[i]);
            else if (i + 1 < text.Length && XmlConvert.IsXmlSurrogatePair(text[i + 1], text[i])) kept.Append(text[i]).Append(text[++i]);
        }
        return kept.ToString();
    }

    private static bool Refusal(Exception e) => e is COMException or InvalidCastException or ArgumentException;

    public bool Show(Toast toast)
    {
        lock (_gate)
        {
            if (_broken) return false;
            IntPtr notifier;
            try
            {
                _ = RoInitialize(1);
                notifier = _find();
            }
            catch (Exception e) when (Refusal(e))
            {
                // Once broken, it says so once and stays quiet: the bar still has everything.
                _broken = true;
                _log($"Notifications are off: Windows refused them ({e.GetType().Name} {e.HResult:X8}).");
                return false;
            }
            try
            {
                var notification = _send(notifier, toast);
                if (_shown.Remove(toast.Tag, out var old)) Marshal.Release(old);
                _shown[toast.Tag] = notification;
                return true;
            }
            // Only this one: the next may be shown.
            catch (Exception e) when (Refusal(e))
            {
                _log($"A notification was not shown: Windows refused it ({e.GetType().Name} {e.HResult:X8}).");
                return false;
            }
        }
    }

    /// <summary>Only read. A refusal here says nothing of the next notification.</summary>
    public bool? Shows()
    {
        lock (_gate)
        {
            if (_broken) return null;
            try
            {
                _ = RoInitialize(1);
                return _setting(_find()) switch { 0 => true, 1 or 2 or 3 or 4 => false, _ => null };
            }
            catch (Exception e) when (Refusal(e)) { return null; }
        }
    }

    private static int Setting(IntPtr notifier)
    {
        Check(((IToastNotifier)Marshal.GetObjectForIUnknown(notifier)).GetSetting(out var setting));
        return setting;
    }

    private IntPtr Send(IntPtr notifier, Toast toast)
    {
        var notification = Create(Xml(toast));
        try
        {
            var n = (IToastNotification)Marshal.GetObjectForIUnknown(notification);
            var handler = Marshal.GetComInterfaceForObject(_handler, typeof(ITypedEventHandler));
            try { Check(n.AddActivated(handler, out _)); }
            finally { Marshal.Release(handler); }
            Check(((IToastNotifier)Marshal.GetObjectForIUnknown(notifier)).Show(notification));
            return notification;
        }
        catch
        {
            Marshal.Release(notification);
            throw;
        }
    }

    public void Hide(string tag)
    {
        lock (_gate)
        {
            if (!_shown.Remove(tag, out var notification)) return;
            try
            {
                _ = RoInitialize(1);
                if (_notifier != IntPtr.Zero) _ = ((IToastNotifier)Marshal.GetObjectForIUnknown(_notifier)).Hide(notification);
            }
            catch (Exception e) when (e is COMException or InvalidCastException) { _log($"A notification could not be taken away ({e.HResult:X8})."); }
            finally { Marshal.Release(notification); }
        }
    }

    private IntPtr Notifier()
    {
        if (_notifier != IntPtr.Zero) return _notifier;
        var manager = Factory(ManagerClass, typeof(IToastNotificationManagerStatics).GUID);
        try
        {
            using var id = new HString(AppId);
            Check(((IToastNotificationManagerStatics)Marshal.GetObjectForIUnknown(manager)).CreateToastNotifierWithId(id.Handle, out _notifier));
            return _notifier;
        }
        finally { Marshal.Release(manager); }
    }

    private static IntPtr Create(string xml)
    {
        using var xmlClass = new HString(XmlClass);
        Check(RoActivateInstance(xmlClass.Handle, out var document));
        try
        {
            var io = (IXmlDocumentIO)Marshal.GetObjectForIUnknown(document);
            using (var text = new HString(xml)) Check(io.LoadXml(text.Handle));
            var iid = typeof(IXmlDocument).GUID;
            Check(Marshal.QueryInterface(document, in iid, out var asDocument));
            var factory = Factory(NotificationClass, typeof(IToastNotificationFactory).GUID);
            try
            {
                Check(((IToastNotificationFactory)Marshal.GetObjectForIUnknown(factory)).CreateToastNotification(asDocument, out var notification));
                return notification;
            }
            finally
            {
                Marshal.Release(factory);
                Marshal.Release(asDocument);
            }
        }
        finally { Marshal.Release(document); }
    }

    private static IntPtr Factory(string className, Guid iid)
    {
        using var name = new HString(className);
        Check(RoGetActivationFactory(name.Handle, ref iid, out var factory));
        return factory;
    }

    private static void Check(int hresult)
    {
        if (hresult < 0) Marshal.ThrowExceptionForHR(hresult);
    }

    /// <summary>What Windows calls when a notification or one of its buttons is pressed.</summary>
    [ComVisible(true)]
    [ClassInterface(ClassInterfaceType.None)]
    private sealed class ActivatedHandler(Action<string> pressed, Action<string> log) : ITypedEventHandler
    {
        public int Invoke(IntPtr sender, IntPtr args)
        {
            try
            {
                var iid = typeof(IToastActivatedEventArgs).GUID;
                if (args == IntPtr.Zero || Marshal.QueryInterface(args, in iid, out var activated) < 0) return 0;
                try
                {
                    var read = ((IToastActivatedEventArgs)Marshal.GetObjectForIUnknown(activated)).GetArguments(out var text);
                    if (read >= 0) pressed(HString.Read(text));
                    if (text != IntPtr.Zero) _ = WindowsDeleteString(text);
                }
                finally { Marshal.Release(activated); }
            }
            catch (Exception e) { log($"A notification press was lost: {e.GetType().Name}."); }
            return 0;
        }
    }

    private sealed class HString : IDisposable
    {
        public IntPtr Handle { get; }
        public HString(string text)
        {
            Check(WindowsCreateString(text, text.Length, out var handle));
            Handle = handle;
        }

        public void Dispose() => _ = WindowsDeleteString(Handle);

        public static string Read(IntPtr handle)
        {
            if (handle == IntPtr.Zero) return "";
            var buffer = WindowsGetStringRawBuffer(handle, out var length);
            return Marshal.PtrToStringUni(buffer, (int)length) ?? "";
        }
    }

    // IInspectable's three methods come first on every WinRT interface; they are declared and never called.
    [ComImport, Guid("50AC103F-D235-4598-BBEF-98FE4D1A3AD4"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToastNotificationManagerStatics
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        [PreserveSig] int CreateToastNotifier(out IntPtr notifier);
        [PreserveSig] int CreateToastNotifierWithId(IntPtr applicationId, out IntPtr notifier);
    }

    [ComImport, Guid("75927B93-03F3-41EC-91D3-6E5BAC1B38E7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToastNotifier
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        [PreserveSig] int Show(IntPtr notification);
        [PreserveSig] int Hide(IntPtr notification);
        [PreserveSig] int GetSetting(out int setting);
    }

    [ComImport, Guid("04124B20-82C6-4229-B109-FD9ED4662B53"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToastNotificationFactory
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        [PreserveSig] int CreateToastNotification(IntPtr content, out IntPtr notification);
    }

    [ComImport, Guid("997E2675-059E-4E60-8B06-1760917C8B80"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToastNotification
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        [PreserveSig] int GetContent(out IntPtr content);
        [PreserveSig] int PutExpirationTime(IntPtr value);
        [PreserveSig] int GetExpirationTime(out IntPtr value);
        [PreserveSig] int AddDismissed(IntPtr handler, out long token);
        [PreserveSig] int RemoveDismissed(long token);
        [PreserveSig] int AddActivated(IntPtr handler, out long token);
    }

    [ComImport, Guid("E3BF92F3-C197-436F-8265-0625824F8DAC"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IToastActivatedEventArgs
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        [PreserveSig] int GetArguments(out IntPtr arguments);
    }

    [ComImport, Guid("6CD0E74E-EE65-4489-9EBF-CA43E87BA637"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IXmlDocumentIO
    {
        void GetIids(); void GetRuntimeClassName(); void GetTrustLevel();
        [PreserveSig] int LoadXml(IntPtr xml);
    }

    [ComImport, Guid("F7F3A506-1E87-42D6-BCFB-B8C809FA5494"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IXmlDocument { }

    /// <summary>TypedEventHandler&lt;ToastNotification, Object&gt;.</summary>
    [ComImport, Guid("AB54DE2D-97D9-5528-B6AD-105AFE156530"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITypedEventHandler
    {
        [PreserveSig] int Invoke(IntPtr sender, IntPtr args);
    }

    [DllImport("combase.dll")] private static extern int RoInitialize(int type);
    [DllImport("combase.dll")] private static extern int RoGetActivationFactory(IntPtr activatableClassId, ref Guid iid, out IntPtr factory);
    [DllImport("combase.dll")] private static extern int RoActivateInstance(IntPtr activatableClassId, out IntPtr instance);
    [DllImport("combase.dll", CharSet = CharSet.Unicode)] private static extern int WindowsCreateString(string source, int length, out IntPtr text);
    [DllImport("combase.dll")] private static extern int WindowsDeleteString(IntPtr text);
    [DllImport("combase.dll")] private static extern IntPtr WindowsGetStringRawBuffer(IntPtr text, out uint length);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
}

/// <summary>For a test run: nothing reaches Windows; each notification is written to the log.</summary>
internal sealed class LoggedToasts(Action<string> log) : IToastSender
{
    public bool Show(Toast toast)
    {
        log(toast.Kind == ToastKind.AtcMessage ? "Notification of an ATC message." : toast.Kind == ToastKind.PilotMessage ? "Notification of another pilot's message." : $"Notification ({toast.Kind}): {toast.Title} | {toast.Body} | {string.Join(", ", toast.Buttons.Select(b => b.Label))}");
        return true;
    }
    public void Hide(string tag) => log($"Notification taken away: {tag}");
}
