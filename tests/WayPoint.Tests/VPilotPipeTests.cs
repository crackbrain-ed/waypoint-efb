using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Principal;
using System.Text;
using WayPoint.App;
using WayPoint.Core.VPilot;
using WayPoint.VPilotPlugin;

namespace WayPoint.Tests;

/// <summary>A real pipe under a name of the test's own, with the plugin's real client. No vPilot.</summary>
public sealed class VPilotPipeTests : IDisposable
{
    private readonly string _name = "wayPoint-test-" + Guid.NewGuid().ToString("N");
    private readonly ConcurrentQueue<string> _log = new();
    private readonly List<IDisposable> _opened = [];
    private readonly VPilotPipe _pipe;

    public VPilotPipeTests()
    {
        _pipe = new(_log.Enqueue, _name);
        _opened.Add(_pipe);
    }

    public void Dispose()
    {
        foreach (var x in Enumerable.Reverse(_opened)) x.Dispose();
    }

    private static SecurityIdentifier Me()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return identity.User!;
    }

    private static async Task Until(Func<bool> met)
    {
        for (var i = 0; i < 200 && !met(); i++) await Task.Delay(25);
        Assert.True(met());
    }

    private PipeLink Plugin(Action<VPilotMessage, Action<string>>? command = null, SecurityIdentifier? owner = null)
    {
        var link = new PipeLink(_name, owner ?? Me(), command ?? ((m, answer) => answer(VPilotProtocol.Taken(m.Number))),
            TimeSpan.FromMilliseconds(100));
        _opened.Add(link);
        return link;
    }

    private async Task<NamedPipeClientStream> Client()
    {
        var client = new NamedPipeClientStream(".", _name, PipeDirection.InOut, PipeOptions.Asynchronous);
        _opened.Add(client);
        await client.ConnectAsync(5000);
        return client;
    }

    private static Task Write(Stream to, string text) => to.WriteAsync(Encoding.UTF8.GetBytes(text)).AsTask();

    [Fact]
    public async Task The_plugin_says_hello_reports_its_state_and_answers_commands()
    {
        var got = new ConcurrentQueue<string>();
        var changed = 0;
        _pipe.Changed = () => Interlocked.Increment(ref changed);
        var plugin = Plugin((m, answer) =>
        {
            got.Enqueue($"{m.Kind} {m.Callsign} {m.Type}");
            answer(m.Kind == "connect" ? VPilotProtocol.Taken(m.Number) : VPilotProtocol.Refused(m.Number, "notConnected"));
        });
        Assert.IsType<VPilotState.None>(_pipe.State);
        _pipe.Listen(true);
        await Until(() => _pipe.State is VPilotState.Disconnected);
        Assert.Equal(VPilotAnswer.Taken, await _pipe.SendAsync(new(true, "XAMPLE1", "XTWN"), default));
        plugin.State(VPilotProtocol.Connected("XAMPLE1", "XTWN"));
        await Until(() => _pipe.State == new VPilotState.Connected("XAMPLE1", "XTWN"));
        Assert.Equal(VPilotAnswer.NotConnected, await _pipe.SendAsync(new(false), default));
        plugin.State(VPilotProtocol.Disconnected);
        await Until(() => _pipe.State is VPilotState.Disconnected);
        Assert.Equal(["connect XAMPLE1 XTWN", "disconnect  "], got);
        Assert.True(changed >= 3);
    }

    [Fact]
    public async Task A_plugin_that_attaches_is_told_the_state_it_last_saw()
    {
        var plugin = Plugin();
        plugin.State(VPilotProtocol.Connected("XAMPLE1", null));
        _pipe.Listen(true);
        await Until(() => _pipe.State == new VPilotState.Connected("XAMPLE1", null));
        // Switched off and on: the plugin finds the pipe again.
        _pipe.Listen(false);
        await Until(() => _pipe.State is VPilotState.None);
        _pipe.Listen(true);
        await Until(() => _pipe.State is VPilotState.Connected);
    }

    [Theory]
    [InlineData("secret-words\n")]
    [InlineData("connected XAMPLE1 XTWN\n")]
    [InlineData("hello 1\nhello 1\n")]
    public async Task A_line_that_can_not_be_read_or_comes_out_of_order_drops_the_link(string sent)
    {
        _pipe.Listen(true);
        var client = await Client();
        await Write(client, sent);
        Assert.Equal(0, await client.ReadAsync(new byte[16]).AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
        await Until(() => _pipe.State is VPilotState.None);
        Assert.All(_log, line => Assert.DoesNotContain("secret-words", line));
        Assert.All(_log, line => Assert.DoesNotContain("XAMPLE1", line));
    }

    [Fact]
    public async Task A_line_without_end_drops_the_link()
    {
        _pipe.Listen(true);
        var client = await Client();
        await Write(client, "hello 1\n" + new string('A', 1000));
        await Until(() => _log.Any());
        await Until(() => _pipe.State is VPilotState.None);
    }

    [Fact]
    public async Task A_plugin_of_another_protocol_is_old_and_is_sent_nothing()
    {
        _pipe.Listen(true);
        var client = await Client();
        await Write(client, "hello 2\n");
        await Until(() => _pipe.State is VPilotState.Old);
        await Write(client, "connected XAMPLE1 XTWN\n");
        Assert.Equal(VPilotAnswer.NoAnswer, await _pipe.SendAsync(new(true, "XAMPLE1", "XTWN"), default));
        Assert.IsType<VPilotState.Old>(_pipe.State);
    }

    [Fact]
    public async Task A_command_nobody_answers_ends_with_the_token_or_the_link()
    {
        _pipe.Listen(true);
        var plugin = Plugin((_, _) => { });
        await Until(() => _pipe.State is VPilotState.Disconnected);
        using var soon = new CancellationTokenSource(200);
        Assert.Equal(VPilotAnswer.NoAnswer, await _pipe.SendAsync(new(false), soon.Token));
        var sent = _pipe.SendAsync(new(false), default);
        plugin.Dispose();
        Assert.Equal(VPilotAnswer.NoAnswer, await sent.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task One_pipe_for_one_client_and_owned_by_this_user()
    {
        _pipe.Listen(true);
        var client = await Client();
        Assert.Equal(Me(), client.GetAccessControl().GetOwner(typeof(SecurityIdentifier)));
        var rules = client.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToList();
        Assert.Equal([Me()], rules.Where(r => r.AccessControlType == System.Security.AccessControl.AccessControlType.Allow).Select(r => r.IdentityReference));
        using var second = new NamedPipeClientStream(".", _name, PipeDirection.InOut);
        Assert.Throws<TimeoutException>(() => second.Connect(200));
        // Another server of the same name can't be made beside it.
        using var other = new VPilotPipe(_log.Enqueue, _name);
        other.Listen(true);
        await Until(() => _log.Any(l => l.StartsWith("The vPilot pipe")));
    }

    [Fact]
    public async Task The_plugin_writes_nothing_to_a_pipe_another_user_owns()
    {
        using var server = new NamedPipeServerStream(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var waiting = server.WaitForConnectionAsync();
        // As the plugin of somebody else would see it.
        Plugin(owner: new SecurityIdentifier(WellKnownSidType.LocalServiceSid, null));
        await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, await server.ReadAsync(new byte[64]).AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void The_built_plugin_asks_vPilot_for_nothing_but_to_connect_and_disconnect()
    {
        var dll = Path.Combine(AppContext.BaseDirectory, "vpilot-plugin", "WayPoint.VPilotPlugin.dll");
        // Left out of the build where vPilot's API is not there.
        if (!File.Exists(dll)) return;
        using var file = new PEReader(File.OpenRead(dll));
        var meta = file.GetMetadataReader();
        var called = meta.MemberReferences.Select(meta.GetMemberReference)
            .Where(m => m.Parent.Kind == HandleKind.TypeReference)
            .Where(m => meta.GetString(meta.GetTypeReference((TypeReferenceHandle)m.Parent).Name) == "IBroker")
            .Select(m => meta.GetString(m.Name)).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["RequestConnect", "RequestDisconnect", "add_NetworkConnected", "add_NetworkDisconnected", "add_SessionEnded"], called);
        // The installer knows its own file by this.
        Assert.Equal("wayPoint", System.Diagnostics.FileVersionInfo.GetVersionInfo(dll).ProductName);
        // Its API is vPilot's own file: none of it is shipped.
        Assert.Empty(Directory.GetFiles(AppContext.BaseDirectory, "RossCarlson*", SearchOption.AllDirectories));
    }
}
