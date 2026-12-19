using WayPoint.Core.Aircraft;

namespace WayPoint.Tests;

public sealed class AircraftMemoryTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly List<string> _log = [];
    public void Dispose() => _folder.Dispose();
    private AircraftMemoryFile File_() => new(_folder.Path, _log.Add);
    private static StartRemembered Added(string type = "XTWN", string? model = null) => new(new("X-EXMP", type), "XMP123", model);

    [Fact]
    public void A_picked_type_comes_back_after_a_restart()
    {
        Assert.NotNull(File_().Update(Added("A21N", "XTW_2X|XTW")));
        var back = File_().Load()!;
        Assert.Equal("XMP123", back.Callsign);
        Assert.Equal("A21N", back.TypeByRegistration["x-exmp"]);
        Assert.Equal("A21N", back.TypeByModel["XTW_2X|XTW"]);
        Assert.False(System.IO.File.Exists(Path.Combine(_folder.Path, "aircraft.json.tmp")));
    }

    [Fact]
    public void Model_is_remembered_only_when_given_and_an_empty_callsign_clears_it()
    {
        var file = File_();
        file.Update(Added());
        var next = file.Update(new(new("X-EXMR", "XTWN"), "", null))!;
        Assert.Empty(next.TypeByModel);
        Assert.Null(next.Callsign);
        Assert.Equal(2, next.TypeByRegistration.Count);
    }

    [Fact]
    public void A_missing_file_is_empty_and_a_damaged_one_is_read_as_empty_and_logged()
    {
        Assert.Equal(AircraftMemory.Empty, File_().Load());
        System.IO.File.WriteAllText(Path.Combine(_folder.Path, "aircraft.json"), "{ not json");
        Assert.Equal(AircraftMemory.Empty, File_().Load());
        Assert.Contains(_log, l => l.Contains("JsonException"));
    }

    [Fact]
    public void A_locked_file_keeps_the_pick_until_the_next_save_writes_it()
    {
        var path = Path.Combine(_folder.Path, "aircraft.json");
        System.IO.File.WriteAllText(path, "{}");
        var file = File_();
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Null(file.Load());
            Assert.Null(file.Update(new(new("X-EXMA", "A320"), null, null)));
        }
        Assert.Equal("{}", System.IO.File.ReadAllText(path));
        var written = file.Update(new(new("X-EXMB", "A321"), null, null))!;
        Assert.Equal("A320", written.TypeByRegistration["X-EXMA"]);
        Assert.Equal("A320", file.Load()!.TypeByRegistration["X-EXMA"]);
    }

    [Fact]
    public void Keys_differing_only_in_case_or_null_values_are_read_without_an_error()
    {
        System.IO.File.WriteAllText(Path.Combine(_folder.Path, "aircraft.json"),
            "{\"typeByRegistration\":{\"X-EXMP\":\"A320\",\"x-exmp\":\"A321\",\"X-EXMQ\":null},\"typeByModel\":{\"A|B\":\"A320\",\"a|b\":\"A321\"},\"callsign\":null}");
        var memory = File_().Load()!;
        Assert.Equal("A321", memory.TypeByRegistration["X-EXMP"]);
        Assert.False(memory.TypeByRegistration.ContainsKey("X-EXMQ"));
        Assert.Equal("A321", memory.TypeByModel["A|B"]);
    }

    [Fact]
    public void A_file_that_still_has_the_last_aircraft_loads_as_before()
    {
        System.IO.File.WriteAllText(Path.Combine(_folder.Path, "aircraft.json"),
            "{\"last\":{\"registration\":\"X-EXMP\",\"aircraftType\":\"A320\"},\"callsign\":\"XMP1\",\"typeByRegistration\":{\"X-EXMP\":\"A320\"}}");
        var memory = File_().Load()!;
        Assert.Equal(("XMP1", "A320"), (memory.Callsign, memory.TypeByRegistration["X-EXMP"]));
        Assert.Empty(_log);
    }

    [Fact]
    public void The_log_never_holds_a_registration()
    {
        System.IO.File.WriteAllText(Path.Combine(_folder.Path, "aircraft.json"), "{ \"last\": \"X-EXMP\"");
        File_().Load();
        Assert.DoesNotContain(_log, l => l.Contains("X-EXMP"));
    }
}
