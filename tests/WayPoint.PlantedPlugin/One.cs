using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Microsoft.Win32;
using WayPoint.Core.Plugins;

namespace WayPoint.Plugins.One;

// Each class does one thing a plugin must not do; the scan has to name it.

public static class CallsWindows
{
    [DllImport("kernel32.dll")]
    public static extern uint GetTickCount();
}

public static partial class CallsWindowsTheNewWay
{
    [LibraryImport("kernel32.dll")]
    public static partial uint GetTickCount();
}

public static class ReadsFile
{
    public static string Run() => File.ReadAllText("example.txt");
}

public static class LoadsAssembly
{
    public static object Run() => Assembly.Load("Example");
}

public static class LoadsFrom
{
    public static object Run() => Assembly.LoadFrom("Example.dll");
}

public static class LoadsFile
{
    public static object Run() => Assembly.LoadFile("Example.dll");
}

public static class LoadsContext
{
    public static object Run() => new AssemblyLoadContext("example");
}

public static class LoadsNative
{
    public static object Run() => NativeLibrary.Load("example.dll");
}

public static class MakesTypeOfText
{
    public static object? Run() => Activator.CreateInstance(Type.GetType("Example")!);
}

public static class CallsOutside
{
    public static object Run() => new HttpClient();
}

public static class StartsProgram
{
    public static object? Run() => Process.Start("example");
}

public static class ReadsRegistry
{
    public static object? Run() => Registry.CurrentUser.OpenSubKey("Example");
}

public static class ReadsEnvironment
{
    public static string Run() => Environment.MachineName;
}

public static class Reflects
{
    public static object Run() => typeof(string).GetMethods();
}

public static class StartsThread
{
    public static void Run() => new Thread(() => { }).Start();
}

public static class StartsTimer
{
    public static object Run() => new Timer(_ => { });
}

public static class StartsClockTimer
{
    public static object Run(TimeProvider clock) => clock.CreateTimer(_ => { }, null, TimeSpan.Zero, TimeSpan.Zero);
}

public static class RunsBeside
{
    public static Task Run() => Task.Run(() => { });
}

public static class Waits
{
    public static Task Run() => Task.Delay(1);
}

public static class UsesTheCore
{
    public static object Run() => new PluginLimits();
}

public static class ReachesPrivate
{
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "MemberwiseClone")]
    public static extern object Copy(object of);
}

public static class RunsWhenLoaded
{
    [ModuleInitializer]
    public static void Run() { }
}

public static class Writes
{
    public static void Run() => Console.WriteLine("example");
}

public sealed record Kept(string Text);

public class Base;

public sealed class MarkAttribute : Attribute;

public static class ThrowsWhereNobodyCatches
{
    public static async void Run(Task first)
    {
        await first;
        throw new InvalidOperationException();
    }
}

public static class GoesOnBeside
{
    public static Task Run(Task<int> first) => first.ContinueWith(_ => { });
}

public static class GoesOnByHand
{
    public static void Run(Task first) => first.GetAwaiter().OnCompleted(() => { });
}

public static class RunsOnCancel
{
    public static void Run(CancellationToken ct) => ct.Register(() => { });
}

public static class MakesItsOwnCancel
{
    public static object Run() => new CancellationTokenSource(1000);
}

public sealed class RunsWhenCollected
{
    ~RunsWhenCollected() { }
}

public static class TellsLater
{
    public static void Run(IProgress<int> to) => (to ?? new Progress<int>(_ => { })).Report(1);
}

public static class YieldsForEver
{
    public static async Task Run()
    {
        while (true) await Task.Yield();
    }
}

public static class YieldsByHand
{
    public static async Task Run() => await default(YieldAwaitable);
}

public static class WaitsWithLimit
{
    public static Task Run(Task<int> first) => first.WaitAsync(TimeSpan.FromSeconds(1));
}

public static class AwaitsElsewhere
{
    public static async Task Run(Task first) => await first.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
}

public static class FinishesLater
{
    public static object Run() => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
}

public static class MakesItsOwnTask
{
    public static object Run() => new Task(() => { });
}

public static class AsksManyAtOnce
{
    public static int Run(int[] all) => all.AsParallel().Sum();
}

public static class GivesOneByOne
{
    public static async IAsyncEnumerable<int> Run(Task first)
    {
        await first;
        yield return 1;
    }
}
