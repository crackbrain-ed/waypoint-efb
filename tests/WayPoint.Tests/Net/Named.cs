using System.Reflection;

namespace WayPoint.Tests.Net;

/// <summary>Finds what the state table names in the code: "Type", "Type.Member", or with as much of the namespace as tells two apart.</summary>
internal static class Named
{
    public static readonly IReadOnlyList<Assembly> Program = [typeof(global::WayPoint.Core.Session.Snapshot).Assembly, typeof(global::WayPoint.App.SessionWorker).Assembly, typeof(global::WayPoint.Plugins.Scenarios).Assembly];

    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    private static readonly ILookup<string, Type> Types = Program.Append(typeof(Named).Assembly).SelectMany(a => a.GetTypes())
        .Where(t => !t.Name.Contains('<')).ToLookup(t => Plain(t).Split('.')[^1]);

    /// <summary>With a dot for each nesting, and without the mark of a generic type.</summary>
    public static string Plain(Type type) => System.Text.RegularExpressions.Regex.Replace(type.FullName!.Replace('+', '.'), "`[0-9]+", "");

    /// <returns>The one type or member of that name; null for none and for several.</returns>
    public static MemberInfo? Find(string name)
    {
        if (TypeOf(name) is { } type) return type;
        var dot = name.LastIndexOf('.');
        return dot > 0 && TypeOf(name[..dot]) is { } of ? of.GetMember(name[(dot + 1)..], Any).FirstOrDefault() : null;
    }

    public static Type? TypeOf(string name) =>
        Types[name.Split('.')[^1]].Where(t => Plain(t) == name || Plain(t).EndsWith("." + name, StringComparison.Ordinal)).ToList() is [var one] ? one : null;

    // What it takes is left out: a default stands without it.
    private static object Made(Type type)
    {
        var made = type.GetConstructors()[0];
        return made.Invoke(new object?[made.GetParameters().Length]);
    }

    /// <summary>A time the program goes by: a fixed one, one of a record's defaults, or, as "Type.Method(word)", one asked for by a word.</summary>
    public static TimeSpan? Time(string name)
    {
        var word = name.EndsWith(')') ? name[(name.IndexOf('(') + 1)..^1] : null;
        return Find(word is null ? name : name[..name.IndexOf('(')]) switch
        {
            FieldInfo f when f.FieldType == typeof(TimeSpan) && f.IsStatic => (TimeSpan)f.GetValue(null)!,
            PropertyInfo p when p.PropertyType == typeof(TimeSpan) => (TimeSpan)p.GetValue(p.GetMethod!.IsStatic ? null : Made(p.DeclaringType!))!,
            MethodInfo m when m.ReturnType == typeof(TimeSpan) && m.IsStatic && word is not null => (TimeSpan)m.Invoke(null, [word])!,
            _ => null,
        };
    }
}
