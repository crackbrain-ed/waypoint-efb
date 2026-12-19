using System.Runtime.InteropServices;

namespace WayPoint.App;

public enum Confirmation { Confirmed, NotSetUp, Refused, Unavailable }

public interface IUserConfirmation
{
    Task<Confirmation> AskAsync(string message);
}

/// <summary>
/// Windows' own confirmation (Windows Hello, or the account's PIN or password) through the COM interop factory of
/// <c>UserConsentVerifier</c>, so no Windows SDK target framework is needed. It polls the operation without ever
/// blocking the caller's thread: that thread pumps the messages of the menu and of the prompt.
/// </summary>
public sealed class WindowsConfirmation(Func<IntPtr> owner) : IUserConfirmation
{
    private static readonly Guid InteropId = new("39E050C3-4E74-441A-8DC0-B81104DF949C");
    private static readonly Guid OperationId = new("FD596FFD-2318-558F-9DBE-D21DF43764A5");
    private static readonly Guid AsyncInfoId = new("00000036-0000-0000-C000-000000000046");
    private const string ClassName = "Windows.Security.Credentials.UI.UserConsentVerifier";

    // IInspectable takes three slots after IUnknown's three; .NET no longer marshals IInspectable interfaces.
    [ComImport, Guid("39E050C3-4E74-441A-8DC0-B81104DF949C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IUserConsentVerifierInterop
    {
        void Slot3();
        void Slot4();
        void Slot5();
        [PreserveSig]
        int RequestVerificationForWindowAsync(IntPtr appWindow, IntPtr message, in Guid riid, out IntPtr operation);
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetValue(IntPtr self, out int value);

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int RoGetActivationFactory(IntPtr classId, in Guid iid, out IntPtr factory);

    [DllImport("combase.dll", PreserveSig = true, CharSet = CharSet.Unicode)]
    private static extern int WindowsCreateString(string source, int length, out IntPtr hstring);

    [DllImport("combase.dll", PreserveSig = true)]
    private static extern int WindowsDeleteString(IntPtr hstring);

    private const int StatusStarted = 0, StatusCompleted = 1, StatusCanceled = 2;

    public async Task<Confirmation> AskAsync(string message)
    {
        IntPtr factory = IntPtr.Zero, operation = IntPtr.Zero, info = IntPtr.Zero, className = IntPtr.Zero, text = IntPtr.Zero;
        try
        {
            if (WindowsCreateString(ClassName, ClassName.Length, out className) < 0) return Confirmation.Unavailable;
            if (RoGetActivationFactory(className, InteropId, out factory) < 0) return Confirmation.Unavailable;
            if (WindowsCreateString(message, message.Length, out text) < 0) return Confirmation.Unavailable;
            var interop = (IUserConsentVerifierInterop)Marshal.GetTypedObjectForIUnknown(factory, typeof(IUserConsentVerifierInterop));
            if (interop.RequestVerificationForWindowAsync(owner(), text, OperationId, out operation) < 0) return Confirmation.Unavailable;
            if (Marshal.QueryInterface(operation, in AsyncInfoId, out info) < 0) return Confirmation.Unavailable;

            int status;
            do
            {
                if (Call(info, 7, out status) < 0) return Confirmation.Unavailable;
                if (status == StatusStarted) await Task.Delay(100);
            } while (status == StatusStarted);
            if (status == StatusCanceled) return Confirmation.Refused;
            if (status != StatusCompleted) return Confirmation.Unavailable;

            if (Call(operation, 8, out var result) < 0) return Confirmation.Unavailable;
            return result switch
            {
                0 => Confirmation.Confirmed,
                1 or 2 or 3 => Confirmation.NotSetUp,
                5 or 6 => Confirmation.Refused,
                _ => Confirmation.Unavailable,
            };
        }
        catch (Exception e) when (e is COMException or InvalidCastException or MarshalDirectiveException or DllNotFoundException or EntryPointNotFoundException)
        {
            return Confirmation.Unavailable;
        }
        finally
        {
            foreach (var pointer in new[] { info, operation, factory }) if (pointer != IntPtr.Zero) Marshal.Release(pointer);
            if (text != IntPtr.Zero) WindowsDeleteString(text);
            if (className != IntPtr.Zero) WindowsDeleteString(className);
        }
    }

    private static int Call(IntPtr self, int slot, out int value)
    {
        var table = Marshal.ReadIntPtr(self);
        var method = Marshal.ReadIntPtr(table, slot * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<GetValue>(method)(self, out value);
    }
}
