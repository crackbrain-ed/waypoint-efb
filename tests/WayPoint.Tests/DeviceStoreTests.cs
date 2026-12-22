using WayPoint.Core.Lock;

namespace WayPoint.Tests;

public class DeviceStoreTests : IDisposable
{
    private readonly TempFolder _folder = new();
    public void Dispose() => _folder.Dispose();
    private readonly FakeProtector _protector = new();
    private readonly List<string> _log = [];

    private FileDeviceStore Store() => new(_folder.Path, _protector, _log.Add);
    private string File_ => Path.Combine(_folder.Path, "devices.dat");

    private static readonly DeviceRecord One = new("AAAA-hash-one", new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero));

    [Fact]
    public void Round_trip()
    {
        Assert.True(Store().Save([One]));
        var loaded = Store().Load();
        Assert.Equal([One], loaded);
    }

    [Fact]
    public void The_file_holds_no_token()
    {
        Assert.True(Store().Save([One]));
        var raw = File.ReadAllText(File_, System.Text.Encoding.Latin1);
        Assert.DoesNotContain("token", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("AAAA-hash-one", raw);
    }

    [Fact]
    public void An_unreadable_file_loads_empty()
    {
        Assert.Empty(Store().Load());
        Directory.CreateDirectory(_folder.Path);
        File.WriteAllBytes(File_, [1, 2, 3, 4]);
        Assert.Empty(Store().Load());
        Assert.NotEmpty(_log);
    }

    [Fact]
    public void The_write_is_replaced_whole()
    {
        Store().Save([One, One with { Hash = "two" }]);
        Store().Save([One with { Hash = "three" }]);
        Assert.Equal(["three"], Store().Load().Select(r => r.Hash));
        Assert.False(File.Exists(File_ + ".tmp"));
    }
}
