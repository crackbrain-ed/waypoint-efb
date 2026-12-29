using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;

namespace WayPoint.Tests.Net;

/// <summary>Reads out of the built program which words a method holds, and which methods make a record.</summary>
internal static class Sent
{
    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes).GetFields().Select(f => f.GetValue(null)).OfType<OpCode>().ToDictionary(c => c.Value);

    private static readonly ILookup<string, MethodBase> Methods = Named.Program.SelectMany(a => a.GetTypes())
        .SelectMany(t => t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly).OfType<MethodBase>())
        .ToLookup(Name);

    /// <summary>"Type.Method"; what the compiler makes of a method's lambdas, local functions and steps counts as that method.</summary>
    private static string Name(MethodBase method)
    {
        var (type, name) = (method.DeclaringType!, method.Name);
        while (type.Name.Contains('<'))
        {
            if (Regex.Match(type.Name, "^<([^>]+)>") is { Success: true } made) name = made.Groups[1].Value;
            type = type.DeclaringType ?? typeof(object);
        }
        if (Regex.Match(name, "^<([^>]+)>") is { Success: true } inner) name = inner.Groups[1].Value;
        return $"{Named.Plain(type)}.{Regex.Replace(name, "^(get|set|init)_", "")}";
    }

    private static readonly Dictionary<MethodBase, (IReadOnlyList<string> Words, IReadOnlyList<MethodBase> Calls)> Read = [];

    private static (IReadOnlyList<string> Words, IReadOnlyList<MethodBase> Calls) In(MethodBase method)
    {
        if (Read.TryGetValue(method, out var known)) return known;
        List<string> words = [];
        List<MethodBase> calls = [];
        var il = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        Type[] of = method.DeclaringType is { IsGenericType: true } t ? t.GetGenericArguments() : [], own = method.IsGenericMethod ? method.GetGenericArguments() : [];
        for (var at = 0; at < il.Length;)
        {
            var code = Codes[il[at] == 0xFE ? (short)(0xFE00 | il[at + 1]) : il[at]];
            at += code.Size;
            if (code.OperandType == OperandType.InlineString) words.Add(method.Module.ResolveString(BitConverter.ToInt32(il, at)));
            if (code.OperandType == OperandType.InlineMethod && method.Module.ResolveMethod(BitConverter.ToInt32(il, at), of, own) is { } called) calls.Add(called);
            at += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, at),
                _ => 4,
            };
        }
        return Read[method] = (words, calls);
    }

    /// <summary>Every text a method holds that is one word.</summary>
    public static IReadOnlySet<string> Words(string method) => Of(method).SelectMany(m => In(m).Words).Where(w => Regex.IsMatch(w, "^[A-Za-z][A-Za-z0-9-]+$")).ToHashSet();

    public static bool Any(string method) => Of(method).Any();

    private static IEnumerable<MethodBase> Of(string method) => Methods.Where(g => g.Key == method || g.Key.EndsWith("." + method, StringComparison.Ordinal)).SelectMany(g => g);

    /// <summary>The methods that make the record, or set that property of it.</summary>
    public static IReadOnlyList<string> Makers(Type record, string property) => [.. Methods.Where(g => !g.Key.StartsWith(Named.Plain(record) + ".", StringComparison.Ordinal)
        && g.Any(m => In(m).Calls.Any(c => c.DeclaringType == record && (c.IsConstructor && c.GetParameters().Any(p => p.Name == property) || c.Name == "set_" + property)))).Select(g => g.Key).Order(StringComparer.Ordinal)];
}
