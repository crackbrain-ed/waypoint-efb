using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Principal;
using System.Text;
using WayPoint.App;
using WayPoint.Core.NetworkClient;
using WayPoint.Plugins.VPilot;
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
        await Write(client, "hello 3\n");
        await Until(() => _pipe.State is VPilotState.Old);
        await Write(client, "connected XAMPLE1 XTWN\n");
        Assert.Equal(VPilotAnswer.NoAnswer, await _pipe.SendAsync(new(true, "XAMPLE1", "XTWN"), default));
        Assert.IsType<VPilotState.Old>(_pipe.State);
        Assert.Equal(0, _pipe.Speaks);
    }

    private static async Task<string> Read(Stream from)
    {
        var buffer = new byte[256];
        var read = await from.ReadAsync(buffer).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        return Encoding.UTF8.GetString(buffer, 0, read);
    }

    [Fact]
    public async Task A_plugin_of_version_1_connects_and_disconnects_as_before_and_is_sent_no_new_line()
    {
        _pipe.Listen(true);
        var client = await Client();
        await Write(client, "hello 1\ndisconnected\n");
        await Until(() => _pipe.State is VPilotState.Disconnected);
        Assert.Equal(1, _pipe.Speaks);
        // The first thing it reads is the command, as version 1 knows it: no listen and no SELCAL.
        var sent = _pipe.SendAsync(new(true, "WPT101", "XTWN", "ABCD"), default);
        Assert.Equal("connect 1 WPT101 XTWN\n", await Read(client));
        await Write(client, "taken 1\nconnected WPT101 XTWN\n");
        Assert.Equal(VPilotAnswer.Taken, await sent);
        await Until(() => _pipe.State == new VPilotState.Connected("WPT101", "XTWN"));
        sent = _pipe.SendAsync(new(false), default);
        Assert.Equal("disconnect 2\n", await Read(client));
        await Write(client, "taken 2\ndisconnected\n");
        Assert.Equal(VPilotAnswer.Taken, await sent);
        await Until(() => _pipe.State is VPilotState.Disconnected);
    }

    [Fact]
    public async Task A_message_from_a_plugin_of_version_1_drops_the_link()
    {
        var said = new ConcurrentQueue<AtcSaid>();
        _pipe.Said = said.Enqueue;
        _pipe.Listen(true);
        var client = await Client();
        await Write(client, "hello 1\ndisconnected\npm EDDF_APP secretwords\n");
        await Until(() => _log.Any());
        await Until(() => _pipe.State is VPilotState.None);
        Assert.Empty(said);
        Assert.All(_log, line => Assert.DoesNotContain("secretwords", line));
    }

    [Fact]
    public async Task A_plugin_of_version_2_is_asked_to_listen_and_its_messages_leave_no_trace_in_the_log()
    {
        var said = new ConcurrentQueue<AtcSaid>();
        var commands = new ConcurrentQueue<string>();
        _pipe.Said = said.Enqueue;
        _pipe.Listen(true);
        var plugin = Plugin((m, answer) =>
        {
            commands.Enqueue($"{m.Kind} {m.Selcal}");
            answer(VPilotProtocol.Taken(m.Number));
        });
        await Until(() => _pipe.Speaks == 2);
        var text = "secretwords " + new string('\u98de', 260);
        // It is asked a moment after its hello: until then it sends none.
        await Until(() =>
        {
            plugin.Say(VPilotProtocol.Private("EDDF_APP", text));
            return !said.IsEmpty;
        });
        Assert.Equal(new AtcSaid(MessageKind.Private, "EDDF_APP", null, text), said.First());
        plugin.Say(null);
        plugin.Say(VPilotProtocol.Radio("WPT101", [20805], "EDDF_APP", "WPT101 secretwords"));
        plugin.Say(VPilotProtocol.Selcal([20805], "EDGG_CTR"));
        await Until(() => said.Any(s => s.Kind == MessageKind.Selcal));
        Assert.Equal(new AtcSaid(MessageKind.Radio, "EDDF_APP", 20805, "WPT101 secretwords"), said.Single(s => s.Kind == MessageKind.Radio));
        Assert.Equal(VPilotAnswer.Taken, await _pipe.SendAsync(new(true, "WPT101", "XTWN", "ABCD"), default));
        Assert.Equal(["connect ABCD"], commands);
        Assert.Empty(_log);
    }

    [Fact]
    public async Task The_plugin_sends_no_message_to_a_wayPoint_that_did_not_ask()
    {
        // As wayPoint 1.0.5, put back after 1.0.6: it reads the hello and sends nothing.
        using var server = new NamedPipeServerStream(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var waiting = server.WaitForConnectionAsync();
        var plugin = Plugin(owner: (SecurityIdentifier)server.GetAccessControl().GetOwner(typeof(SecurityIdentifier))!);
        await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        var got = "";
        while (!got.Contains("disconnected\n")) got += await Read(server);
        plugin.Say(VPilotProtocol.Private("EDDF_APP", "secretwords"));
        plugin.State(VPilotProtocol.Connected("WPT101", null));
        while (!got.Contains("connected WPT101 -\n")) got += await Read(server);
        Assert.Equal("hello 2\ndisconnected\nconnected WPT101 -\n", got);
    }

    /// <summary>A wayPoint from before other pilots' messages drops the link at a line it doesn't know.</summary>
    [Theory]
    [InlineData("listen 2", false)]
    [InlineData("listen 3", true)]
    public async Task Another_pilot_s_message_goes_only_to_a_wayPoint_that_asked_for_it(string asks, bool passes)
    {
        using var server = new NamedPipeServerStream(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var waiting = server.WaitForConnectionAsync();
        var plugin = Plugin(owner: (SecurityIdentifier)server.GetAccessControl().GetOwner(typeof(SecurityIdentifier))!);
        await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        var got = "";
        while (!got.Contains("disconnected\n")) got += await Read(server);
        await Write(server, asks + "\n");
        while (!got.Contains("heard"))
        {
            plugin.Say(VPilotProtocol.Private("EDDF_APP", "heard"));
            using var soon = new CancellationTokenSource(100);
            try { got += Encoding.UTF8.GetString(await ReadSome(server, soon.Token)); } catch (OperationCanceledException) { }
        }
        plugin.Say(VPilotProtocol.Pilot("WPT102", "secretwords"), VPilotProtocol.Pilots);
        plugin.Say(VPilotProtocol.Private("EDDF_APP", "last"));
        while (!got.Contains("last\n")) got += await Read(server);
        Assert.StartsWith("hello 2\n", got);
        Assert.Equal(passes, got.Contains("pilot WPT102 secretwords\n"));
    }

    [Fact]
    public async Task A_plugin_from_before_other_pilots_messages_goes_on_with_a_controller_s()
    {
        var said = new ConcurrentQueue<AtcSaid>();
        _pipe.Said = said.Enqueue;
        _pipe.Listen(true);
        var client = await Client();
        await Write(client, "hello 2\ndisconnected\n");
        // It takes 2 and every number above.
        Assert.Equal("listen 3\n", await Read(client));
        await Write(client, "pm EDDF_APP hello\n");
        await Until(() => !said.IsEmpty);
        Assert.Equal((MessageKind.Private, "EDDF_APP"), (said.First().Kind, said.First().From));
        Assert.Equal(2, _pipe.Speaks);
    }

    [Fact]
    public async Task A_wayPoint_that_does_not_read_holds_no_message_back_and_the_oldest_go()
    {
        using var server = new NamedPipeServerStream(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 64, 64);
        var waiting = server.WaitForConnectionAsync();
        var plugin = Plugin(owner: (SecurityIdentifier)server.GetAccessControl().GetOwner(typeof(SecurityIdentifier))!);
        await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        var got = "";
        while (!got.Contains("disconnected\n")) got += await Read(server);
        await Write(server, "listen 2\n");
        // It is heard a moment after it is written.
        while (!got.Contains("heard"))
        {
            plugin.Say(VPilotProtocol.Private("EDDF_APP", "heard"));
            using var soon = new CancellationTokenSource(100);
            try { got += Encoding.UTF8.GetString(await ReadSome(server, soon.Token)); } catch (OperationCanceledException) { }
        }
        var text = new string('x', 250);
        var took = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 200; i++) plugin.Say(VPilotProtocol.Private("EDDF_APP", $"{i} {text}"));
        Assert.InRange(took.ElapsedMilliseconds, 0, 1000);
        while (!got.Contains(" 199%20")) got += await Read(server);
        Assert.DoesNotContain(" 100%20", got);
    }

    private static async Task<byte[]> ReadSome(Stream from, CancellationToken ct)
    {
        var some = new byte[4096];
        return some[..await from.ReadAsync(some, ct)];
    }

    [Fact]
    public void A_message_written_out_says_nothing_of_itself() =>
        Assert.Equal("AtcSaid", $"{new AtcSaid(MessageKind.Private, "EDDF_APP", null, "secretwords")}");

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
        Assert.Equal(["RequestConnect", "RequestDisconnect", "add_NetworkConnected", "add_NetworkDisconnected", "add_PrivateMessageReceived",
            "add_RadioMessageReceived", "add_SelcalAlertReceived", "add_SessionEnded"], called);
        // The installer knows its own file by this.
        Assert.Equal("wayPoint", System.Diagnostics.FileVersionInfo.GetVersionInfo(dll).ProductName);
        // Its API is vPilot's own file: none of it is shipped.
        Assert.Empty(Directory.GetFiles(AppContext.BaseDirectory, "RossCarlson*", SearchOption.AllDirectories));
    }
}
