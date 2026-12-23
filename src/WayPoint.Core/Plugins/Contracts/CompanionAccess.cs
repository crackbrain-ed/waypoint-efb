namespace WayPoint.Core.Plugins.Contracts;

/// <summary>For <see cref="Capability.PipeOwn"/>: the one pipe the plugin's companion looks for. wayPoint opens it, for this Windows user only.</summary>
/// <param name="Name">Begins with "wayPoint-". The user's own id is put behind it.</param>
/// <param name="FirstLine">The longest first line in bytes. What may come after that, the answer to it says.</param>
public sealed record OwnPipe(string Name, int FirstLine);

/// <summary>
/// For <see cref="Capability.PluginFile"/>: the one file of wayPoint's that goes beside the plugin's program. The core puts it
/// there and takes it away, and only while that program is not running.
/// </summary>
/// <param name="File">Begins with "WayPoint." and is a library.</param>
/// <param name="ShippedIn">The folder beside wayPoint's program that holds it.</param>
/// <param name="Folder">The folder below the program's own that it goes to.</param>
public sealed record OwnFile(string File, string ShippedIn, string Folder);
