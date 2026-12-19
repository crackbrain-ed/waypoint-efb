using WayPoint.Core.Lock;

namespace WayPoint.Tests;

public class FirewallRulesTests
{
    private const int Port = 9317;
    private const string Exe = @"C:\Apps\wayPoint\WayPoint.App.exe";
    private const int Private = 2;

    private static FwRule Rule(string ports = "9317", bool enabled = true, bool inbound = true, bool allow = true, string proto = "TCP",
        string? program = null, int profiles = Private) => new(enabled, inbound, allow, proto, ports, program, profiles);

    private static FirewallGuess Judge(params FwRule[] rules) => FirewallRules.Judge(true, Private, rules, Port, Exe);

    [Fact]
    public void Off_on_the_current_profile_is_open() =>
        Assert.Equal(FirewallGuess.Open, FirewallRules.Judge(false, Private, [], Port, Exe));

    [Theory]
    [InlineData("9317")]
    [InlineData("80,9317")]
    [InlineData("9000-9400")]
    [InlineData("*")]
    public void An_inbound_TCP_allow_on_the_port_is_open(string ports) => Assert.Equal(FirewallGuess.Open, Judge(Rule(ports)));

    [Fact]
    public void A_rule_for_the_exe_is_open() =>
        Assert.Equal(FirewallGuess.Open, Judge(Rule(ports: "*", program: Exe.ToUpperInvariant()) with { LocalPorts = "5000" }));

    [Fact]
    public void A_rule_for_another_program_does_not_count() =>
        Assert.Equal(FirewallGuess.LikelyBlocked, Judge(Rule(ports: "*", program: @"C:\Other\other.exe")));

    [Fact]
    public void A_rule_for_another_profile_does_not_count() =>
        Assert.Equal(FirewallGuess.LikelyBlocked, Judge(Rule(profiles: 4)));

    [Fact]
    public void A_disabled_or_block_rule_does_not_count()
    {
        Assert.Equal(FirewallGuess.LikelyBlocked, Judge(Rule(enabled: false), Rule(allow: false), Rule(inbound: false), Rule(proto: "UDP"), Rule("9318")));
        Assert.Equal(FirewallGuess.LikelyBlocked, Judge());
    }

    [Fact]
    public void Unreadable_rules_cannot_tell()
    {
        Assert.Equal(FirewallGuess.CantTell, FirewallRules.Judge(true, Private, null, Port, Exe));
        Assert.Equal(FirewallGuess.CantTell, FirewallRules.Judge(null, Private, [], Port, Exe));
    }

    [Fact]
    public void The_fix_names_the_port_and_changes_nothing()
    {
        var text = FirewallRules.FixCommand(Port);
        Assert.Contains("localport=9317", text);
        Assert.Contains("profile=private", text);
        Assert.StartsWith("netsh advfirewall firewall add rule", text);
    }
}
