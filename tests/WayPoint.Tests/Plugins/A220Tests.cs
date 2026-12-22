using System.Text.RegularExpressions;
using WayPoint.Core.Aircraft;
using WayPoint.Core.Plugins;
using WayPoint.Core.Plugins.Contracts;
using WayPoint.Core.Session;
using WayPoint.Core.Sim;

namespace WayPoint.Tests.Plugins;

/// <summary>K11: the A220-300's profile: only what a file showed, and nothing of it on another aircraft.</summary>
public sealed class A220Tests
{
    private const string Brake = "a220-300.parkingBrakeSwitch", Pilot = "a220-300.autopilotMaster";
    private static AircraftProfile A220 => Support.Aircraft.All.Single(p => p.Id == "a220-300");

    private static SimSample On(string? model, params (string Key, double Value)[] own) =>
        Support.Ground() with { AtcModel = model, Declared = own.ToDictionary(o => o.Key, o => o.Value) };

    private static (AircraftReader Reader, List<string> Log) Reader()
    {
        var log = new List<string>();
        return (new(log.Add) { Profiles = Support.Aircraft }, log);
    }

    [Fact]
    public void It_holds_the_one_type_the_flap_names_and_the_brake()
    {
        Assert.Equal(("BCS3", KeyValuePair.Create("A220-300", "BCS3"), 0), (Assert.Single(A220.Match.IcaoTypes), Assert.Single(A220.Match.AtcModelEquals), A220.Match.TitleContains.Count));
        Assert.Equal(["0", "1", "2", "3", "4", "5"], A220.FlapNames);
        Assert.Equal(["L:A22X Parking Brake", "L:A22X AP Master"], A220.Variables.Select(v => v.Name));
        // K11.2b: the autopilot feeds no reading. K11.5: nothing is known not to be driven.
        Assert.Equal(KeyValuePair.Create("parkingBrake", new AircraftReading("parkingBrakeSwitch", 1) { ZeroCountsAfterOne = true }), Assert.Single(A220.Readings));
        Assert.Empty(A220.NotDriven);
        // K11.4: no other profile stands for a model text, and no other is noted.
        Assert.Equal(["a220-300"], Support.Aircraft.All.Where(p => !p.Match.AtcModelEquals.IsEmpty).Select(p => p.Id));
        Assert.Equal(["a220-300"], Support.Aircraft.All.Where(p => p.NoteChanges).Select(p => p.Id));
    }

    // Risk 1.

    private static bool Sourced(string? source) => source is not null && !Regex.IsMatch(source, @"not (confirmed|stated)|[A-Za-z]:\\|\\|AppData", RegexOptions.IgnoreCase)
        && Regex.IsMatch(source, @"^(integrations\.md, section \d+|The aircraft's file [\w]+\.(cfg|xml)|Any2GSX's plugin [\w.]+ \d+(\.\d+)+, manifest\.json)\b");

    [Fact]
    public void Every_entry_cites_the_file_it_was_read_in()
    {
        // The one no reading uses is for the note alone, and says what no file states of it.
        const string noted = "variables.autopilotMaster";
        Assert.DoesNotContain(A220.Readings.Values, r => r.From == "autopilotMaster");
        Assert.EndsWith(" Its unit and range are not stated: both were chosen for the note alone.", A220.Sources[noted]);
        Assert.All(AircraftProfileTests.Entries(A220).Where(e => e != noted), e => Assert.True(Sourced(A220.Sources.GetValueOrDefault(e)), e));
        Assert.All(new[] { null, "", "Heard of it", "integrations.md, section 31: not confirmed", "The aircraft's file Autopilot.xml: the unit is not stated", @"The aircraft's file aircraft.cfg in C:\Example" }, s => Assert.False(Sourced(s), s));
    }

    // K11.2, K11.4a, risks 3 and 4.

    [Theory]
    [InlineData("BCS3", "BCS3")]
    [InlineData("ATCCOM.AC_MODEL BCS3.0.text", "BCS3")]
    [InlineData("A220-300", "BCS3")]
    [InlineData(" A220-300 ", "BCS3")]
    [InlineData("A220-3000", null)]
    [InlineData("XA220-300", null)]
    [InlineData("A220-100", null)]
    [InlineData("A220 300", null)]
    [InlineData("a220-300", null)]
    [InlineData("A220-300<img src=x onerror=alert(1)>", null)]
    [InlineData("BCS1", "BCS1")]
    public void The_type_is_read_from_both_whole_texts_and_from_no_other(string model, string? type)
    {
        using var rig = new Rig();
        rig.Connect().Run(2, _ => On(model) with { AtcId = "X-EXMP", FlapsIndex = 2 });
        // Everything that takes a type takes this one: the flight's values, what Start offers and the flap names.
        Assert.Equal(type, AircraftText.AircraftType(rig.Session.AircraftProfiles.Model(model)).Value);
        Assert.Equal((type, type is null ? AircraftText.NotUsable : null), (rig.Now.Flight!.Values.AircraftType.Value, rig.Now.Flight.Values.AircraftType.Reason));
        Assert.Equal((type == "BCS3" ? "2" : null, type == "BCS3" ? null : "noNames"), ((string?)rig.Now.Values["flapName"].Value, rig.Now.Values["flapName"].Reason));
        if (type is null) Assert.Equal(model, rig.Session.AircraftProfiles.Model(model));
    }

    // K11.3, K11.4c.

    [Fact]
    public void Each_flap_position_has_its_own_number()
    {
        var facts = Support.Aircraft.Facts("A220-300", "Any livery");
        Assert.Equal(["0", "1", "2", "3", "4", "5"], Enumerable.Range(0, facts.FlapNames!.Count).Select(i => facts.FlapNames[i]));
        Assert.Equal(["a220-300"], facts.Matched.Select(m => m.Profile.Id));
    }

    // K11.2a, risk 6.

    [Fact]
    public void The_brake_says_released_only_after_it_said_set_in_this_flight()
    {
        var (reader, _) = Reader();
        bool? Read(double? value) => reader.Read(value is { } v ? On("BCS3", (Brake, v)) : On("BCS3")).ParkingBrakeSet;
        Assert.Equal<bool?>([null, true, false, null, null, null, null, false], [Read(0), Read(1), Read(0), Read(2), Read(-1), Read(0.5), Read(null), Read(0)]);
        reader.Forget();
        Assert.Null(Read(0));

        // In a flight: another one loaded, and the sim's own 1 beside it.
        using var rig = new Rig();
        var seen = new List<bool?>();
        void Fly(double value, bool? stock = null)
        {
            var sample = On("A220-300", (Brake, value)) with { ParkingBrakeSet = stock };
            rig.Run(1, _ => sample);
            seen.Add(Held(rig.Session));
        }
        rig.Connect();
        Fly(0); Fly(1); Fly(0); Fly(0, true);
        rig.Load();
        Fly(0);
        Assert.Equal<bool?>([null, true, false, true, null], seen);
    }

    /// <summary>The sample the session holds: what the brake's readers are given.</summary>
    private static bool? Held(FlightSession session) =>
        ((SimSample)typeof(FlightSession).GetField("_sample", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(session)!).ParkingBrakeSet;

    // Risk 5.

    [Theory]
    [InlineData("A320")]
    [InlineData("XTWN")]
    [InlineData("A220-100")]
    [InlineData(null)]
    public void On_another_aircraft_its_variables_change_nothing(string? model)
    {
        var (reader, log) = Reader();
        var read = reader.Read(On(model, (Brake, 1), (Pilot, 1)) with { AutopilotMaster = false, FlapsIndex = 1 });
        Assert.Equal((null, false, 0), (read.ParkingBrakeSet, read.AutopilotMaster, read.Declared.Count));
        Assert.DoesNotContain(log, l => l.Contains("L:"));
    }

    // K11.5, risk 7: what the sim refuses is lost alone, and the sim's own brake goes on by its own rule.

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, true)]
    public void With_its_name_refused_the_brake_follows_the_sim_s_own(double stock, bool? set)
    {
        var (reader, _) = Reader();
        var a = new SampleAssembler(Support.Declared);
        a.SetText(SimField.AtcModel, "BCS3");
        a.RejectDeclared(Brake);
        a.SetDeclared(Brake, 1, Support.At(0));
        a.SetDeclared(Pilot, 1, Support.At(0));
        a.SetDeclared("gsx.boarding", 5, Support.At(0));
        a.Set(SimField.ParkingBrake, stock, Support.At(0));
        SimSample? done = null;
        foreach (var v in SimVariables.All.Where(v => v is { Unit: not null, Optional: false, Peak: false })) done = a.Set(v.Field, 1, Support.At(0)) ?? done;
        var read = reader.Read(done!);
        Assert.Equal((set, 5, 1, 1d), (read.ParkingBrakeSet, read.Whole("gsx.boarding"), read.FlapsIndex, read.Latitude));
        Assert.Equal([Pilot, "gsx.boarding"], read.Declared.Keys.Order(StringComparer.Ordinal));
    }

    // K11.6, risk 8.

    [Fact]
    public void Its_changes_are_noted_and_the_note_feeds_nothing()
    {
        var (reader, log) = Reader();
        SimSample At(double brake, double pilot, int flaps) => On("A220-300", (Brake, brake), (Pilot, pilot)) with { FlapsIndex = flaps, AircraftTitle = "Example Air X-EXMP", AtcId = "X-EXMP", AtcFlightNumber = "101" };
        reader.Read(At(1, 0, 0));
        reader.Read(At(1, 0, 0));
        var read = reader.Read(At(1, 1, 2));
        Assert.Null(read.AutopilotMaster);
        Assert.Equal(["ATC MODEL is \"A220-300\"", "L:A22X Parking Brake is 1", "L:A22X AP Master is 0", "FLAPS HANDLE INDEX is 0", "L:A22X AP Master is 1", "FLAPS HANDLE INDEX is 2"],
            log.Where(l => l.StartsWith("a220-300: ")).Select(l => l["a220-300: ".Length..]));
        Assert.DoesNotContain(log, l => l.Contains("X-EXMP") || l.Contains("Example Air") || l.Contains("101") || l.Contains('\\'));

        // The same flight with the lamp's variable at 0 and at 1 answers the same.
        string Snapshot(double pilot)
        {
            using var rig = new Rig();
            rig.Connect().Run(5, _ => At(1, pilot, 2));
            return System.Text.Json.JsonSerializer.Serialize(rig.Now.Values, WayPoint.Core.Session.Snapshot.Json);
        }
        Assert.Equal(Snapshot(0), Snapshot(1));
        Assert.DoesNotContain("A22X", Snapshot(1));
    }

    /// <summary>The model text is written only while it matches, and nothing matches that is long or holds a line break.</summary>
    [Fact]
    public void No_text_of_the_sim_s_can_forge_or_flood_a_line()
    {
        string[] odd =
        [
            "A220-300\n2026-01-10T10:00:00Z forged", "BCS3\r\nforged", "ATCCOM.AC_MODEL BCS3\nforged.0.text", "ATCCOM.AC_MODEL BCS3.0.text\nforged",
            "A220-300" + new string('x', 5000), "ATCCOM.AC_MODEL " + new string('B', 5000) + ".0.text",
        ];
        foreach (var model in odd)
        {
            var (reader, log) = Reader();
            reader.Read(On(model, (Pilot, 1)) with { AircraftTitle = "Example\nforged" });
            Assert.Empty(log);
        }
        // Those that match give one short line each, whatever stands around them and in the title.
        foreach (var model in new[] { "\r\n A220-300\n", "BCS3\n", "ATCCOM.AC_MODEL BCS3.0.text\n" })
        {
            var (reader, log) = Reader();
            reader.Read(On(model) with { AircraftTitle = "Example\nforged" });
            Assert.Equal($"a220-300: ATC MODEL is \"{model.Trim()}\"", log[1]);
            Assert.All(log, l => Assert.True(l.Length <= 80 && !l.Any(char.IsControl), l));
        }
    }

    [Fact]
    public void A_flight_has_at_most_200_lines_and_the_next_begins_anew()
    {
        var (reader, log) = Reader();
        int Noted() => log.Count(l => l.StartsWith("a220-300: "));
        for (var i = 0; i < 1000; i++) reader.Read(On("BCS3", (Pilot, i % 2)));
        // With the line that says which profile matches.
        Assert.Equal((199, 200), (Noted(), log.Count));
        reader.Forget();
        reader.Read(On("BCS3", (Pilot, 1)));
        Assert.Equal(201, Noted());
        // Which profiles match is said anew at each change: a text that flips can't flood the log either.
        for (var i = 0; i < 1000; i++) reader.Read(On(i % 2 == 0 ? "BCS3" : "A320"));
        Assert.Equal(400, log.Count);
    }
}
