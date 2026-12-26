using System.Collections.Immutable;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using static WayPoint.Tests.Plugins.TestPlugin;

namespace WayPoint.Tests.Plugins;

/// <summary>X4: a manifest that is not in order, and what a kind may ask for.</summary>
public sealed class ManifestTests
{
    private static readonly PluginManifest Good = Manifested("example");

    public static TheoryData<string, PluginManifest> Wrong()
    {
        const string id = "its id is not valid", name = "its name is not valid", claim = "it claims something that is not valid";
        var all = new TheoryData<string, PluginManifest>();
        foreach (var bad in new[] { "", "a", "Example", "1example", "-example", "exa mple", "exa_mple", "exa.mple", "../example", "example\n", "exämple", new string('a', 33), null! })
            all.Add(id, Good with { Id = bad });
        foreach (var bad in new[] { "", " ", " Example", "Exam\nple", "Exam\u0000ple", "Exam\u202Eple", "Exam\u200Bple", "Exam\u2028ple", "Exam\uD800ple", new string('e', 41), null! })
            all.Add(name, Good with { Name = bad });
        all.Add("its kind is not known", Good with { Kind = (PluginKind)9 });
        foreach (var bad in new[] { "", "1", "1.0-beta", "1.0.0\n", "v1.0", null! }) all.Add("its version is not valid", Good with { Version = bad });
        foreach (var bad in new[] { 0, 2, -1 }) all.Add("it was made for another wayPoint", Good with { Contract = bad });
        foreach (var bad in new[] { "", "none", "Globe", "i-globe", null! }) all.Add("its icon is not known", Good with { Icon = bad });
        foreach (var bad in new[] { "", "red", "#fff", null! }) all.Add("its tint is not known", Good with { Tint = bad });
        foreach (var bad in new[] { "", "Two\nlines", new string('e', 121), null! }) all.Add("its line of benefit is not valid", Good with { Benefit = bad });
        foreach (var bad in new[] { "sim.write", "action.cancel", "action.unpause", "action.", "Sim.Read", "", null! })
            all.Add("it asks for something wayPoint does not have", Good with { Capabilities = [bad] });
        all.Add("it asks for something wayPoint does not have", Good with { Capabilities = null! });
        all.Add("it asks for something twice", Good with { Capabilities = [Capability.SimRead, Capability.SimRead] });
        foreach (var bad in new PluginClaim[]
        {
            new(ClaimKind.Host, "https://one.example"), new(ClaimKind.Host, "One.example"), new(ClaimKind.Host, "one.example."), new(ClaimKind.Host, "one.example:443"),
            new(ClaimKind.Host, "one.example\n"), new(ClaimKind.Host, "127.0.0.1"), new(ClaimKind.Host, "localhost"), new(ClaimKind.Process, "example.exe"),
            new(ClaimKind.Process, "folder\\example"), new(ClaimKind.Variable, "two words"), new(ClaimKind.SecretSlot, ""), new(ClaimKind.SessionSite, null!),
            new(ClaimKind.Route, "api/example"), new(ClaimKind.Route, "/example"), new(ClaimKind.Route, "/api/Example"), new((ClaimKind)99, "example"), null!,
        }) all.Add(claim, Good with { Claims = [bad] });
        all.Add(claim, Good with { Claims = null! });
        all.Add(claim, Good with { Claims = [.. Enumerable.Range(0, 101).Select(i => new PluginClaim(ClaimKind.Variable, $"v{i}"))] });
        var reads = Good with { Capabilities = [Capability.SimRead, Capability.LoopbackGet], Variables = [new("port", "L:EXAMPLE_PORT", "number", 0, 65535)], Loopback = new("port", ["/example"]) };
        Assert.Null(ManifestCheck.Refuse(reads));
        foreach (var bad in new[]
        {
            reads with { Capabilities = [Capability.SimRead] }, reads with { Loopback = new("other", ["/example"]) }, reads with { Loopback = new("port", []) },
            reads with { Loopback = new("port", null!) }, reads with { Loopback = new("port", [.. Enumerable.Range(0, 6).Select(i => $"/p{i}")]) },
        }.Concat(new[] { "", "/", "example", "//one.example", "/a/../b", "/a?b=c", "/a#b", "/a%2fb", "/a\n", "/a/", ":80/a", "@one.example/a", "/" + new string('a', 64), null! }
            .Select(p => reads with { Loopback = new("port", [p]) })))
            all.Add("it declares something to read on this PC that is not valid", bad);
        // K6: each part of a program's declaration has its check.
        var program = new ProgramAccess("ExampleApp")
        {
            Record = new(RecordBy.UserKey, "Example App"), IconIsFile = true, Via = "example",
            Files = [new(FolderRoot.Install, []), new(FolderRoot.LocalData, ["Example App", "bin"])], Reads = [new(FolderRoot.Install, ["Logs"])],
        };
        var bare = new ProgramAccess("ExampleApp");
        var installed = Good with { Capabilities = [Capability.InstallRead, Capability.FilesRead], Program = program };
        Assert.Null(ManifestCheck.Refuse(installed));
        Assert.Null(ManifestCheck.Refuse(installed with { Program = program with { Key = new(RegistryRoot.Machine, @"SOFTWARE\Example\Example App") } }));
        Assert.Null(ManifestCheck.Refuse(installed with { Program = bare with { Folder = new(FolderRoot.RoamingData, ["Example"]) } }));
        Assert.Null(ManifestCheck.Refuse(installed with { Program = program with { DailyLog = "example" } }));
        // What wayPoint starts and closes, it asks for.
        var closed = installed with { Capabilities = [.. installed.Capabilities, Capability.ProgramClose], Program = program with { Close = 1 } };
        var started = installed with { Capabilities = [.. installed.Capabilities, Capability.ProgramStart], Program = program with { Start = new(true, 1) } };
        Assert.Null(ManifestCheck.Refuse(closed));
        Assert.Null(ManifestCheck.Refuse(started));
        all.Add("it declares a program that is not valid", closed with { Program = started.Program });
        all.Add("it declares a program that is not valid", started with { Program = closed.Program });
        RegistryPlace[] keys =
        [
            new(RegistryRoot.User, ""), new(RegistryRoot.User, "SOFTWARE"), new(RegistryRoot.Machine, @"SYSTEM\Example"), new(RegistryRoot.Machine, @"SAM\SAM"), new(RegistryRoot.User, @"\SOFTWARE\Example"),
            new(RegistryRoot.User, @"SOFTWARE\Example\"), new(RegistryRoot.User, @"SOFTWARE\..\SYSTEM"), new((RegistryRoot)9, @"SOFTWARE\Example"), new(RegistryRoot.User, @"SOFTWARE\" + new string('e', 200)), new(RegistryRoot.User, null!),
        ];
        InstallRecord[] records =
        [
            new(RecordBy.UserKey, ""), new(RecordBy.UserKey, @"..\Run"), new(RecordBy.UserKey, @"Example\App"), new(RecordBy.UserKey, null!), new(RecordBy.Name, ""), new(RecordBy.NameStart, ""),
            new(RecordBy.Name, "Exam\nple"), new(RecordBy.Name, null!), new((RecordBy)9, "Example"),
        ];
        RootedFolder[] folders =
        [
            .. new[] { "", ".", "..", @"..\Example", @"a\b", "a/b", @"C:\Example", "C:", @"\\server\share", "CON", "con.txt", "nul", "COM1", "LPT9.log", "file.txt:stream", "Example.", "Example ", "%APPDATA%", "*", null! }
                .Select(part => new RootedFolder(FolderRoot.LocalData, [part])),
            new(FolderRoot.LocalData, []), new(FolderRoot.RoamingData, []), new((FolderRoot)9, ["Example"]), new(FolderRoot.LocalData, null!), new(FolderRoot.LocalData, ["a", "b", "c", "d", "e", "f"]),
        ];
        ProgramAccess[] programs =
        [
            program with { Process = "ExampleApp.exe" }, program with { Process = @"..\ExampleApp" }, program with { Process = "NUL" }, program with { Process = null! }, program with { Via = "two\nlines" },
            bare, program with { Record = null }, bare with { Folder = new(FolderRoot.LocalData, ["Example"]), IconIsFile = true }, bare with { Folder = new(FolderRoot.LocalData, ["Example"]), Files = [new(FolderRoot.Install, [])] },
            program with { Folder = new(FolderRoot.Install, ["Example"]) }, program with { Key = new(RegistryRoot.User, @"SOFTWARE\Example"), Folder = new(FolderRoot.LocalData, ["Example"]) },
            .. new[] { "", "*", @"..\example", "example?", "a/b", @"C:\example" }.Select(name => program with { DailyLog = name }), program with { DailyLog = "example", Reads = [] },
            program with { Start = new(true, 1) }, program with { Close = 1 },
            program with { Files = null! }, program with { Reads = null! }, program with { Files = [null!] }, program with { Reads = [.. Enumerable.Repeat(new RootedFolder(FolderRoot.Install, []), 6)] },
            .. keys.Select(k => program with { Key = k }), .. records.Select(r => program with { Record = r }),
            .. folders.SelectMany(f => new[] { program with { Files = [f] }, program with { Reads = [f] }, program with { Folder = f } }),
        ];
        foreach (var bad in new[] { installed with { Capabilities = [Capability.FilesRead] }, installed with { Capabilities = [Capability.InstallRead] } }.Concat(programs.Select(p => installed with { Program = p })))
            all.Add("it declares a program that is not valid", bad);
        var companion = installed with { Capabilities = [.. installed.Capabilities, Capability.PipeOwn, Capability.PluginFile], Pipe = new("wayPoint-example-1", 800), File = new("WayPoint.Example.dll", "example-plugin", "Plugins") };
        Assert.Null(ManifestCheck.Refuse(companion));
        foreach (var bad in new OwnPipe[] { new("example", 800), new("wayPoint-", 800), new("wayPoint-Example", 800), new(@"wayPoint-a\b", 800), new("wayPoint-a\n", 800), new(null!, 800), new("wayPoint-example", 0), new("wayPoint-example", 5000) })
            all.Add("it declares a pipe that is not valid", companion with { Pipe = bad });
        all.Add("it declares a pipe that is not valid", companion with { Capabilities = [.. companion.Capabilities.Remove(Capability.PipeOwn)] });
        foreach (var bad in new OwnFile[]
        {
            new("Example.dll", "example-plugin", "Plugins"), new("WayPoint.Example.exe", "example-plugin", "Plugins"), new(@"..\WayPoint.Example.dll", "example-plugin", "Plugins"), new(null!, "example-plugin", "Plugins"),
            new("WayPoint.Example.dll", "..", "Plugins"), new("WayPoint.Example.dll", @"a\b", "Plugins"), new("WayPoint.Example.dll", "example-plugin", ".."), new("WayPoint.Example.dll", "example-plugin", @"C:\"),
            new("WayPoint.Example.dll", "example-plugin", @"\\server"), new("WayPoint.Example.dll", "example-plugin", null!),
        }) all.Add("it declares a file beside its program that is not valid", companion with { File = bad });
        all.Add("it declares a file beside its program that is not valid", companion with { Capabilities = [.. companion.Capabilities.Remove(Capability.PluginFile)] });
        all.Add("it declares a file beside its program that is not valid", Good with { Capabilities = [Capability.PluginFile], File = companion.File });
        var map = Good with { Kind = PluginKind.Network, MapStart = "https://map.example/?pilot=" };
        Assert.Null(ManifestCheck.Refuse(map));
        all.Add("it declares a map that is not valid", map with { Kind = PluginKind.App });
        foreach (var bad in new[]
        {
            "", "http://map.example/?pilot=", "https://map.example", "https://map.example:444/?pilot=", "https://user@map.example/", "https://map/?pilot=", "https://127.0.0.1/", "https://map.example/#",
            "https://map.example/../a?b=", "https://map.example/%2f", "https://Map.example/", "https://map.example/\n", "javascript:alert(1)//", "https://map.example/" + new string('a', 200),
        }) all.Add("it declares a map that is not valid", map with { MapStart = bad });
        all.Add("it claims something twice", Good with { Claims = [new(ClaimKind.Process, "Example"), new(ClaimKind.Process, "example")] });
        return all;
    }

    [Theory]
    [MemberData(nameof(Wrong), DisableDiscoveryEnumeration = true)]
    public void A_manifest_that_is_not_in_order_is_refused_and_wayPoint_starts_without_it(string why, PluginManifest manifest)
    {
        Assert.Equal(why, ManifestCheck.Refuse(manifest));

        var asked = false;
        var (registry, log) = Started([new TestPlugin(manifest, start: _ => asked = true), new TestPlugin(Manifested("beside"))]);
        Assert.False(asked);
        Assert.Equal(why, registry.All[0].Failed);
        Assert.Equal("beside", Assert.Single(registry.Filling<IReadsSample>()).Plugin.Id);
        // The line and the page get nothing as it came: an id and a name in order only.
        Assert.Equal($"Plugin {registry.All[0].Id} is not used: {why}.", Assert.Single(log));
        var shown = PluginCatalogue.Of(registry).Plugins[0];
        Assert.True(shown.Id is "example" or "refused.1", shown.Id);
        Assert.True(ManifestCheck.IsName(shown.Name) || shown.Name == shown.Id, shown.Name);
        Assert.Equal((PluginState.Failed, null, null, null, null), (shown.State, shown.Group, shown.Icon, shown.Tint, shown.Benefit));
    }

    [Fact]
    public void A_plugin_without_a_manifest_or_that_throws_when_made_is_left_out()
    {
        var log = new List<string>();
        var registry = Registries.Start([() => new TestPlugin(null!), () => throw new InvalidOperationException(@"C:\Example\marker"), () => null!], log.Add);
        Assert.Equal(["it has no manifest", "it failed at the start (InvalidOperationException)", "it failed at the start (NullReferenceException)"], registry.All.Select(p => p.Failed));
        Assert.Equal(["refused.1", "refused.2", "refused.3"], registry.All.Select(p => p.Id));
        Assert.DoesNotContain(log, l => l.Contains("marker"));
    }

    [Theory]
    [InlineData("a1")]
    [InlineData("ab")]
    [InlineData("camelCase")]
    [InlineData("with-hyphen-1")]
    [InlineData("abcdefghijklmnopqrstuvwxyzabcdef")]
    public void Ids_of_the_right_shape_pass(string id) => Assert.Null(ManifestCheck.Refuse(Good with { Id = id }));

    /// <summary>The ids the pilots' settings already hold: they go on being the plugins' ids.</summary>
    [Fact]
    public void Every_id_a_pilot_s_settings_hold_today_passes()
    {
        var ids = ProgramId.All;
        Assert.Contains(ids, i => i.Any(char.IsAsciiLetterUpper));
        Assert.All(ids, i => Assert.True(ManifestCheck.IsId(i), i));
    }

    [Fact]
    public void A_kind_may_ask_for_its_own_and_for_nothing_else()
    {
        string[] network = [Capability.OutsideHttp, Capability.PageWindow, Capability.Secret, .. Capability.Actions];
        foreach (var kind in Enum.GetValues<PluginKind>())
            foreach (var capability in Capability.All)
            {
                var may = kind == PluginKind.App || (kind == PluginKind.Network && network.Contains(capability));
                Assert.Equal(may ? null : "it asks for something its kind may not have", ManifestCheck.Refuse(Manifested("example", kind, capability)));
            }
    }

    [Fact]
    public void The_group_follows_from_the_kind_alone()
    {
        Assert.Equal([PluginGroup.Aircraft, PluginGroup.Apps, PluginGroup.Networks], Enum.GetValues<PluginKind>().Select(PluginCatalogue.GroupOf));
        Assert.DoesNotContain(typeof(PluginManifest).GetProperties(), p => p.Name.Contains("Group"));
    }

    [Fact]
    public void Icons_are_the_design_system_s_and_the_tints_are_ten()
    {
        var design = Path.Combine(PluginScanTests.Root(), "design-system");
        var icons = File.ReadAllText(Path.Combine(design, "line", "icons.js"));
        Assert.All(ManifestCheck.Icons, i => Assert.Matches($"(?m)^\\s*\"?{i}\"?:", icons));
        // A plugin still names one; the page draws its icons without a tint.
        Assert.Equal(["azure", "copper", "cyan", "indigo", "olive", "plum", "rose", "sand", "slate", "teal"], ManifestCheck.Tints.Order());
    }

    private static readonly Type[] Unchangeable =
        [typeof(string), typeof(int), typeof(bool), typeof(double), typeof(DateTimeOffset), typeof(TimeSpan), typeof(CancellationToken), typeof(void)];

    private static bool CanChange(Type type) => type switch
    {
        { IsGenericParameter: true } or { IsEnum: true } => false,
        { IsGenericType: true } => type.GetGenericArguments().Any(CanChange) || !new[]
            { typeof(ImmutableList<>), typeof(ImmutableDictionary<,>), typeof(Nullable<>), typeof(Answer<>), typeof(Task<>) }.Contains(type.GetGenericTypeDefinition()),
        // The types of the contracts are looked at one by one.
        _ => type.Namespace != typeof(IPlugin).Namespace && !Unchangeable.Contains(type),
    };

    private sealed record Loose(IReadOnlyList<string> List, List<string> Own, string[] Array, IReadOnlyDictionary<string, string> Map, Uri Link)
    {
        public string Field = "";
        public readonly List<string> Kept = [];
    }

    /// <summary>
    /// What the core checked can't change afterwards: every list in what a plugin gives, its manifest too, is of a type that
    /// can't, whichever record it is in. No record has a value or a field that can be set later. An address is a text: a Uri can
    /// be a plugin's own kind of one.
    /// </summary>
    [Fact]
    public void Nothing_a_plugin_gives_can_change_afterwards()
    {
        static IEnumerable<string> Changing(Type type) => type.GetProperties().Where(p => CanChange(p.PropertyType)
                || p.SetMethod is { } set && !set.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(System.Runtime.CompilerServices.IsExternalInit)))
            .Select(p => $"{type.Name}.{p.Name}")
            // The one field of an enum is its value.
            .Concat(type.IsEnum ? [] : type.GetFields().Where(f => CanChange(f.FieldType) || f is { IsInitOnly: false, IsLiteral: false }).Select(f => $"{type.Name}.{f.Name}"))
            .Concat(type.IsInterface ? type.GetMethods().Where(m => CanChange(m.ReturnType)).Select(m => $"{type.Name}.{m.Name}") : []);
        var given = typeof(IPlugin).Assembly.GetTypes().Where(t => t.Namespace == typeof(IPlugin).Namespace && t.IsPublic && t != typeof(ServiceRefusedException)).ToList();
        Assert.Contains(typeof(PluginManifest), given);
        Assert.Empty(given.SelectMany(Changing));
        // Nor can a plugin give a record of its own making in place of one of these.
        Assert.All(given.Where(t => t.IsClass), t => Assert.True(t.IsSealed || IsClosed(t), t.Name));
        // One of a few kinds, each of them its own, sealed and inside it.
        static bool IsClosed(Type t) => t.IsAbstract && typeof(IPlugin).Assembly.GetTypes().Where(c => c != t && c.IsAssignableTo(t)).All(c => c.IsSealed && c.DeclaringType == t) && t.GetConstructors(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            .All(c => c.IsPrivate || c.GetParameters() is [var copied] && copied.ParameterType == t);
        Assert.Equal(["Loose.List", "Loose.Own", "Loose.Array", "Loose.Map", "Loose.Link", "Loose.Field", "Loose.Kept"], Changing(typeof(Loose)));
    }
}
