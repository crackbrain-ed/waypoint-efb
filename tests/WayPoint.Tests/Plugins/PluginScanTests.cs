using System.Runtime.Loader;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WayPoint.App;
using WayPoint.Core.Plugins;
using WayPoint.Plugins;

namespace WayPoint.Tests.Plugins;

/// <summary>
/// What the built files may hold. Nothing here is loaded: each file is read. WayPoint.Plugins.Planted.dll holds one of
/// everything that is not allowed, so each scan is seen to find it.
/// </summary>
public sealed class PluginScanTests
{
    private const string PlantedName = "WayPoint.Plugins.Planted.dll";

    private static readonly Lazy<BuiltFile> Planted = new(() => Built(PlantedName));
    private static readonly Lazy<BuiltFile> Real = new(() => Built("WayPoint.Plugins.dll"));

    private static BuiltFile Built(string name) => new(Path.Combine(AppContext.BaseDirectory, name));

    internal static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        return root!.FullName;
    }

    private static bool OwnFile(string path) => !Regex.IsMatch(path, @"[\\/](obj|bin|node_modules|dist)[\\/]");

    private static IEnumerable<string> Sources(string under) =>
        Directory.EnumerateFiles(Path.Combine(Root(), under), "*.cs", SearchOption.AllDirectories).Where(OwnFile);

    // X1: no code comes in while wayPoint runs.

    private static bool Loads(Use use) => use switch
    {
        { Namespace: "System.Runtime.Loader" } => true,
        { Type: "System.Reflection.Assembly" or "System.AppDomain", Member: { } m } => m.Contains("Load") || m is "GetType" or "GetTypes" || m.StartsWith("CreateInstance") || m.StartsWith("ExecuteAssembly"),
        { Type: "System.Reflection.Module", Member: "GetType" or "GetTypes" } => true,
        { Type: "System.Runtime.InteropServices.NativeLibrary" } => true,
        { Type: "System.Type", Member: "GetType" or "GetTypeFromProgID" or "GetTypeFromCLSID" } => true,
        { Type: "System.Activator" } => true,
        { Namespace: "System.Reflection.Emit" } => true,
        _ => false,
    };

    /// <summary>
    /// Windows gives out its firewall's rules only through an object it makes from its own fixed name. No text from outside
    /// has a part in it, and the look is read only.
    /// </summary>
    private static readonly string[] Firewall =
        ["WayPoint.App.WindowsFirewallCheck uses System.Activator.CreateInstance", "WayPoint.App.WindowsFirewallCheck uses System.Type.GetTypeFromProgID"];

    [Fact]
    public void The_program_loads_no_code_while_it_runs()
    {
        Assert.Equal(Firewall, new[] { "WayPoint.App.dll", "WayPoint.Core.dll", "WayPoint.Plugins.dll" }
            .SelectMany(f => Built(f).Uses).Where(Loads).Select(u => u.ToString()).Order(StringComparer.Ordinal));
        Assert.Equal(
            ["LoadsAssembly", "LoadsContext", "LoadsFile", "LoadsFrom", "LoadsNative", "MakesTypeOfText"],
            Planted.Value.Uses.Where(Loads).Select(u => u.From.Split('.')[^1]).Distinct().Order(StringComparer.Ordinal));
    }

    private static readonly Regex LoadsInText = new(
        @"AssemblyLoadContext|Assembly\s*\.\s*(Unsafe)?Load|\bLoadFrom\b|\bLoadFile\b|NativeLibrary|Activator\s*\.|\bType\s*\.\s*GetType|GetTypeFrom(ProgID|CLSID)|Reflection\.Emit|AppDomain[\w.]*\.(Load|CreateInstance|ExecuteAssembly)");

    [Fact]
    public void No_source_loads_code_either()
    {
        Assert.Equal(["WindowsFirewallCheck.cs"], Sources("src").Where(f => LoadsInText.IsMatch(File.ReadAllText(f))).Select(f => Path.GetFileName(f)!));
        // The firewall's name is a fixed one.
        var firewall = File.ReadAllText(Sources("src").Single(f => Path.GetFileName(f) == "WindowsFirewallCheck.cs"));
        Assert.Equal(2, LoadsInText.Count(firewall));
        Assert.Contains("Type.GetTypeFromProgID(\"HNetCfg.FwPolicy2\")", firewall);
        // Each planted way is found by its text too.
        var planted = File.ReadAllText(Path.Combine(Root(), "tests", "WayPoint.PlantedPlugin", "One.cs")).Split("public static class ");
        Assert.Equal(["LoadsAssembly", "LoadsFrom", "LoadsFile", "LoadsContext", "LoadsNative", "MakesTypeOfText"],
            planted.Where(c => LoadsInText.IsMatch(c)).Select(c => c.Split('\n')[0].Trim()));
    }

    // X2: the program's folder holds what it was built with, and a file put there is nothing to it.

    private static readonly string[] Shipped =
    [
        "WayPoint.App.deps.json", "WayPoint.App.dll", "WayPoint.App.exe", "WayPoint.App.pdb", "WayPoint.App.runtimeconfig.json",
        "WayPoint.CloseHelper.exe",
        "WayPoint.Core.dll", "WayPoint.Core.pdb", "WayPoint.Plugins.dll", "WayPoint.Plugins.pdb", "wayPoint.png",
    ];

    private static IEnumerable<string> OwnIn(string folder) => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
        .Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).Where(f => Path.GetFileName(f).StartsWith("waypoint", StringComparison.OrdinalIgnoreCase)
            && !f.StartsWith("wwwroot/", StringComparison.Ordinal)).Order(StringComparer.OrdinalIgnoreCase);

    /// <summary>The packages for the sim's tablet, by the list wayPoint has compiled in: files the sim reads, and no program.</summary>
    private static IEnumerable<string> ForTheTablet()
    {
        using var list = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "tablet", "package-files.json")));
        return list.RootElement.GetProperty("packages").EnumerateArray()
            .SelectMany(p => p.GetProperty("files").EnumerateArray().Select(f => $"tablet-package/{p.GetProperty("folder").GetString()}/{f.GetString()}"))
            .Where(f => Path.GetFileName(f).StartsWith("waypoint", StringComparison.OrdinalIgnoreCase)).ToList();
    }

    [Fact]
    public void The_build_holds_exactly_wayPoint_s_own_files()
    {
        var plugin = BuildOutputTests.PluginBuilt() ? new[] { "vpilot-plugin/WayPoint.VPilotPlugin.dll" } : [];
        Assert.Equal(Shipped.Concat(plugin).Concat(ForTheTablet()).Order(StringComparer.OrdinalIgnoreCase), OwnIn(BuildOutputTests.AppFolder()));
        // The tests' own folder has a file named like a plugin, and it is seen.
        Assert.Contains(PlantedName, OwnIn(AppContext.BaseDirectory));
    }

    /// <summary>The libraries of a build that its own list, WayPoint.App.deps.json, does not name.</summary>
    private static IEnumerable<string> Unlisted(IEnumerable<string> libraries, string deps)
    {
        using var list = JsonDocument.Parse(deps);
        var named = list.RootElement.GetProperty("targets").EnumerateObject().SelectMany(t => t.Value.EnumerateObject()).SelectMany(l => l.Value.EnumerateObject())
            .Where(k => k.Name is "runtime" or "native" or "runtimeTargets").SelectMany(k => k.Value.EnumerateObject()).Select(f => f.Name).ToList();
        // Beside the program a library stands by its bare name; a native one by its whole path too. Two the project copies itself.
        return libraries.Except(named.Select(f => f.Split('/')[^1]).Concat(named).Concat(["SimConnect.dll", "vpilot-plugin/WayPoint.VPilotPlugin.dll"]), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Every_library_in_the_build_is_one_the_build_lists()
    {
        var folder = BuildOutputTests.AppFolder();
        var libraries = Directory.EnumerateFiles(folder, "*.dll", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).ToList();
        var deps = File.ReadAllText(Path.Combine(folder, "WayPoint.App.deps.json"));
        Assert.Contains("WayPoint.Plugins.dll", libraries);
        Assert.Empty(Unlisted(libraries, deps));
        Assert.Equal(["Example.dll", "plugins/WayPoint.Plugins.dll"], Unlisted([.. libraries, "Example.dll", "plugins/WayPoint.Plugins.dll"], deps));
    }

    [Fact]
    public async Task A_file_named_like_a_plugin_beside_the_program_is_not_loaded()
    {
        var planted = Path.Combine(AppContext.BaseDirectory, PlantedName);
        Assert.True(File.Exists(planted));
        static bool Loaded() => AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == Path.GetFileNameWithoutExtension(PlantedName));
        await using var host = await Host.Start(new QuietSource());
        Assert.Equal(PluginRoutesTests.BuiltInIds, PluginRoutesTests.Ids(await host.Http.GetStringAsync("/api/plugins")));
        // The program's own parts were made and its list of plugins was read, with the file beside it.
        Assert.Contains(AppDomain.CurrentDomain.GetAssemblies(), a => a.GetName().Name == "WayPoint.Plugins");
        Assert.False(Loaded());

        // Had it been loaded, it would have been seen.
        var apart = new AssemblyLoadContext("the test's own", isCollectible: true);
        apart.LoadFromStream(new MemoryStream(File.ReadAllBytes(planted)));
        Assert.True(Loaded());
        apart.Unload();
    }

    // X3: a plugin calls nothing of Windows itself.

    [Fact]
    public void The_plugins_make_no_native_call()
    {
        Assert.Empty(Real.Value.NativeCalls);
        Assert.Contains("WayPoint.Plugins.One.CallsWindows.GetTickCount", Planted.Value.NativeCalls);
        Assert.Contains(Planted.Value.NativeCalls, c => c.StartsWith("WayPoint.Plugins.One.CallsWindowsTheNewWay."));
    }

    // X7: what a plugin may use at all. A new name here is a decision, not a repair of the test.

    private static readonly string[] Allowed =
    [
        "WayPoint.Core.Plugins.Contracts", "System", "System.Collections", "System.Collections.Generic", "System.Collections.Immutable",
        "System.Diagnostics.CodeAnalysis", "System.Globalization", "System.Linq", "System.Runtime.CompilerServices", "System.Text", "System.Text.Json",
        "System.Text.Json.Nodes", "System.Text.Json.Serialization", "System.Text.RegularExpressions",
    ];

    /// <summary>Of a namespace that is not allowed as a whole.</summary>
    private static readonly string[] AllowedTypes =
    [
        "System.CodeDom.Compiler.GeneratedCodeAttribute", "System.Threading.CancellationToken", "System.Threading.Interlocked", "System.Threading.Lock",
        "System.Threading.Monitor", "System.Threading.Tasks.Task", "System.Threading.Tasks.TaskCanceledException", "System.Threading.Tasks.ValueTask",
        "System.Threading.Volatile", "System.Reflection.DefaultMemberAttribute", "System.Runtime.Versioning.TargetFrameworkAttribute",
        "System.Runtime.InteropServices.CollectionsMarshal", "System.Runtime.InteropServices.InAttribute",
    ];

    /// <summary>Of an allowed namespace, but a way to the PC, to another's code or to work of its own beside the calls.</summary>
    private static readonly string[] Refused =
    [
        "System.Activator", "System.AppContext", "System.AppDomain", "System.Console", "System.Environment", "System.GC", "System.RuntimeMethodHandle",
        // An exception in an async void ends the program: no guard sees it.
        "System.Runtime.CompilerServices.AsyncVoidMethodBuilder", "System.Runtime.CompilerServices.ModuleInitializerAttribute", "System.Runtime.CompilerServices.Unsafe",
        "System.Runtime.CompilerServices.UnsafeAccessorAttribute", "System.Runtime.CompilerServices.UnsafeAccessorTypeAttribute",
        "System.Runtime.CompilerServices.YieldAwaitable",
        // They post to the thread pool.
        "System.Progress", "System.Linq.ParallelEnumerable", "System.Linq.ParallelQuery",
        // It makes code of an expression.
        "System.Linq.Queryable",
    ];

    private static readonly string[] RefusedMembers =
    [
        "System.IntPtr.calli", "System.Delegate.CreateDelegate", "System.Delegate.DynamicInvoke", "System.Delegate.get_Method",
        "System.TimeProvider.CreateTimer", "System.Object.Finalize",
        // What is put off to run later runs outside the guarded call. A plugin hands its token on and awaits.
        "System.Threading.CancellationToken.Register", "System.Threading.CancellationToken.UnsafeRegister",
        "System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject", "System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor",
    ];

    /// <summary>
    /// What async and await need, and what joins or answers. Every other member of a task is refused: those that start, wait,
    /// yield, set a time or go on later run a plugin's code on a thread of their own, beside the guarded call.
    /// </summary>
    private static readonly string[] MembersOfTask =
    [
        "AsTask", "ConfigureAwait", "FromCanceled", "FromException", "FromResult", "GetAwaiter", "WhenAll", "WhenAny", "get_CompletedTask", "get_IsCanceled",
        "get_IsCompleted", "get_IsCompletedSuccessfully", "get_IsFaulted", "get_Result",
    ];

    /// <summary>Two types are compared and named; nothing else is asked of one.</summary>
    private static readonly string[] MembersOfType = ["GetTypeFromHandle", "get_Name", "op_Equality", "op_Inequality"];

    /// <summary>Code the compiler writes for a pattern and for a list: no plugin can put its own there, as the sources' namespaces are held to their folders.</summary>
    private static bool Generated(string type) => type.StartsWith('<') || type.StartsWith("System.Text.RegularExpressions.Generated.");

    private static bool Plain(Use use)
    {
        if (use.Own || Generated(use.From)) return true;
        if (use.Member is "OnCompleted" or "UnsafeOnCompleted") return false;
        if (use.Type.Split('`')[0] is "System.Threading.Tasks.Task" or "System.Threading.Tasks.ValueTask" && use.Member is { } did
            && !MembersOfTask.Contains(did) && !(did == ".ctor" && use.Name.StartsWith("ValueTask"))) return false;
        if (use.Type == "System.Type" && use.Member is { } asked) return MembersOfType.Contains(asked);
        // What the compiler says of the file itself, and how a debugger shows a type.
        if (use.Namespace == "System.Reflection" && use.Name.StartsWith("Assembly") && use.Name.EndsWith("Attribute")) return true;
        if (use.Namespace == "System.Diagnostics" && use.Name.StartsWith("Debugg") && use.Name != "Debugger") return true;
        return !Refused.Contains(use.Type.Split('`')[0]) && !RefusedMembers.Contains($"{use.Type.Split('`')[0]}.{use.Member}")
            && (Allowed.Contains(use.Namespace) || AllowedTypes.Contains(use.Type.Split('`')[0]));
    }

    [Fact]
    public void The_plugins_use_only_what_they_are_allowed()
    {
        Assert.DoesNotContain(Real.Value.Uses, u => !Plain(u));
        Assert.DoesNotContain(Real.Value.Types, t => !Generated(t.Name) && !Generated($"{t.Namespace}.{t.Name}") && t.Namespace.Split('.') is not ["WayPoint", "Plugins", ..]);

        var found = Planted.Value.Uses.Where(u => !Plain(u)).ToList();
        string[] wrong =
        [
            "AsksManyAtOnce", "AwaitsElsewhere", "CallsOutside", "FinishesLater", "GivesOneByOne", "GoesOnBeside", "GoesOnByHand", "LoadsAssembly", "LoadsContext", "LoadsFile", "LoadsFrom", "LoadsNative", "MakesItsOwnCancel", "MakesItsOwnTask", "MakesTypeOfText", "ReachesPrivate", "ReadsEnvironment",
            "ReadsFile", "ReadsRegistry", "Reflects", "RunsBeside", "RunsOnCancel", "RunsWhenCollected", "RunsWhenLoaded", "StartsClockTimer", "StartsProgram", "StartsThread", "StartsTimer",
            "TellsLater", "ThrowsWhereNobodyCatches", "UsesTheCore", "Waits", "WaitsWithLimit", "Writes", "YieldsByHand", "YieldsForEver",
        ];
        Assert.Empty(wrong.Except(found.Select(u => u.From.Split('.')[^1])));
        // An honest plugin of records, lists, JSON, patterns and waits is let through.
        Assert.Contains(Planted.Value.Types, t => t is ("WayPoint.Plugins.Fine", "FinePlugin"));
        Assert.DoesNotContain(found, u => u.From.StartsWith("WayPoint.Plugins.Fine"));
    }

    [Fact]
    public void The_plugins_project_refers_to_the_core_and_the_runtime_only()
    {
        static bool Right(string library) => library == "WayPoint.Core" || library == "System" || library.StartsWith("System.");
        Assert.DoesNotContain(Real.Value.References, r => !Right(r));
        Assert.Contains("Microsoft.Win32.Registry", Planted.Value.References.Where(r => !Right(r)));
        static bool Unsafe(BuiltFile file) => file.Uses.Any(u => u.Type == "System.Security.UnverifiableCodeAttribute");
        Assert.False(Unsafe(Real.Value));
        Assert.True(Unsafe(Planted.Value));

        // The project too: a library that nothing uses yet leaves no trace in the built file.
        static IEnumerable<string> Asks(string file) => XDocument.Load(Path.Combine(Root(), file)).Descendants()
            .Where(e => e.Name.LocalName is "ProjectReference" or "PackageReference" or "Reference" or "FrameworkReference" or "Import" or "AllowUnsafeBlocks")
            .Select(e => $"{e.Name.LocalName} {Path.GetFileName(((string?)e.Attribute("Include"))?.Replace('\\', '/') ?? "")}".Trim());
        Assert.Equal(["ProjectReference WayPoint.Core.csproj"], Asks("src/WayPoint.Plugins/WayPoint.Plugins.csproj"));
        Assert.Empty(Asks("Directory.Build.props"));
        Assert.Contains("AllowUnsafeBlocks", Asks("tests/WayPoint.PlantedPlugin/WayPoint.PlantedPlugin.csproj"));
    }

    // X37 and X7: one folder is one plugin.

    private static string? FolderOf(string type) => type.Split('.') is ["WayPoint", "Plugins", var folder, _, ..] ? folder : null;

    /// <summary>A plugin's folder uses its own types only: neither another's nor the list that holds them all.</summary>
    private static IEnumerable<Use> Across(BuiltFile file) =>
        file.Uses.Where(u => u.Own && !Generated(u.Type) && FolderOf(u.From) is { } folder && FolderOf(u.Type) != folder);

    [Fact]
    public void No_plugin_uses_the_folder_of_another()
    {
        Assert.Empty(Across(Real.Value));
        Assert.Equal(["Bound`1", "Calls", "Holds", "Inherits", "Marked", "Names", "Takes"],
            Across(Planted.Value).Select(u => u.From.Split('.')[^1]).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Each_source_of_the_plugins_is_in_the_namespace_of_its_folder()
    {
        static bool Right(string folder, string text) => Regex.Matches(text, @"(?m)^\s*namespace\s+([\w.]+)").Select(m => m.Groups[1].Value).ToList() is [var one]
            && (folder.Length == 0 ? one == "WayPoint.Plugins" : one == $"WayPoint.Plugins.{folder}" || one.StartsWith($"WayPoint.Plugins.{folder}."));
        var plugins = Path.Combine(Root(), "src", "WayPoint.Plugins");
        var sources = Sources(Path.Combine("src", "WayPoint.Plugins")).Select(f => (Path: Path.GetRelativePath(plugins, f), Text: File.ReadAllText(f))).ToList();
        Assert.NotEmpty(sources);
        Assert.Empty(sources.Where(s => !Right(s.Path.Split(Path.DirectorySeparatorChar) is [var folder, _, ..] ? folder : "", s.Text)).Select(s => s.Path));
        Assert.False(Right("One", "namespace WayPoint.Plugins.Two;"));
        Assert.False(Right("One", "namespace WayPoint.Plugins.One;\nnamespace System.Text.RegularExpressions.Generated { }"));
    }

    // X5 and K2.1, on the plugins this wayPoint is built with.

    [Fact]
    public void Every_built_in_plugin_is_in_order_and_none_claims_what_another_holds()
    {
        static IEnumerable<string> LeftOut(PluginRegistry registry) => registry.All.Where(p => p.Failed is not null).Select(p => $"{p.Id}: {p.Failed}");
        var registry = Registries.Start(BuiltIn.All, _ => { });
        Assert.Equal(BuiltIn.All.Count, registry.All.Count);
        Assert.Empty(LeftOut(registry));
        Assert.All(registry.All, p => Assert.Equal(Core.Plugins.Contracts.PluginManifest.CurrentContract, p.Manifest!.Contract));

        var one = TestPlugin.Manifested("one") with { Claims = [new(Core.Plugins.Contracts.ClaimKind.Host, "one.example")] };
        Assert.Equal(["two: it claims what another one holds"], LeftOut(Registries.Start([() => new TestPlugin(one), () => new TestPlugin(one with { Id = "two" })], _ => { })));
    }
}
