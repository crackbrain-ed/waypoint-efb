using System.Collections.Immutable;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>What a plugin reads from its program on this PC's localhost. It is data: the core checks it and makes the address.</summary>
/// <param name="Port">The key of the plugin's own variable that holds the port.</param>
/// <param name="Paths">Written out in full, such as "/example/status". Nothing else is asked.</param>
public sealed record LoopbackAccess(string Port, ImmutableList<string> Paths);
