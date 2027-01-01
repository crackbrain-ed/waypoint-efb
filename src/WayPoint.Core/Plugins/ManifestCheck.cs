using System.Globalization;
using System.Text.RegularExpressions;
using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Core.Plugins;

/// <summary>What a manifest must be before anything of its plugin is used.</summary>
public static partial class ManifestCheck
{
    public const int LongestName = 40, LongestBenefit = 120, LongestWhenOff = 160, MostClaims = 100, MostSettings = 20, MostChoices = 20, LongestLabel = 60, LongestHelp = 300, LongestValue = 1024,
        MostVariables = 40, LongestVariable = 64, MostPaths = 5, LongestPath = 64, MostFolders = 5, LongestKey = 200,
        MostControls = 20, MostSites = 10, MostHosts = 10, MostRoutes = 20, HighestRank = 1000, MostDaysKept = 365, MostFormParts = 4, MostSteps = 4;

    /// <summary>No companion may send a longer line, whatever its plugin says, in bytes.</summary>
    public const int LongestCompanionLine = 4096;
    public static readonly TimeSpan ShortestGap = TimeSpan.FromSeconds(1), LongestGap = TimeSpan.FromDays(1);

    /// <summary>The tool icons of the design system's set. A test holds this list to it.</summary>
    public static IReadOnlySet<string> Icons { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "app", "briefcase", "cloud", "eye", "fuel", "gauge", "globe", "hangar", "headset", "keyboard", "map", "plane", "pulse", "radio-tower",
        "record", "route", "sim", "ticket", "truck",
    };

    /// <summary>The design system's tints.</summary>
    public static IReadOnlySet<string> Tints { get; } = new HashSet<string>(StringComparer.Ordinal)
        { "azure", "copper", "cyan", "indigo", "olive", "plum", "rose", "sand", "slate", "teal" };

    [GeneratedRegex(@"^[a-z][A-Za-z0-9-]{1,31}\z", RegexOptions.CultureInvariant)]
    private static partial Regex IdShape();

    [GeneratedRegex(@"^[0-9]{1,4}(\.[0-9]{1,4}){1,3}\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionShape();

    [GeneratedRegex(@"^(?=.{4,253}\z)([a-z0-9]([a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]([a-z0-9-]{0,61}[a-z0-9])\z", RegexOptions.CultureInvariant)]
    private static partial Regex HostShape();

    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9_. -]{0,62}[A-Za-z0-9_]\z", RegexOptions.CultureInvariant)]
    private static partial Regex ProcessShape();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9._-]{0,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeyShape();

    [GeneratedRegex(@"^[a-z][A-Za-z0-9]{0,31}\z", RegexOptions.CultureInvariant)]
    private static partial Regex VariableKeyShape();

    /// <summary>A name and nothing else: no event, no second colon, nothing the sim could take for code.</summary>
    [GeneratedRegex(@"^L:[A-Za-z0-9_]+( [A-Za-z0-9_]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex VariableShape();

    /// <summary>A booking or a jumpseat is pressed no more often than this, whatever the plugin says.</summary>
    public static readonly TimeSpan ShortestPressGap = TimeSpan.FromMinutes(2);

    /// <summary>What wayPoint never presses at an airline, so no plugin declares it as its button.</summary>
    [GeneratedRegex("cancel|delete|remove|change|rebook", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NeverPressed();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9]{0,30}-\z", RegexOptions.CultureInvariant)]
    private static partial Regex TagShape();

    /// <summary>Plain steps and nothing else: no query, no dots, nothing escaped.</summary>
    [GeneratedRegex(@"^(/[A-Za-z0-9_-]+)+\z", RegexOptions.CultureInvariant)]
    private static partial Regex PathShape();

    /// <summary>One name of a file or folder: no "..", no drive, no stream, and none that Windows takes for a device.</summary>
    [GeneratedRegex(@"^(?!(?i:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9]) *(\.|\z))[A-Za-z0-9_]([A-Za-z0-9_. -]{0,62}[A-Za-z0-9_-])?\z", RegexOptions.CultureInvariant)]
    private static partial Regex PartShape();

    [GeneratedRegex(@"^(SOFTWARE|Software)(\\[A-Za-z0-9_][A-Za-z0-9_. -]*)+\z", RegexOptions.CultureInvariant)]
    private static partial Regex RegistryShape();

    [GeneratedRegex(@"^wayPoint-[a-z0-9]([a-z0-9-]{0,38}[a-z0-9])?\z", RegexOptions.CultureInvariant)]
    private static partial Regex PipeShape();

    [GeneratedRegex(@"^WayPoint\.[A-Za-z0-9]{1,40}\.dll\z", RegexOptions.CultureInvariant)]
    private static partial Regex CompanionShape();

    [GeneratedRegex(@"^[a-z]{2,20}-report\.json\z", RegexOptions.CultureInvariant)]
    private static partial Regex ReportShape();

    /// <summary>One word and the ending behind a plugin's own id: no separator, no "..", no drive and no other name of the data folder's.</summary>
    [GeneratedRegex(@"^-[a-z]{2,20}\.json\z", RegexOptions.CultureInvariant)]
    private static partial Regex SetupFileShape();

    private static readonly string[] Units = ["number", "bool"];

    [GeneratedRegex(@"^/api(/[a-z0-9-]+|/\{[a-z]+\})+\z", RegexOptions.CultureInvariant)]
    private static partial Regex RouteShape();

    /// <summary>The start of a link that the core completes: https, a whole host, and a plain path or query.</summary>
    [GeneratedRegex(@"^https://[a-z0-9.-]+/[A-Za-z0-9/?=&._-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex MapShape();

    [GeneratedRegex(@"\{[a-z]+\}", RegexOptions.CultureInvariant)]
    private static partial Regex RouteValue();

    /// <summary>The name of a script in the plugin's own folder: no dot, so it leads to no other folder.</summary>
    [GeneratedRegex(@"^[a-z][A-Za-z0-9]{0,31}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ScriptShape();

    [GeneratedRegex(@"^(flows|plugins/[a-z][A-Za-z0-9-]{1,31})\z", RegexOptions.CultureInvariant)]
    private static partial Regex LinkShape();

    public static bool IsId(string? id) => id is not null && IdShape().IsMatch(id);

    /// <summary>An id in order that is not the core's own.</summary>
    internal static bool MayHave(string? id) => IsId(id) && !id!.Equals(Setup.ProgramList.Sim, StringComparison.OrdinalIgnoreCase);

    public static bool IsName(string? name) => IsLine(name, LongestName);

    /// <summary>One line of plain text: nothing that is not seen, or that turns the text round.</summary>
    internal static bool IsLine(string? text, int longest) =>
        text is { Length: > 0 } && text.Length <= longest && text.Trim().Length == text.Length
        && !text.EnumerateRunes().Any(r => r == System.Text.Rune.ReplacementChar || System.Text.Rune.GetUnicodeCategory(r)
            is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
            or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned);

    internal static bool IsScript(string? name) => name is not null && ScriptShape().IsMatch(name);

    /// <summary>A claim is written in one way only, so the same thing can't be claimed twice under two spellings.</summary>
    private static bool IsClaim(PluginClaim? claim) => claim is { Name: { } name } && claim.Kind switch
    {
        ClaimKind.Host => HostShape().IsMatch(name) && !Outside.OutsideSites.IsOwnHost(name),
        ClaimKind.Process => ProcessShape().IsMatch(name) && !name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && !Setup.ProgramList.Reserved.Contains(name, StringComparer.OrdinalIgnoreCase),
        ClaimKind.Variable or ClaimKind.SessionSite or ClaimKind.SecretSlot => KeyShape().IsMatch(name),
        ClaimKind.Route => RouteShape().IsMatch(name),
        _ => false,
    };

    /// <summary>What two claims are compared by. A route's values have names that say nothing.</summary>
    internal static (ClaimKind Kind, string Name) KeyOf(PluginClaim claim) =>
        (claim.Kind, (claim.Kind == ClaimKind.Route ? RouteValue().Replace(claim.Name, "{}") : claim.Name).ToUpperInvariant());

    /// <summary>All that only this plugin may hold: what it claims, and the saved values and sites of its settings.</summary>
    internal static IEnumerable<(ClaimKind Kind, string Name)> Holds(PluginManifest manifest) => manifest.Claims
        .Concat(manifest.Settings.Where(s => s.Saved is not null).Select(s => new PluginClaim(ClaimKind.SavedValue, s.Saved!)))
        .Concat(manifest.Settings.Where(s => s.Site is not null).Select(s => new PluginClaim(ClaimKind.SessionSite, s.Site!)))
        .Concat(manifest.Variables.Select(v => new PluginClaim(ClaimKind.Variable, Sim.DeclaredVariable.KeyOf(manifest.Id, v.Key))))
        .Concat(manifest.Variables.Where(v => v.FixtureField is not null).Select(v => new PluginClaim(ClaimKind.FixtureField, v.FixtureField!)))
        .Concat(manifest.Program is { } program ? [new PluginClaim(ClaimKind.Process, program.Process)] : [])
        .Concat(new[] { manifest.Pipe?.Name, manifest.File?.File }.OfType<string>().Select(n => new PluginClaim(ClaimKind.Companion, n)))
        .Concat(manifest.ReportFile is { } reminder ? [new PluginClaim(ClaimKind.ReportFile, reminder)] : [])
        .Concat(manifest.SignIn is { } signIn
            ? signIn.Hosts.Select(h => new PluginClaim(ClaimKind.Host, h)).Append(new PluginClaim(ClaimKind.SessionSite, signIn.Site)) : [])
        .Concat(manifest.Routes.Select(r => new PluginClaim(ClaimKind.Route, r.Path)))
        .Concat(manifest.Sites.SelectMany(s => s.Hosts).Select(h => new PluginClaim(ClaimKind.Host, h)))
        .Concat(manifest.LinkHosts.Select(h => new PluginClaim(ClaimKind.Host, h)))
        .Concat(manifest.MapStart is { } map ? [new PluginClaim(ClaimKind.Host, new Uri(map).Host)] : [])
        .Concat(manifest.Sites.Select(s => new PluginClaim(ClaimKind.OutsideSite, s.Key)))
        // No key has this shape.
        .Concat(manifest.Sites.Where(s => s.Use == SiteUse.PilotsPages).Select(_ => new PluginClaim(ClaimKind.OutsideSite, "*")))
        .Select(KeyOf).Distinct();

    private static bool IsShape(ValueShape? shape, PluginManifest manifest) => shape is not null && Enum.IsDefined(shape.Kind)
        && shape.From >= 1 && shape.From <= shape.To && shape.To <= LongestValue
        && (shape.Kind != ShapeKind.HostAddress || manifest.Claims.Any(c => c.Kind == ClaimKind.Host));

    private static bool IsChoice(SettingChoice? choice) => choice is { Value: { } value } && KeyShape().IsMatch(value) && IsLine(choice.Label, LongestLabel);

    /// <summary>A setting has what its kind needs, and nothing that belongs to another kind.</summary>
    private static bool IsSwitched(PluginSetting s, PluginManifest manifest)
    {
        static bool Switches(PluginSetting s) => s is { Kind: SettingKind.Switch or SettingKind.Info, Saved: not null };
        return (s.Use is not { } use || (Enum.IsDefined(use) && (use == SettingUse.DisconnectAfter ? s.Kind == SettingKind.Choice : Switches(s))))
            && (s.Under is not { } under || (Switches(s) && manifest.Settings.Any(a => a.Key == under && a != s && a.Under is null && Switches(a))));
    }

    private static bool IsSetting(PluginSetting? s, PluginManifest manifest)
    {
        if (s is not { Key: { } key, Choices: { } choices, Shapes: { } shapes } || !KeyShape().IsMatch(key) || !IsLine(s.Label, LongestLabel)
            || (s.Help is not null && !IsLine(s.Help, LongestHelp)) || (s.Saved is not null && !KeyShape().IsMatch(s.Saved))
            || (s.ShowsEnding && s.Kind != SettingKind.Secret) || (s.Default is { } first && !choices.Any(c => c?.Value == first))) return false;
        var (number, choice, text, site, info) = (s.Min is not null || s.Max is not null, choices.Count > 0, shapes.Count > 0, s.Site is not null,
            s.Words is not null || s.Link is not null);
        return s.Kind switch
        {
            SettingKind.Switch => s.Saved is not null && !(number || choice || text || site || info),
            SettingKind.Number => s.Saved is not null && s.Min <= s.Max && !(choice || text || site || info),
            SettingKind.Choice => s.Saved is not null && choices.Count is > 0 and <= MostChoices && choices.All(IsChoice)
                && choices.Select(c => c.Value).Distinct().Count() == choices.Count && !(number || text || site || info),
            SettingKind.Account or SettingKind.Secret => s.Saved is not null && shapes.Count > 0 && shapes.All(x => IsShape(x, manifest))
                && !(number || choice || site || info),
            SettingKind.SignIn => s.Site is not null && KeyShape().IsMatch(s.Site) && s.Saved is null && !(number || choice || text || info),
            // It says a fixed word or a saved value and leads somewhere. An aircraft's says what is read, which is changed nowhere.
            SettingKind.Info when manifest.Kind == PluginKind.Aircraft => s is { Words: { } says, Saved: null, Link: null } && IsLine(says, LongestBenefit) && !(number || choice || text || site),
            SettingKind.Info => (s.Words is null) != (s.Saved is null) && (s.Words is null || IsLine(s.Words, LongestLabel))
                && s.Link is not null && LinkShape().IsMatch(s.Link) && !(number || choice || text || site),
            _ => false,
        };
    }

    internal static bool IsVariable(PluginVariable? v) => v is { Key: { } key, Name: { Length: <= LongestVariable } name }
        && VariableKeyShape().IsMatch(key) && VariableShape().IsMatch(name) && Units.Contains(v.Unit)
        && double.IsFinite(v.Min) && double.IsFinite(v.Max) && v.Min <= v.Max
        && (v.FixtureField is not { } field || (VariableKeyShape().IsMatch(field) && !Replay.FixtureFlight.Taken.Contains(field)));

    private static bool IsLoopback(LoopbackAccess l, PluginManifest manifest) => manifest.Capabilities.Contains(Capability.LoopbackGet)
        && manifest.Variables.Any(v => v.Key == l.Port) && l.Paths is { Count: > 0 and <= MostPaths } paths
        && paths.All(p => p is { Length: <= LongestPath } && PathShape().IsMatch(p));

    /// <summary>A path below a folder a plugin may read in: a few plain names.</summary>
    internal static bool IsOwnPath(string? path) => path?.Split('\\') is { Length: <= MostFolders } parts && parts.All(PartShape().IsMatch);

    /// <summary>
    /// A file of the setup that is this plugin's own: it goes by the plugin's id, so none is wayPoint's or another plugin's. The reminder
    /// of a report is no setup, and wayPoint's own files of such a name are nobody's.
    /// </summary>
    internal static bool IsSetupFile(string id, string? file) => IsId(id) && file is not null && file.StartsWith(id, StringComparison.Ordinal)
        && SetupFileShape().IsMatch(file[id.Length..]) && !file.EndsWith("-report.json", StringComparison.OrdinalIgnoreCase) && !Reset.FolderReset.IsKept(file);

    /// <summary>A name that a plugin's own file could have, whoever's it is: nothing else of the data folder is told by name.</summary>
    internal static bool MayBeAPluginsFile(string name) => name.EndsWith(SecretSlots.FileEnd, StringComparison.Ordinal) ? IsId(name[..^SecretSlots.FileEnd.Length])
        : name.LastIndexOf('-') is > 0 and var dash && IsSetupFile(name[..dash], name);

    /// <summary>The name of a file for a tracker's report, whoever's it is.</summary>
    internal static bool IsReportFile(string name) => ReportShape().IsMatch(name);

    /// <summary>Only the install folder may stand for itself: a whole folder of the pilot's data belongs to no program.</summary>
    private static bool IsFolder(RootedFolder? f, bool recorded) => f is { Parts: { Count: <= MostFolders } parts } && Enum.IsDefined(f.Root)
        && (f.Root == FolderRoot.Install ? recorded : parts.Count > 0) && parts.All(p => p is not null && PartShape().IsMatch(p));

    private static bool IsProgram(ProgramAccess p, PluginManifest manifest)
    {
        var recorded = p.Record is not null;
        return manifest.Capabilities.Contains(Capability.InstallRead)
            && IsClaim(new(ClaimKind.Process, p.Process)) && PartShape().IsMatch(p.Process)
            && (p.Key is not null || p.Folder is not null || recorded) && (p.Key is null || p.Folder is null)
            && (p.Key is null || (Enum.IsDefined(p.Key.Root) && p.Key.Key is { Length: <= LongestKey } key && RegistryShape().IsMatch(key)))
            && (p.Folder is null || (p.Folder.Root != FolderRoot.Install && IsFolder(p.Folder, recorded)))
            && (p.Record is not { } r || (r.By == RecordBy.UserKey ? r.Text is not null && PartShape().IsMatch(r.Text) : Enum.IsDefined(r.By) && IsLine(r.Text, LongestLabel)))
            && (p.Called is null || IsName(p.Called)) && (p.Start is null || p.Start.Rank is >= 0 and <= HighestRank) && p.Close is null or (>= 0 and <= HighestRank)
            && (p.Via is null || IsLine(p.Via, LongestLabel)) && (!p.IconIsFile || recorded)
            && p.Files is { Count: <= MostFolders } files && files.All(f => IsFolder(f, recorded))
            && p.Reads is { Count: <= MostFolders } reads && reads.All(f => IsFolder(f, recorded))
            && (reads.Count == 0 ? !p.ReadsAsItStands && !p.ReadsLatin1 && p.DailyLog is null : manifest.Capabilities.Contains(Capability.FilesRead))
            && (p.DailyLog is null || PartShape().IsMatch(p.DailyLog))
            && (p.Start is null || manifest.Capabilities.Contains(Capability.ProgramStart)) && (p.Close is null || manifest.Capabilities.Contains(Capability.ProgramClose));
    }

    /// <summary>
    /// Each button is found in one way, no two in the same way, and one that may be pressed belongs to an action the plugin has.
    /// </summary>
    private static bool IsWindow(OwnWindow w, PluginManifest manifest)
    {
        var may = manifest.Capabilities;
        return may.Contains(Capability.WindowRead) && manifest.Program is not null && w.Controls is { Count: > 0 and <= MostControls } controls
            && (w.Header is null || KeyShape().IsMatch(w.Header))
            && controls.All(c => c is { Key: { } key, For: { } steps } && KeyShape().IsMatch(key) && (c.Name is null) != (c.OnlyIn is null)
                && (c.Name is null || IsLine(c.Name, LongestLabel)) && (c.OnlyIn is null || (KeyShape().IsMatch(c.OnlyIn) && c.OnlyIn != w.Header))
                && steps.All(s => Enum.IsDefined(s) && may.Contains(PluginActions.Of(s).Action)) && steps.Select(s => PluginActions.Of(s).Action).Distinct().Count() <= 1 && (steps.Count == 0 || may.Contains(Capability.WindowPress)))
            // One button a step, so the core knows it by the step. Which one a forward step means is said with the look.
            && !Twice(controls.SelectMany(c => c.For).Where(s => s != TrackerStep.Forward).Select(s => s.ToString()))
            && w.Texts is { Count: <= MostControls } texts && texts.All(t => t is not null && IsLine(t.Text, LongestLabel)) && !Twice(texts.Select(t => t.Text))
            && controls.Select(c => c.Key).Distinct().Count() == controls.Count
            && !Twice(controls.Select(c => c.Name)) && !Twice(controls.Select(c => c.OnlyIn));
    }

    /// <summary>The host is complete, so that what is put behind it can't change it.</summary>
    private static bool IsMapStart(string start) => start.Length <= LongestPath && MapShape().IsMatch(start) && Uri.TryCreate(start, UriKind.Absolute, out var to)
        && to.AbsoluteUri == start && IsClaim(new(ClaimKind.Host, to.Host));

    /// <summary>Every site has a gap, and its limits are such that they can be kept.</summary>
    private static bool IsSite(PluginSite? s, PluginManifest manifest) => s is { Key: { } key, Hosts: { Count: <= MostHosts } hosts }
        && KeyShape().IsMatch(key) && !Outside.OutsideSites.IsOwnKey(key) && new[] { s.Name, s.Did, s.Again }.All(IsName)
        && s.Gap >= ShortestGap && s.Gap <= LongestGap && s.PerHour >= 1 && s.PerDay >= s.PerHour
        && Enum.IsDefined(s.Use) && (hosts.Count > 0) == (s.Use is SiteUse.Calls or SiteUse.Pages) && hosts.All(h => IsClaim(new(ClaimKind.Host, h)))
        && (s.LongestAnswer is not { } longest || (s.Use == SiteUse.Calls && longest is >= 1 and <= PluginOutside.MostBytes))
        && (s.LongestWait is not { } wait || (s.Use == SiteUse.Calls && wait > TimeSpan.Zero && wait <= PluginOutside.Limit))
        && (s.PathPart is not { } part || (s.Use == SiteUse.Calls && KeyShape().IsMatch(part)))
        && (s.Use != SiteUse.PilotsPages || manifest.Settings.Any(x => x.Kind == SettingKind.Account && x.Shapes.Any(h => h.Kind == ShapeKind.Address)))
        && manifest.Capabilities.Contains(s.Use == SiteUse.Calls ? Capability.OutsideHttp : Capability.PageWindow);

    /// <summary>It starts on a page of the plugin's own, or at the pilot's address where the plugin has those pages.</summary>
    private static bool IsSignIn(PluginSignIn s, PluginManifest manifest) => manifest.Capabilities.Contains(Capability.PageWindow)
        && s.Site is not null && KeyShape().IsMatch(s.Site) && IsLine(s.Title, LongestLabel) && s.Path is { Length: <= LongestPath } && PathShape().IsMatch(s.Path) && IsScript(s.Script)
        && (s.Account is null || IsName(s.Account))
        && (s.Host is null ? manifest.Sites.Any(x => x.Use == SiteUse.PilotsPages) : manifest.Sites.Any(x => x.Use == SiteUse.Pages && x.Hosts.Contains(s.Host)))
        && s.Hosts is { Count: <= MostHosts } hosts && hosts.All(h => IsClaim(new(ClaimKind.Host, h)));

    /// <summary>On a page of the plugin's own, and each value of the flight in one field at most.</summary>
    private static bool IsPlanning(PluginPlanning p, PluginManifest manifest) => manifest.Capabilities.Contains(Capability.MakePlan)
        && p.Host is not null && manifest.Sites.Any(s => s.Use == SiteUse.Pages && s.Hosts.Contains(p.Host))
        && p.Path is { Length: <= LongestPath } && PathShape().IsMatch(p.Path)
        && p.Fields is { } fields && fields.All(f => f is { Name: { } name } && KeyShape().IsMatch(name) && Enum.IsDefined(f.Holds))
        && !Twice(fields.Select(f => f.Name)) && fields.Select(f => f.Holds).ToHashSet() is var held && held.Count == fields.Count
        && held.Contains(PlanningValue.From) && held.Contains(PlanningValue.To) && held.Contains(PlanningValue.DepartsHour) == held.Contains(PlanningValue.DepartsMinute)
        && (p.Script is null) == (p.Button is null) && (p.Script is null) == (p.MadePath is null)
        && (p.Script is null || (manifest.Capabilities.Contains(Capability.PageWindow) && IsScript(p.Script) && IsLine(p.Button, LongestLabel)
            && p.MadePath is { Length: <= LongestPath } made && PathShape().IsMatch(made) && !p.Path.StartsWith(made, StringComparison.Ordinal)));

    /// <summary>All of it is plain text, and its link leads over https to a host the plugin declares.</summary>
    private static bool IsHelp(PluginHelp h, PluginManifest manifest) => h.Steps is { Count: > 0 and <= MostSteps } steps && steps.All(s => IsLine(s, LongestHelp)) && IsLine(h.Cant, LongestHelp)
        && (h.Link is null) == (h.Words is null)
        && (h.Link is null || (h.Link.Length <= LongestLabel && IsLine(h.Words, LongestLabel) && PluginLink.Help(manifest, h.Link) is not null));

    /// <summary>On a page of the plugin's own; its link has a value for the plan.</summary>
    private static bool IsFiling(PluginFiling f, PluginManifest manifest) => manifest.Kind == PluginKind.Network && manifest.Capabilities.Contains(Capability.File)
        && f.Host is not null && manifest.Sites.Any(s => s.Use == SiteUse.Pages && s.Hosts.Contains(f.Host))
        && f.Path is { Length: <= LongestPath } && PathShape().IsMatch(f.Path) && f.Text is not null && KeyShape().IsMatch(f.Text)
        && (f.Endurance is null || KeyShape().IsMatch(f.Endurance)) && (f.Script is null) == (f.Button is null)
        && (f.Script is null || (IsScript(f.Script) && IsLine(f.Button, LongestLabel)))
        && (f.Tile is not { } tile || (MayHave(tile.Id) && tile.Id != manifest.Id && IsName(tile.Name) && tile.Icon is not null && Icons.Contains(tile.Icon)));

    /// <summary>All of it is at the address the pilot gave, in a window whose sign-in the plugin declares too.</summary>
    private static bool IsAirline(PluginAirline a, PluginManifest manifest) => manifest.SignIn is not null && manifest.Sites.Any(s => s.Use == SiteUse.PilotsPages)
        && new[] { a.Flights, a.Events }.Concat(new[] { a.Choice, a.Booking }.OfType<string>()).All(p => p is { Length: <= LongestPath } && PathShape().IsMatch(p))
        && IsScript(a.Script) && IsScript(a.EventsScript) && (a.Books is null || IsBooks(a.Books, a, manifest)) && (a.Jumpseats is null || IsJumpseats(a.Jumpseats, manifest))
        // Each press keeps to a limit of its own.
        && (a.Books is null || a.Books.Site != a.Jumpseats?.Site)
        // And has a script of its own, so that no window can do what another is for.
        && new[] { a.Script, a.EventsScript }.All(reads => !Twice([reads, a.Books?.Script, a.Jumpseats?.Script, a.SwitchScript]))
        && (a.SwitchScript is null || (a.Choice is not null && IsScript(a.SwitchScript) && manifest.Capabilities.Contains(Capability.SwitchAirline)));

    private static bool IsBooks(PluginBooks b, PluginAirline a, PluginManifest manifest) => manifest.Capabilities.Contains(Capability.Book) && a.Booking is not null
        && IsScript(b.Script) && IsPresses(b.Site, manifest) && b.Form is { Length: <= LongestPath } form && PathShape().IsMatch(form) && b.FormParts is >= 1 and <= MostFormParts
        && !new[] { a.Flights, a.Events, a.Choice, a.Booking }.Contains(form) && IsLine(b.Button, LongestLabel) && !NeverPressed().IsMatch(b.Button) && IsLine(b.Offline, LongestLabel);

    private static bool IsJumpseats(PluginJumpseats j, PluginManifest manifest) => manifest.Capabilities.Contains(Capability.Jumpseat)
        && IsScript(j.Script) && IsPresses(j.Site, manifest);

    private static bool IsPresses(string? key, PluginManifest manifest) => manifest.Sites.Any(s => s.Use == SiteUse.Presses && s.Key == key && s.Gap >= ShortestPressGap);

    /// <summary>A plan is known by a tag only where the plugin says how one begins, in plain letters and at its own words' end.</summary>
    internal static bool IsAirlineFacts(AirlineFacts facts) => facts.PlanOfBooking is not { } how ? facts.PlanTag is null
        : Enum.IsDefined(how) && (how == PlanMatch.Tag) == (facts.PlanTag is not null) && (facts.PlanTag is not { } tag || TagShape().IsMatch(tag));

    private static bool IsRoute(PluginRoute? r) => r is { Key: { } key, Path: { Length: <= LongestPath } path } && KeyShape().IsMatch(key) && Enum.IsDefined(r.Method)
        && IsClaim(new(ClaimKind.Route, path)) && (r.OnThePc is null || IsLine(r.OnThePc, LongestLabel));

    /// <summary>
    /// Which days, and which of the fields wayPoint keeps. With any of them goes the day: a flight that was found always had one,
    /// so without it a look-up is known as cleared, and saving it again brings nothing back.
    /// </summary>
    internal static bool IsKept(AnswersKept k) => k.Days is >= 1 and <= MostDaysKept
        && k.Cleared is { } fields && fields.All(Recording.RealAnswers.Fields.Contains) && !Twice(fields) && (fields.Count == 0 || fields.Contains(Recording.RealAnswers.Day))
        && (k.Credit is null || IsLine(k.Credit, LongestLabel));

    private static bool IsPipe(OwnPipe pipe, PluginManifest manifest) => manifest.Capabilities.Contains(Capability.PipeOwn)
        && pipe.Name is not null && PipeShape().IsMatch(pipe.Name) && pipe.FirstLine is >= 1 and <= LongestCompanionLine;

    /// <summary>It goes beside the plugin's own program, so there must be one.</summary>
    private static bool IsFile(OwnFile file, PluginManifest manifest) => manifest.Capabilities.Contains(Capability.PluginFile) && manifest.Program is not null
        && file.File is not null && CompanionShape().IsMatch(file.File)
        && new[] { file.ShippedIn, file.Folder }.All(p => p is not null && PartShape().IsMatch(p));

    /// <summary>Two sites of one plugin never stand for the same call or page.</summary>
    private static bool SitesTwice(IReadOnlyList<PluginSite> sites) => Twice(sites.Select(s => s.Key)) || sites.Count(s => s.Use == SiteUse.PilotsPages) > 1
        || Twice(sites.SelectMany(s => s.Hosts.Select(h => $"{s.Use} {h} {s.PathPart}")));

    /// <summary>An aircraft may bring none; what it brings is whole, and reads what the manifest declares.</summary>
    private static bool IsProfile(PluginManifest manifest) => manifest.Profile is not { } profile
        || (manifest.Kind == PluginKind.Aircraft && AircraftCheck.Refuse(profile) is null && profile.Id == manifest.Id && profile.Variables.SequenceEqual(manifest.Variables));

    internal static bool Twice(IEnumerable<string?> names) => names.OfType<string>().GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1);

    /// <summary>Why the manifest is refused, in words that hold nothing of it; null when it is in order.</summary>
    public static string? Refuse(PluginManifest? manifest)
    {
        if (manifest is null) return "it has no manifest";
        if (!MayHave(manifest.Id)) return "its id is not valid";
        if (!IsName(manifest.Name)) return "its name is not valid";
        if (!Enum.IsDefined(manifest.Kind)) return "its kind is not known";
        if (manifest.Version is null || !VersionShape().IsMatch(manifest.Version)) return "its version is not valid";
        if (manifest.Contract != PluginManifest.CurrentContract) return "it was made for another wayPoint";
        if (manifest.Icon is null || !Icons.Contains(manifest.Icon)) return "its icon is not known";
        if (manifest.Tint is null || !Tints.Contains(manifest.Tint)) return "its tint is not known";
        if (!IsLine(manifest.Benefit, LongestBenefit)) return "its line of benefit is not valid";
        if (manifest.WhenOff is { } off && !IsLine(off, LongestWhenOff)) return "its line for when it is off is not valid";
        if (manifest.Capabilities is not { } asked || asked.Any(c => !Capability.All.Contains(c))) return "it asks for something wayPoint does not have";
        if (asked.Distinct(StringComparer.Ordinal).Count() != asked.Count) return "it asks for something twice";
        if (asked.Except(Capability.For(manifest.Kind)).Any()) return "it asks for something its kind may not have";
        if (manifest.Claims is not { Count: <= MostClaims } claims || !claims.All(IsClaim)) return "it claims something that is not valid";
        if (claims.Select(KeyOf).Distinct().Count() != claims.Count) return "it claims something twice";
        if (manifest.LinkHosts is not { Count: <= MostHosts } links || !links.All(h => IsClaim(new(ClaimKind.Host, h))) || Twice(links)) return "it declares a host for its links that is not valid";
        if (manifest.MapStart is { } map && !(manifest.Kind == PluginKind.Network && IsMapStart(map))) return "it declares a map that is not valid";
        if (manifest.Settings is not { Count: <= MostSettings } settings || !settings.All(s => IsSetting(s, manifest))) return "it declares a setting that is not valid";
        if (manifest.Variables is not { Count: <= MostVariables } variables || !variables.All(IsVariable))
            return "it declares a sim variable that is not valid";
        if (Twice(variables.Select(v => v.Key)) || Twice(variables.Select(v => v.FixtureField))) return "it declares a sim variable twice";
        if (!IsProfile(manifest)) return "its aircraft profile is not valid";
        // An aircraft is data and asks for nothing.
        if (variables.Count > 0 && manifest.Kind != PluginKind.Aircraft && !asked.Contains(Capability.SimRead)) return "it declares a sim variable and does not ask to read the sim";
        if (manifest.Loopback is { } loopback && !IsLoopback(loopback, manifest)) return "it declares something to read on this PC that is not valid";
        if (manifest.Program is { } program && !IsProgram(program, manifest)) return "it declares a program that is not valid";
        if (manifest.Pipe is { } pipe && !IsPipe(pipe, manifest)) return "it declares a pipe that is not valid";
        if (manifest.File is { } file && !IsFile(file, manifest)) return "it declares a file beside its program that is not valid";
        if (manifest.Window is { } window && !IsWindow(window, manifest)) return "it declares a window that is not valid";
        if (manifest.ReportFile is { } reminder && !(manifest.Program is not null && IsReportFile(reminder))) return "it declares a file for its report that is not valid";
        if (manifest.SetupFiles is not { Count: <= MostFolders } files || !files.All(f => IsSetupFile(manifest.Id, f)) || Twice(files)) return "it declares a file of its setup that is not valid";
        if (manifest.Sites is not { Count: <= MostSites } sites || !sites.All(s => IsSite(s, manifest))) return "it declares an outside site that is not valid";
        if (SitesTwice(sites)) return "it declares an outside site twice";
        if (manifest.SignIn is { } signIn && !IsSignIn(signIn, manifest)) return "it declares a sign-in that is not valid";
        if (manifest.Planning is { } planning && !IsPlanning(planning, manifest)) return "it declares a planning page that is not valid";
        if (manifest.Help is { } help && !IsHelp(help, manifest)) return "it declares a help that is not valid";
        if (manifest.Filing is { } filing && !IsFiling(filing, manifest)) return "it declares a filing page that is not valid";
        if (manifest.Airline is { } airline && !IsAirline(airline, manifest)) return "it declares an airline's pages that are not valid";
        if (manifest.Routes is not { Count: <= MostRoutes } routes || !routes.All(IsRoute)) return "it declares a route that is not valid";
        if (Twice(routes.Select(r => r.Key)) || Twice(routes.Select(r => KeyOf(new(ClaimKind.Route, r.Path)).Name))) return "it declares a route twice";
        if (!settings.All(s => IsSwitched(s, manifest)) || settings.Where(s => s.Use is not null).GroupBy(s => s.Use).Any(g => g.Count() > 1)) return "it declares a switch that is not valid";
        if (manifest.Keeps is { } keeps && !IsKept(keeps)) return "it declares how long its answers are kept in a way that is not valid";
        return Twice(settings.Select(s => s.Key)) || Twice(settings.Select(s => s.Saved)) || Twice(settings.Select(s => s.Site)) ? "it declares a setting twice" : null;
    }
}
