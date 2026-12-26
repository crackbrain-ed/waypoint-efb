using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace WayPoint.Tests;

public class BuildOutputTests
{
    internal static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WayPoint.slnx"))) root = root.Parent;
        return root!.FullName;
    }

    internal static bool PluginBuilt() =>
        typeof(BuildOutputTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "VPilotPluginIncluded").Value == "true";

    /// <summary>The app's own build output: the newest exe under its bin folder.</summary>
    internal static string AppFolder() => Path.GetDirectoryName(
        Directory.EnumerateFiles(Path.Combine(Root(), "src", "WayPoint.App", "bin"), "WayPoint.App.exe", SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc).First())!;

    [Fact]
    public void The_vPilot_plugin_is_beside_the_exe()
    {
        var built = PluginBuilt();
        foreach (var folder in new[] { AppFolder(), AppContext.BaseDirectory })
        {
            var dll = Path.Combine(folder, "vpilot-plugin", "WayPoint.VPilotPlugin.dll");
            Assert.True(File.Exists(dll) == built,
                built ? $"vPilot's API is here, so {dll} must exist." : $"vPilot's API is not here, so no stale plugin may stand at {dll}.");
        }
    }

    [Fact]
    public void The_page_has_its_manifest_and_icons()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        Assert.True(File.Exists(Path.Combine(root, "manifest.webmanifest")));
        foreach (var icon in new[] { "waypoint-192.png", "waypoint-512.png", "waypoint-maskable-512.png", "apple-touch-icon.png" })
            Assert.True(File.Exists(Path.Combine(root, "icons", icon)), icon);
    }

    [Theory]
    [InlineData("assets")]
    [InlineData("tablet/assets")]
    public void Both_pages_have_the_typeface_and_its_licence(string folder)
    {
        var made = new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "wwwroot", folder)).GetFiles();
        foreach (var name in new[] { "B612-Regular.ttf", "B612-Bold.ttf", "OFL.txt" })
        {
            var hash = SHA256.HashData(File.ReadAllBytes(Path.Combine(Root(), "design-system", "line", "fonts", name)));
            Assert.Single(made, f => f.Extension == Path.GetExtension(name) && SHA256.HashData(File.ReadAllBytes(f.FullName)).SequenceEqual(hash));
        }
        // And no other: the typeface of the pages before went with them.
        Assert.Equal(3, made.Count(f => f.Extension is ".ttf" or ".woff" or ".woff2" or ".otf" or ".txt"));
    }

    [Theory]
    [InlineData("assets")]
    [InlineData("tablet/assets")]
    public void Nothing_of_the_pages_before_is_shipped(string folder)
    {
        var made = new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "wwwroot", folder)).GetFiles().Where(f => f.Extension is ".css" or ".js").ToList();
        Assert.Contains(made, f => File.ReadAllText(f.FullName).Contains(".wl-button", StringComparison.Ordinal));
        // Their classes, their sprite and their address.
        Assert.All(made, f => Assert.DoesNotMatch(@"\.(wp|fx|ol|ix)-[a-z]|[""'`#]i-stage-|look=old|Geist", File.ReadAllText(f.FullName)));
        Assert.Empty(new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "wwwroot")).GetFiles("*", SearchOption.AllDirectories)
            .Where(f => f.Name is "gallery.html" or "gallery.js" or "components.css" or "flight.css" or "insights.css" or "icons.js"));
    }

    /// <summary>The files a build does not watch: after a change in one the page would stay as it was.</summary>
    private static string[] NotWatched(IEnumerable<string> files, string watched)
    {
        var patterns = watched.Split(';').Select(p => "^" + Regex.Escape(p.Trim().Replace('\\', '/')).Replace(@"\*\*/", "(.*/)?").Replace(@"\*\*", ".*").Replace(@"\*", "[^/]*") + "$").ToList();
        return [.. files.Where(f => !patterns.Any(p => Regex.IsMatch(f, p)))];
    }

    [Fact]
    public void A_changed_file_of_the_design_system_builds_the_page_again()
    {
        const string design = "$(MSBuildThisFileDirectory)../../design-system/";
        var watched = string.Join(';', XDocument.Load(Path.Combine(Root(), "src", "WayPoint.App", "WayPoint.App.csproj")).Descendants("WebSource").Select(s => s.Attribute("Include")!.Value));
        var imported = Regex.Matches(File.ReadAllText(Path.Combine(Root(), "src", "web", "src", "main.tsx")), @"'(?:\.\./)+design-system/([^']+)'").Select(m => design + m.Groups[1].Value).ToList();
        Assert.Contains(design + "line/line.css", imported);
        Assert.Contains(design + "skylines.js", imported);
        var system = Path.Combine(Root(), "design-system");
        var whole = new[] { "line", "app-icons" }.SelectMany(d => Directory.EnumerateFiles(Path.Combine(system, d), "*", SearchOption.AllDirectories)).Select(f => design + Path.GetRelativePath(system, f).Replace('\\', '/')).ToList();
        Assert.Contains(design + "line/components/button.css", whole);
        Assert.Contains(design + "app-icons/gsx.svg", whole);

        Assert.Empty(NotWatched([.. imported, .. whole], watched));

        // A list without a script and without a folder is found out.
        const string before = design + "line/*.css;" + design + "wallpapers/**/*.svg;" + design + "app-icons/**";
        Assert.Equal([design + "line/components/button.css", design + "skylines.js"],
            NotWatched([design + "line/line.css", design + "line/components/button.css", design + "skylines.js", design + "wallpapers/a.svg", design + "wallpapers/aircraft/a320.svg", design + "app-icons/gsx.svg"], before));
    }

    [Theory]
    [InlineData("waypoint-efb-tablet")]
    [InlineData("waypoint-toolbar")]
    public void The_sims_packages_are_beside_the_exe_whole_and_with_the_programs_version(string name)
    {
        var folder = Path.Combine(AppFolder(), "tablet-package", name);
        using var list = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "tablet", "package-files.json")));
        var listed = list.RootElement.GetProperty("packages").EnumerateArray()
            .Single(p => p.GetProperty("folder").GetString() == name).GetProperty("files").EnumerateArray().Select(f => f.GetString()!);
        var files = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToList();
        Assert.Equal(listed.Order(StringComparer.Ordinal), files.Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).Order(StringComparer.Ordinal));

        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "manifest.json")));
        Assert.Equal("wayPoint", manifest.RootElement.GetProperty("creator").GetString());
        Assert.Equal(FileVersionInfo.GetVersionInfo(Path.Combine(AppFolder(), "WayPoint.App.exe")).FileVersion, manifest.RootElement.GetProperty("package_version").GetString());
        using var layout = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "layout.json")));
        Assert.All(layout.RootElement.GetProperty("content").EnumerateArray(), f =>
            Assert.Equal(new FileInfo(Path.Combine(folder, f.GetProperty("path").GetString()!)).Length, f.GetProperty("size").GetInt64()));

        var personal = new[] { Environment.UserName, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), Root() };
        Assert.All(files, f => Assert.DoesNotContain(personal, p => File.ReadAllText(f).Replace("\\\\", "\\").Replace('/', '\\').Contains(p, StringComparison.OrdinalIgnoreCase)));
    }
}
