using WayPoint.Core.Plugins;
using System.Text;
using WayPoint.Core.RealWorld;
using Xunit;

namespace WayPoint.Tests;

public class Fr24KeyTests : IDisposable
{
    private const string Secret = "example-fr24-key-good-0001";
    private readonly string _dir = Directory.CreateTempSubdirectory("wp-fr24key-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void The_key_shows_only_its_last_four()
    {
        var key = SecretKey.Parse(Secret)!;
        Assert.Equal("…0001", key.ToString());
        Assert.Equal("key …0001", $"key {key}");
        Assert.DoesNotContain("example", key.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("short")]
    [InlineData("example-fr24 key-good-0001")]
    public void A_blank_or_spaced_key_is_no_key(string? typed) => Assert.Null(SecretKey.Parse(typed));

    [Fact]
    public void A_key_over_1024_characters_is_no_key() => Assert.Null(SecretKey.Parse(new string('a', 1025)));

    [Fact]
    public void Round_trip_keeps_the_key_and_the_file_never_holds_it()
    {
        var store = RealSources.Slot(_dir, new FakeProtector(), _ => { });
        Assert.Null(store.Load());
        Assert.True(store.Save(SecretKey.Parse("  " + Secret + "\n")!));
        Assert.Equal(SecretKey.Parse(Secret), store.Load());

        var raw = File.ReadAllBytes(Path.Combine(_dir, "fr24.dat"));
        var text = Encoding.Latin1.GetString(raw);
        Assert.DoesNotContain(Secret, text);
        Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(Secret)), text);
        Assert.False(raw.AsSpan().IndexOf(Encoding.UTF8.GetBytes(Secret)) >= 0);
        Assert.False(File.Exists(Path.Combine(_dir, "fr24.dat.tmp")));
    }

    [Fact]
    public void An_unreadable_file_is_no_key_and_the_log_names_only_the_error_type()
    {
        var log = new List<string>();
        RealSources.Slot(_dir, new FakeProtector(), _ => { }).Save(SecretKey.Parse(Secret)!);
        var store = RealSources.Slot(_dir, new FakeProtector { Fail = true }, log.Add);
        Assert.Null(store.Load());
        Assert.Equal(["Flightradar24 key unreadable: CryptographicException"], log);
    }

    [Fact]
    public void Remove_deletes_the_file()
    {
        var store = RealSources.Slot(_dir, new FakeProtector(), _ => { });
        store.Save(SecretKey.Parse(Secret)!);
        Assert.True(store.Remove());
        Assert.False(File.Exists(Path.Combine(_dir, "fr24.dat")));
        Assert.True(store.Remove());
        Assert.Null(store.Load());
    }
}
