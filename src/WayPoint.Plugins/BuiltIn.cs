using WayPoint.Core.Plugins.Contracts;

namespace WayPoint.Plugins;

/// <summary>The plugins this wayPoint was built with. A plugin comes with a new wayPoint and in no other way: nothing is looked for or loaded.</summary>
public static class BuiltIn
{
    public static IReadOnlyList<Func<IPlugin>> All { get; } = [];
}
