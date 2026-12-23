using WayPoint.Plugins.One;

namespace WayPoint.Plugins.Two;

// Each class reaches into another plugin's folder in one way.

public static class Calls
{
    public static object Run() => ReadsFile.Run();
}

public sealed class Holds
{
    public List<Kept>? Field;
}

public sealed class Inherits : Base;

public sealed class Takes
{
    public void Run(Kept[] kept) { }
}

public sealed class Bound<T> where T : Base;

[Mark]
public sealed class Marked;

public sealed class Names
{
    public static object Run() => typeof(Kept);
}
