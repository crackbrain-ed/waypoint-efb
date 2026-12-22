using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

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

    [Fact]
    public void The_tablets_page_has_its_typeface_and_the_licence()
    {
        var made = new DirectoryInfo(Path.Combine(AppContext.BaseDirectory, "wwwroot", "tablet", "assets")).GetFiles()
            .Select(f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f.FullName)))).ToHashSet();
        var files = Directory.GetFiles(Path.Combine(Root(), "design-system", "fonts")).Where(f => Path.GetExtension(f) is ".woff2" or ".ttf" or ".txt").ToList();
        Assert.Equal(13, files.Count);
        foreach (var file in files)
            Assert.True(made.Contains(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))), Path.GetFileName(file));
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
