using System.Text.Json;
using WayPoint.Core.Lock;

namespace WayPoint.Tests;

public class PinStoreTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();
    private readonly FakeProtector _protector = new();
    private readonly List<string> _log = [];

    private FilePinStore Store() => new(_folder.Path, _protector, _log.Add);
    private string File_ => Path.Combine(_folder.Path, "pin.dat");

    [Fact]
    public void Two_hashes_of_one_PIN_differ_and_are_salted_and_slow()
    {
        var pin = Pins.NewPin();
        var a = PinHash.Create(pin);
        var b = PinHash.Create(pin);
        Assert.NotEqual(a.Hash, b.Hash);
        Assert.NotEqual(a.Salt, b.Salt);
        Assert.True(a.Salt.Length >= 16);
        Assert.True(a.Iterations >= 300_000);
        Assert.True(a.Matches(pin));
        Assert.False(a.Matches(pin == "00000000" ? "00000001" : "00000000"));
    }

    [Fact]
    public void A_record_round_trips_and_the_file_is_not_text()
    {
        var pin = Pins.NewPin();
        var record = new PinRecord(PinHash.Create(pin), 30);
        Assert.True(Store().Save(record));
        var (state, loaded) = Store().Load();
        Assert.Equal(PinFile.Held, state);
        Assert.Equal(30, loaded!.LockAfterMinutes);
        Assert.Equal(record.Pin.Hash, loaded.Pin.Hash);
        Assert.Equal(record.Pin.Salt, loaded.Pin.Salt);
        var raw = File.ReadAllText(File_, System.Text.Encoding.Latin1);
        Assert.DoesNotContain("iterations", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(pin, raw);
        Assert.False(File.Exists(File_ + ".tmp"));
    }

    [Fact]
    public void No_file_and_no_folder_mean_none()
    {
        Assert.Equal(PinFile.None, Store().Load().State);
        Assert.Equal(PinFile.None, new FilePinStore(Path.Combine(_folder.Path, "missing"), _protector, _log.Add).Load().State);
    }

    [Fact]
    public void A_file_that_is_damaged_cannot_be_unprotected_or_is_invalid_is_unreadable_and_left_in_place()
    {
        File.WriteAllText(File_, "not a pin file");
        Assert.Equal(PinFile.Unreadable, Store().Load().State);
        Assert.Equal("not a pin file", File.ReadAllText(File_));

        // Protected fine, but the content is wrong.
        File.WriteAllBytes(File_, _protector.Protect("{}"u8.ToArray()));
        Assert.Equal(PinFile.Unreadable, Store().Load().State);
        Assert.True(File.Exists(File_));
        Assert.All(_log, line => Assert.DoesNotContain("not a pin", line));
    }

    [Theory]
    [InlineData(1, 8, 32, 600_000)]
    [InlineData(1, 16, 20, 600_000)]
    [InlineData(1, 16, 32, 299_999)]
    [InlineData(1, 16, 32, 10_000_001)]
    [InlineData(1, 16, 32, 600_000, 7)]
    [InlineData(2, 16, 32, 600_000)]
    public void A_record_outside_the_limits_is_unreadable(int version, int salt, int hash, int iterations, int minutes = 15)
    {
        var plain = JsonSerializer.SerializeToUtf8Bytes(new { Version = version, Salt = new byte[salt], Hash = new byte[hash], Iterations = iterations, LockAfterMinutes = minutes });
        File.WriteAllBytes(File_, _protector.Protect(plain));
        Assert.Equal(PinFile.Unreadable, Store().Load().State);
    }

    [Fact]
    public void A_protector_that_fails_is_unreadable_and_a_failed_save_changes_nothing()
    {
        Assert.True(Store().Save(new PinRecord(PinHash.Create(Pins.NewPin()), 5)));
        var before = File.ReadAllBytes(File_);
        _protector.Fail = true;
        Assert.Equal(PinFile.Unreadable, Store().Load().State);
        Assert.False(Store().Save(new PinRecord(PinHash.Create(Pins.NewPin()), 5)));
        Assert.Equal(before, File.ReadAllBytes(File_));
        Assert.Contains(_log, l => l.Contains("CryptographicException"));
    }

    [Fact]
    public void A_file_held_exclusively_is_unreadable_and_a_busy_file_opens_later()
    {
        Assert.True(Store().Save(new PinRecord(PinHash.Create(Pins.NewPin()), 5)));
        using (new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(PinFile.Unreadable, Store().Load().State);
        Assert.Equal(PinFile.Held, Store().Load().State);
    }

    [Fact]
    public void Delete_clears_a_damaged_file_and_a_missing_one_is_success()
    {
        File.WriteAllText(File_, "junk");
        Assert.True(Store().Delete());
        Assert.Equal(PinFile.None, Store().Load().State);
        Assert.True(Store().Delete());
    }

    [Fact]
    public void Delete_of_a_file_held_open_changes_nothing()
    {
        Assert.True(Store().Save(new PinRecord(PinHash.Create(Pins.NewPin()), 5)));
        using (new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.False(Store().Delete());
        Assert.True(File.Exists(File_));
    }
}
