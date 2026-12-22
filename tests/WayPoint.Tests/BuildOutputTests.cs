using System.Reflection;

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
}
