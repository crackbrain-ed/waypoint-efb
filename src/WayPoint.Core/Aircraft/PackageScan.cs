using System.Text;
using System.Text.RegularExpressions;

namespace WayPoint.Core.Aircraft;

public sealed record AircraftModel(string Folder, string? RequiredTags, string? Designator);
/// <summary>The names are untrusted text from the package: cleaned, and never logged.</summary>
public sealed record InstalledLivery(string Registration, AircraftModel Model)
{
    public string? Livery { get; init; }
    public string? Airline { get; init; }
    /// <summary>The three letters of the livery's own airline; null where it gives none.</summary>
    public string? AirlineCode { get; init; }
}
public enum ScanState { Looking, Read, NotFound, CantTell }
public sealed record InstalledAircraft(ScanState State, IReadOnlyList<InstalledLivery> Liveries)
{
    public static InstalledAircraft Of(ScanState state) => new(state, []);
}

/// <summary>Blocking; never throws except on cancel.</summary>
public interface IInstalledAircraft { InstalledAircraft Read(CancellationToken ct); }

/// <summary>Reads the installed aircraft from the sim's community packages. Read-only: nothing is created, written or deleted.</summary>
public static partial class PackageScan
{
    private const long MaxFile = 1_000_000;
    private const int MaxName = 80;

    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9-]{1,9}\z", RegexOptions.CultureInvariant)] private static partial Regex RegistrationShape();
    [GeneratedRegex(@"^[A-Z0-9]{2,4}\z", RegexOptions.CultureInvariant)] private static partial Regex DesignatorShape();

    [GeneratedRegex(@"^[A-Z]{3}\z", RegexOptions.CultureInvariant)] private static partial Regex AirlineShape();

    public static InstalledAircraft Read(string packagesRoot, CancellationToken ct) => Read(packagesRoot, ct, null);

    public static InstalledAircraft Read(string packagesRoot, CancellationToken ct, Action<string>? log)
    {
        var errors = new Dictionary<string, int>();
        void Skipped(Exception e) { errors[e.GetType().Name] = errors.GetValueOrDefault(e.GetType().Name) + 1; }

        try
        {
            // The root itself may be a link (a moved packages folder): everything is enumerated and compared under its final target.
            var root = Real(Path.GetFullPath(packagesRoot));
            var community = Directory.EnumerateDirectories(root).FirstOrDefault(d =>
                string.Equals(Path.GetFileName(d), "Community", StringComparison.OrdinalIgnoreCase));
            if (community is null || !Inside(root, community)) return InstalledAircraft.Of(ScanState.Read);
            var realRoot = root;

            var models = new List<(string Folder, string Dir)>();
            foreach (var package in Subdirectories(community, Skipped))
            {
                if (!Inside(realRoot, package)) continue;
                var sim = Subdirectories(package, Skipped).FirstOrDefault(d => Is(d, "SimObjects"));
                if (sim is null || !Inside(realRoot, sim)) continue;
                var airplanes = Subdirectories(sim, Skipped).Where(d => Is(d, "Airplanes")).Take(1).FirstOrDefault();
                if (airplanes is null || !Inside(realRoot, airplanes)) continue;
                foreach (var model in Subdirectories(airplanes, Skipped))
                    if (Inside(realRoot, model)) models.Add((Path.GetFileName(model), model));
            }

            // The designator is by model folder name, across packages.
            var designators = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (folder, dir) in models)
            {
                foreach (var rel in new[] { "config", Path.Combine("common", "config") })
                    if (Entered(realRoot, Path.Combine(dir, rel))
                        && Cfg.TryRead(realRoot, Path.Combine(dir, rel, "aircraft.cfg"), ct, Skipped) is { } cfg
                        && Designator(cfg) is { } d && !designators.ContainsKey(folder))
                        designators[folder] = d;
                if (Cfg.TryRead(realRoot, Path.Combine(dir, "aircraft.cfg"), ct, Skipped) is { } own
                    && Designator(own) is { } own2 && !designators.ContainsKey(folder))
                    designators[folder] = own2;
            }

            var liveries = new List<InstalledLivery>();
            foreach (var (folder, dir) in models)
            {
                designators.TryGetValue(folder, out var designator);
                if (Cfg.TryRead(realRoot, Path.Combine(dir, "aircraft.cfg"), ct, Skipped) is { } cfg)
                    foreach (var section in cfg.Sections.Where(s => s.Name.StartsWith("FLTSIM.", StringComparison.OrdinalIgnoreCase)))
                        if (Registration(section.Get("atc_id")) is { } reg)
                            liveries.Add(Named(new(reg, new(folder, section.Get("required_tags"), designator)), section));

                var liveryRoot = Path.Combine(dir, "liveries");
                foreach (var set in Entered(realRoot, liveryRoot) ? Subdirectories(liveryRoot, Skipped) : [])
                {
                    if (!Inside(realRoot, set)) continue;
                    foreach (var one in Subdirectories(set, Skipped))
                    {
                        if (!Inside(realRoot, one)) continue;
                        if (Cfg.TryRead(realRoot, Path.Combine(one, "livery.cfg"), ct, Skipped) is not { } livery) continue;
                        var fltsim = new[] { livery.Find("FLTSIM"), livery.Find("FLTSIM.0") }.FirstOrDefault(f => f?.Get("atc_id") is not null);
                        if (Registration(fltsim?.Get("atc_id")) is not { } reg) continue;
                        liveries.Add(Named(new(reg, new(folder, livery.Find("Selection")?.Get("required_tags"), designator)), fltsim!));
                    }
                }
            }
            if (errors.Count > 0) log?.Invoke("Package scan skipped " + string.Join(", ", errors.Select(e => $"{e.Value} x {e.Key}")));
            log?.Invoke($"Package scan found {liveries.Count} liveries in {models.Count} models");
            return new(ScanState.Read, liveries);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e)
        {
            log?.Invoke("Package scan failed: " + e.GetType().Name);
            return InstalledAircraft.Of(ScanState.CantTell);
        }
    }

    private static bool Is(string dir, string name) => string.Equals(Path.GetFileName(dir), name, StringComparison.OrdinalIgnoreCase);

    private static string? Registration(string? atc) =>
        atc?.Trim().ToUpperInvariant() is { } t && RegistrationShape().IsMatch(t) ? t : null;

    /// <summary>The names, from the section that gave the registration.</summary>
    private static InstalledLivery Named(InstalledLivery livery, Section section) => livery with
    {
        Livery = Name(section.Get("ui_variation")) ?? Name(section.Get("title")), Airline = Name(section.Get("atc_airline")),
        AirlineCode = section.Get("icao_airline")?.Trim().ToUpperInvariant() is { } code && AirlineShape().IsMatch(code) ? code : null,
    };

    /// <summary>Trimmed, without control characters and capped; blank and localisation keys are no name.</summary>
    private static string? Name(string? text)
    {
        var clean = new string((text ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length > MaxName) clean = clean[..(char.IsHighSurrogate(clean[MaxName - 1]) ? MaxName - 1 : MaxName)].TrimEnd();
        return clean.Length == 0 || clean.StartsWith("TT:", StringComparison.OrdinalIgnoreCase) ? null : clean;
    }

    private static string? Designator(Cfg cfg) =>
        cfg.Find("GENERAL")?.Get("icao_type_designator")?.Trim().ToUpperInvariant() is { } d && DesignatorShape().IsMatch(d) ? d : null;

    private static List<string> Subdirectories(string dir, Action<Exception> skipped)
    {
        try { return Directory.EnumerateDirectories(dir).Order(StringComparer.OrdinalIgnoreCase).ToList(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { if (e is not DirectoryNotFoundException) skipped(e); return []; }
    }

    private static string Real(string path)
    {
        var info = new DirectoryInfo(path);
        return (info.ResolveLinkTarget(true) ?? info).FullName.TrimEnd(Path.DirectorySeparatorChar);
    }

    /// <summary>A directory below a model that is entered only when it is missing or inside the root.</summary>
    private static bool Entered(string root, string dir) => !Directory.Exists(dir) || Inside(root, dir);

    private static bool Inside(string root, string dir) => Inside(root, new DirectoryInfo(dir));

    /// <summary>A reparse point is entered or opened only when its final target is inside the root.</summary>
    private static bool Inside(string root, FileSystemInfo info)
    {
        try
        {
            var target = info.LinkTarget is null ? info.FullName : Path.GetFullPath(info.ResolveLinkTarget(true)?.FullName ?? info.FullName);
            var r = root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return (target.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar).StartsWith(r, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private sealed class Section(string name)
    {
        public string Name { get; } = name;
        private readonly Dictionary<string, string> _keys = new(StringComparer.OrdinalIgnoreCase);
        public void Set(string key, string value) => _keys.TryAdd(key, value);
        public string? Get(string key) => _keys.GetValueOrDefault(key);
    }

    private sealed class Cfg(List<Section> sections)
    {
        public IReadOnlyList<Section> Sections { get; } = sections;
        public Section? Find(string name) => Sections.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

        public static Cfg? TryRead(string root, string path, CancellationToken ct, Action<Exception> skipped)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var info = new FileInfo(path);
                // Every folder between the root and the file is checked, so no caller can miss a link.
                for (var dir = info.Directory; dir is not null && dir.FullName.Length > root.Length; dir = dir.Parent)
                    if (!Inside(root, dir)) return null;
                if (!info.Exists || info.Length > MaxFile || !Inside(root, info)) return null;
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream, Encoding.UTF8, true);
                return Parse(reader.ReadToEnd());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                if (e is not FileNotFoundException and not DirectoryNotFoundException) skipped(e);
                return null;
            }
        }

        private static Cfg Parse(string text)
        {
            var list = new List<Section>();
            Section? current = null;
            foreach (var raw in text.Split('\n'))
            {
                var line = StripComment(raw.Trim('﻿', '\r', ' ', '\t'));
                if (line.Length == 0) continue;
                if (line[0] == '[' && line.EndsWith(']')) { current = new(line[1..^1].Trim()); list.Add(current); continue; }
                var eq = line.IndexOf('=');
                if (current is null || eq <= 0) continue;
                var value = line[(eq + 1)..].Trim();
                if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') value = value[1..^1];
                current.Set(line[..eq].Trim(), value);
            }
            return new(list);
        }

        private static string StripComment(string line)
        {
            var inQuote = false;
            for (var i = 0; i < line.Length; i++)
            {
                if (line[i] == '"') inQuote = !inQuote;
                else if (!inQuote && (line[i] == ';' || (line[i] == '/' && i + 1 < line.Length && line[i + 1] == '/'))) return line[..i].Trim();
            }
            return line.Trim();
        }
    }
}

/// <summary>The real list: the sim's own user config names the packages folder, which is then scanned.</summary>
public sealed class CommunityAircraft(string userCfg, Action<string> log) : IInstalledAircraft
{
    public InstalledAircraft Read(CancellationToken ct)
    {
        try
        {
            if (!File.Exists(userCfg)) return InstalledAircraft.Of(ScanState.NotFound);
            string? path = null;
            using (var stream = new FileStream(userCfg, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream))
                while (reader.ReadLine() is { } line)
                {
                    ct.ThrowIfCancellationRequested();
                    var m = Line.Match(line);
                    if (m.Success) { path = m.Groups[1].Value; break; }
                }
            if (path is null || !Path.IsPathFullyQualified(path) || !Directory.Exists(path))
                return InstalledAircraft.Of(ScanState.CantTell);
            return PackageScan.Read(path, ct, log);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e)
        {
            log("Installed aircraft not read: " + e.GetType().Name);
            return InstalledAircraft.Of(ScanState.CantTell);
        }
    }

    private static readonly Regex Line = new(@"^\s*InstalledPackagesPath\s+""([^""]*)""", RegexOptions.CultureInvariant);
}

/// <summary>The fake list: the scan on a given root.</summary>
public sealed class FixtureAircraft(string packagesRoot) : IInstalledAircraft
{
    public InstalledAircraft Read(CancellationToken ct) =>
        Directory.Exists(packagesRoot) ? PackageScan.Read(packagesRoot, ct) : InstalledAircraft.Of(ScanState.NotFound);
}
