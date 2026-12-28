using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using WayPoint.Core.Session;

namespace WayPoint.Tests.Net;

public sealed class StateTableTests
{
    private static readonly StateTable Table = StateTable.Read(StateTable.Text());

    [Fact]
    public void Every_place_in_the_code_that_a_state_names_is_there()
    {
        None(Table.States.SelectMany(s => s.Code.Where(c => Named.Find(c) is null).Select(c => $"\"parts\", {s.Key}: its \"code\" names {c}, which is no one type or member")));
        Assert.Null(Named.Find("BookingAt.NoSuchStep"));
        Assert.Null(Named.Find("Went"));
    }

    [Fact]
    public void Every_stand_in_that_is_named_is_there()
    {
        static bool There(string name) => name.StartsWith("run: ", StringComparison.Ordinal)
            || (name.StartsWith("fixtures/", StringComparison.Ordinal) ? File.Exists(Path.Combine(AppContext.BaseDirectory, name)) : Named.Find(name) is not null);
        None(Table.States.Where(s => s.StandIn != StateTable.Missing && !There(s.StandIn)).Select(s => $"\"parts\", {s.Key}: its \"standIn\" names {s.StandIn}, which is not there"));
        None(Table.Needs.Keys.Where(t => Table.States.All(s => s.Needs != t)).Select(t => $"\"needs\": no state needs {t}"));
    }

    [Fact]
    public void Every_state_the_program_can_name_is_in_the_table()
    {
        List<string> wrong = [];
        foreach (var (name, members) in Table.Enums)
        {
            if (Named.TypeOf(name) is not { } type) { wrong.Add($"\"enums\": {name} is no type any more"); continue; }
            wrong.AddRange(Members(type).Except(members.Keys).Select(m => $"{name}.{m} is new: add it to \"enums\" under {name}, with its state or \"passes\""));
            wrong.AddRange(members.Keys.Except(Members(type)).Select(m => $"\"enums\": {name} has no {m} any more"));
        }
        // An enum or a union nobody has looked at yet: it is mapped, or said to be no state, with the reason.
        var all = Named.Program.SelectMany(a => a.GetTypes()).Where(t => !t.IsNestedPrivate && (t.IsEnum || IsUnion(t))).Select(Named.Plain).ToHashSet();
        wrong.AddRange(all.Except(Table.Enums.Keys).Except(Table.NoStates.Keys).Select(n => $"{n} is new: add it to \"enums\" with a state for each member, or to \"noStates\" with the reason"));
        wrong.AddRange(Table.NoStates.Keys.Except(all).Select(n => $"\"noStates\": {n} is gone"));
        None(wrong);
    }

    [Fact]
    public void Every_word_a_field_may_hold_is_one_of_the_programs()
    {
        var fields = Fields(typeof(Snapshot), "", null, "", []).DistinctBy(f => f.At).ToDictionary(f => f.At);
        string[] kinds = ["state", "why", "reason", "kind", "step", "heldFor", "outcome", "verdict", "of", "status", "at", "phase", "window", "ifGone"];

        List<string> wrong = [.. Table.Words.Keys.Concat(Table.OpenWords.Keys).Except(fields.Keys).Select(f => $"\"words\" or \"openWords\": {f} is not in the snapshot any more")];
        wrong.AddRange(fields.Keys.Where(f => kinds.Contains(f.Split('.')[^1])).Except(Table.Words.Keys).Except(Table.OpenWords.Keys)
            .Select(f => $"{f} is a new field: add its words to \"words\", or what it holds to \"openWords\""));
        foreach (var (name, sender) in Table.Senders)
        {
            if (!Sent.Any(name)) { wrong.Add($"\"senders\": {name} is no method any more"); continue; }
            wrong.AddRange(sender.Sends.Except(Table.Words.Keys).Select(f => $"\"senders\", {name}: {f} has no \"words\""));
            var known = sender.Sends.Where(Table.Words.ContainsKey).SelectMany(Said).ToHashSet();
            wrong.AddRange(Sent.Words(name).Except(known).Except(sender.Besides)
                .Select(w => $"{name} says \"{w}\": add it to \"words\" of the field that gets it ({string.Join(", ", sender.Sends)}), or to \"besides\" of {name} in \"senders\""));
            wrong.AddRange(sender.Besides.Except(Sent.Words(name)).Select(w => $"\"senders\", {name}: it says no \"{w}\" any more, take it out of \"besides\""));
        }
        foreach (var (field, words) in Table.Words.Where(w => fields.ContainsKey(w.Key)))
        {
            var from = Table.Senders.Where(s => s.Value.Sends.Contains(field)).Select(s => s.Key).ToList();
            wrong.AddRange(Sent.Makers(fields[field].Of, fields[field].Property).Where(m => !from.Any(f => m.EndsWith("." + f, StringComparison.Ordinal)))
                .Select(m => $"{m} makes {field}: add it to \"senders\""));
            var said = from.SelectMany(Sent.Words).ToHashSet();
            wrong.AddRange(words.Where(w => w.EndsWith(".*", StringComparison.Ordinal) ? Named.TypeOf(w[..^2]) is not { IsEnum: true } : !said.Contains(w))
                .Select(w => $"\"words\", {field}: none of its \"senders\" says \"{w}\""));
        }
        None(wrong);
    }

    [Fact]
    public void Every_limit_of_a_wait_is_the_programs_own()
    {
        None(Table.Waits.Where(w => w.Value.Seconds is { } s ? Named.Time(w.Value.Limit)?.TotalSeconds != s : Named.Find(w.Value.Limit) is null).Select(w => $"\"waits\", {w.Key}: not {w.Value.Seconds?.ToString() ?? "there"} by {w.Value.Limit}"));
    }

    [Theory]
    [InlineData("neither seen nor", "seen", null)]
    [InlineData("neither seen nor", "seen", "\"on a flight\"")]
    [InlineData("a missing stand-in, and not what makes it", "needs", null)]
    [InlineData("a missing stand-in, and not what makes it", "needs", "\"somebody\"")]
    [InlineData("neither at the start nor during", "during", "false")]
    [InlineData("stands twice", "id", "\"none\"")]
    [InlineData("are not those of \"starts\"", "start", "false")]
    public void A_table_that_says_too_little_is_refused(string says, string field, string? value) => Refused(says, t =>
    {
        var gone = t["parts"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == "booking")!["states"]!.AsArray().Single(s => s!["id"]!.GetValue<string>() == "gone")!.AsObject();
        if (field == "during") gone["start"] = false;
        if (field == "needs") (gone["standIn"], gone["needs"]) = ("missing", "the runner");
        if (value is null) gone.Remove(field); else gone[field] = JsonNode.Parse(value);
    });

    [Fact]
    public void Every_case_stands_somewhere()
    {
        if (KnownFaults.Folder is { } folder) None(CaseList.Read(File.ReadAllText(Path.Combine(folder, CaseList.File))).Wrong(Table));
    }

    [Theory]
    [InlineData("\"a\"", "\"a\"", "")]
    [InlineData("\"every\": [\"a\", \"b\"]", "\"every\": []", "it lists no case, a is no case, b is no case")]
    [InlineData("[\"a\"]", "[]", "a stands nowhere")]
    [InlineData("[\"a\"]", "[\"a\", \"c\"]", "c is no case")]
    [InlineData("[\"a\"]", "[\"a\", \"b\"]", "b has a state and a reason for none")]
    [InlineData("booking.open", "booking.lost", "names booking.lost, which the table lacks")]
    [InlineData("\"example\"", "\" \"", "b has no reason")]
    public void A_list_of_cases_that_leaves_one_out_is_refused(string part, string by, string says) =>
        Assert.Equal(says, string.Join(", ", CaseList.Read("""{ "every": ["a", "b"], "states": { "booking.open": ["a"] }, "without": { "b": "example" } }""".Replace(part, by, StringComparison.Ordinal)).Wrong(Table)));

    [Fact]
    public void A_refusal_of_a_start_holds_for_the_start_alone()
    {
        Assert.False(Table.MayStartWith("waypoint.fresh", "booking.pressed"));
        Assert.True(Table.MayMeet("waypoint.fresh", "booking.pressed"));
        Assert.False(Table.MayMeet("progTracker.missing", "pegasus.tracking"));
    }

    [Fact]
    public void A_table_that_names_a_state_it_lacks_is_refused()
    {
        Refused("a pair names booking.lost", t => t["never"]!.AsArray().Add(JsonNode.Parse("""{ "a": ["booking.lost"], "b": ["plan.new"], "why": "it is not there" }""")));
        Refused("a pair names bookings.*", t => t["never"]!.AsArray().Add(JsonNode.Parse("""{ "a": ["bookings.*"], "b": ["plan.new"], "why": "it is not there" }""")));
        Refused("is booking.lost, which the table lacks", t => t["enums"]!["WayPoint.Core.Booking.BookingAt"]!["Moved"] = "booking.lost");
        Refused("its default is no start state", t => t["parts"]!.AsArray().Single(p => p!["id"]!.GetValue<string>() == "booking")!["default"] = "lost");
    }

    // Names all of them: one run is then enough to put the table right.
    private static void None(IEnumerable<string> wrong) => Assert.True(wrong.ToList() is var all && all.Count == 0, $"In {StateTable.Where}:\n{string.Join("\n", all)}");

    private static void Refused(string says, Action<JsonNode> change)
    {
        var table = JsonNode.Parse(StateTable.Text())!;
        change(table);
        Assert.Contains(says, Assert.Throws<InvalidDataException>(() => StateTable.Read(table.ToJsonString())).Message);
    }

    private static bool IsUnion(Type type) => type is { IsClass: true, IsAbstract: true, IsSealed: false } && Cases(type).Any();
    private static IEnumerable<Type> Cases(Type type) =>
        type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).Where(n => n.BaseType is { } b && (b.IsGenericType ? b.GetGenericTypeDefinition() : b) == type);
    private static IEnumerable<string> Members(Type type) => type.IsEnum ? Enum.GetNames(type) : Cases(type).Select(c => c.Name);

    /// <summary>The words of a field; "Enum.*" is each of its members, as they are sent.</summary>
    private static IEnumerable<string> Said(string field) => Table.Words[field].SelectMany(w =>
        w.EndsWith(".*", StringComparison.Ordinal) && Named.TypeOf(w[..^2]) is { IsEnum: true } of ? Enum.GetNames(of).Select(JsonNamingPolicy.CamelCase.ConvertName) : [w]);

    /// <summary>Every text the snapshot sends, by its place in what is sent: "[]" for each of a list, ".*" for each of a dictionary; with the record that holds it.</summary>
    private static IEnumerable<(string At, Type Of, string Property)> Fields(Type type, string at, Type? of, string property, HashSet<Type> above)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string)) return [(at, of!, property)];
        if (type.GetInterfaces().Append(type).FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>)) is { } map)
            return Fields(map.GetGenericArguments()[1], at + ".*", of, property, above);
        if (type.GetInterfaces().Append(type).FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>)) is { } list)
            return Fields(list.GetGenericArguments()[0], at + "[]", of, property, above);
        if (type.IsEnum || type.Namespace?.StartsWith("WayPoint", StringComparison.Ordinal) != true || above.Contains(type)) return [];
        return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetCustomAttribute<JsonIgnoreAttribute>() is not { Condition: JsonIgnoreCondition.Always } && p.GetCustomAttribute<JsonExtensionDataAttribute>() is null)
            .SelectMany(p => Fields(p.PropertyType, $"{at}.{p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? JsonNamingPolicy.CamelCase.ConvertName(p.Name)}".TrimStart('.'), type, p.Name, [.. above, type]));
    }
}
