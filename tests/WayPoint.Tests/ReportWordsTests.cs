using WayPoint.Core.Report;

namespace WayPoint.Tests;

public class ReportWordsTests
{
    [Theory]
    // A listed word, as written, lower-case and Capitalised.
    [InlineData("wayPoint can't read Windows", "wayPoint can't read Windows")]
    [InlineData("Failed failed Refused", "Failed failed Refused")]
    // In capitals only when the list has it so.
    [InlineData("MSFS VATSIM ATC", "MSFS VATSIM ATC")]
    [InlineData("the XEXA FAILED stand", "the … stand")]
    [InlineData("wAypoint faileD", "…")]
    // Not a word of wayPoint's.
    [InlineData("the Zorvak flight", "the … flight")]
    // A number, up to three digits.
    [InlineData("status 503 after 15 minutes", "status 503 after 15 minutes")]
    [InlineData("status 5031 after", "status … after")]
    // A result code.
    [InlineData("refused 0x80070005 it", "refused 0x80070005 it")]
    [InlineData("refused 0x8007000 80070005 it", "refused … it")]
    // A time.
    [InlineData("held until 09:05Z", "held until 09:05Z")]
    [InlineData("held until 24:05Z", "held until …")]
    [InlineData("held until 09:05", "held until …")]
    // A version; an address has four parts, a date four digits.
    [InlineData("version 1.0.10 ready", "version 1.0.10 ready")]
    [InlineData("version 203.0.113.77 ready", "version … ready")]
    [InlineData("version 20.12.2026 ready", "version … ready")]
    // An exception.
    [InlineData("read: IOException", "read: IOException")]
    [InlineData("read: ioException Exceptional", "read: …")]
    // A name of code.
    [InlineData("at WayPoint.Core.Sim.SimLink.<Run>b__4_0(String[] args)", "at WayPoint.Core.Sim.SimLink.<Run>b__4_0(String[] …)")]
    [InlineData("at System.Collections.Generic.List`1.get_Item(Int32 index)", "at System.Collections.Generic.List`1.get_Item(Int32 …)")]
    [InlineData("at Contoso.Core.Run() System.IO/../Zorvak Systemic.Thing", "at …")]
    public void Only_what_is_listed_passes(string text, string cleaned) => Assert.Equal(cleaned, ReportWords.Clean(text));

    [Theory]
    [InlineData("(failed), \"refused\": 'stopped'!", "(failed), \"refused\": 'stopped'!")]
    [InlineData("\"Zorvak Quillmoth\", refused", "\"…\", refused")]
    [InlineData("  failed \t to\r\nread  ", "failed to read")]
    [InlineData("failed | Zorvak | read", "failed | … | read")]
    [InlineData("", "")]
    public void Punctuation_at_the_ends_stays(string text, string cleaned) => Assert.Equal(cleaned, ReportWords.Clean(text));

    /// <summary>R10a: a short flight number must not pass beside the letters it belongs to.</summary>
    [Theory]
    [InlineData("flight ABC 123 failed", "flight … failed")]
    [InlineData("flight 123 ABC failed", "flight … failed")]
    [InlineData("flight ABC 12 34 failed", "flight … failed")]
    [InlineData("flight ABC | 123 failed", "flight … | … failed")]
    [InlineData("flight ABC: 123, failed", "flight …, failed")]
    [InlineData("flight 12:30Z ABC failed", "flight … failed")]
    [InlineData("status 503 failed ABC", "status 503 failed …")]
    // "a" passes and parts nothing: it may belong to the callsign.
    [InlineData("flight QZK A 482 failed", "flight … A … failed")]
    [InlineData("flight 482 a QZK failed", "flight … a … failed")]
    public void A_number_beside_a_dropped_word_goes_too(string text, string cleaned) => Assert.Equal(cleaned, ReportWords.Clean(text));

    /// <summary>An id or an address written apart.</summary>
    [Theory]
    [InlineData("account 198 765 4 refused", "account … refused")]
    [InlineData("address 203 0 113 77 refused", "address … refused")]
    [InlineData("address 203, 0 | 113 refused", "address … | … refused")]
    [InlineData("address 1 A 2 3 A 4 refused", "address … A … A … refused")]
    [InlineData("between 12 and 34 feet, 5 6", "between 12 and 34 feet, 5 6")]
    public void Three_numbers_in_a_row_go(string text, string cleaned) => Assert.Equal(cleaned, ReportWords.Clean(text));

    [Theory]
    [InlineData("Flight number is 48 on SimBrief's page, and wayPoint sent 482.", "Flight number is … on SimBrief's page, and wayPoint sent ….")]
    [InlineData("Departure is 09:05Z, version 1.0.8 refused 0x80070005", "Departure is …, version … refused …")]
    public void No_number_passes_where_none_may(string text, string cleaned) => Assert.Equal(cleaned, ReportWords.Clean(text, numbers: false));

    [Theory]
    [InlineData("System.203.0.113.77")]
    [InlineData("System.1987654")]
    [InlineData("WayPoint.3fb1c9e07a5d4288")]
    [InlineData("WayPoint.App.Program.Main(QZKF,1234567)")]
    [InlineData("WayPoint.App.Program.Main(QZKF)")]
    [InlineData("WayPoint.App.QZK482V")]
    [InlineData("WayPoint.App.Program.<Main>b__4821_0")]
    [InlineData("WayPoint.App.Program.<Main>b__19876_0")]
    [InlineData("WayPoint.App.Program.b__1482")]
    [InlineData("QZK482VError")]
    [InlineData("QZK482Exception")]
    public void A_name_of_code_carries_nothing_else(string name) => Assert.Equal("…", ReportWords.Clean(name).TrimEnd(')'));

    /// <summary>
    /// Every method of wayPoint's own, generic, nested and local ones included, as a stack trace names it. The few plain
    /// properties with "1000" in their name look like an id, and go.
    /// </summary>
    [Fact]
    public void Every_frame_of_wayPoints_own_passes()
    {
        const System.Reflection.BindingFlags all = (System.Reflection.BindingFlags)62;
        var frames = new[] { typeof(WayPoint.Core.Report.ReportFacts).Assembly, typeof(WayPoint.App.FileLog).Assembly }.SelectMany(a => a.GetTypes())
            // "<-ctor>": a trace names the constructor's lambda itself instead.
            .Where(t => t.FullName!.StartsWith("WayPoint.", StringComparison.Ordinal) && !t.FullName.Contains('-'))
            // "global::": what the compiler writes for a class of JSON. A report blanks such a line, which is safe.
            .SelectMany(t => t.GetMethods(all).Where(m => !m.Name.Contains("1000") && !m.Name.StartsWith("global::", StringComparison.Ordinal)).Select(m =>
                $"{t.FullName!.Replace('+', '.')}.{m.Name}{(m.IsGenericMethod ? "[T]" : "")}({m.GetParameters().FirstOrDefault()?.ParameterType.Name}")).Distinct().ToList();
        Assert.Contains(frames, f => f.Contains('|'));
        Assert.Contains(frames, f => f.Contains('&'));
        Assert.Contains(frames, f => f.Contains('`'));
        Assert.Equal([], frames.Where(f => ReportWords.Clean(f) != f));
        Assert.Equal("System.ComponentModel.Win32Exception: refused", ReportWords.Clean("System.ComponentModel.Win32Exception: refused"));
    }

    /// <summary>Letters that only look like listed ones, and digits of other scripts.</summary>
    [Theory]
    [InlineData("fаiled")]
    [InlineData("ﬁle")]
    [InlineData("٣")]
    [InlineData("\u212Aeep")]
    [InlineData("failed\u200B")]
    public void A_look_alike_does_not_pass(string word) => Assert.Equal("…", ReportWords.Clean(word));

    /// <summary>Lines the program writes, with invented values where it fills some in.</summary>
    [Theory]
    [InlineData("Handling Pegasus failed: InvalidOperationException", "Handling Pegasus failed: InvalidOperationException")]
    [InlineData("Starting msfs2024: Refused.", "Starting …: Refused.")]
    [InlineData("Starting vpilot failed: Win32Exception", "Starting vpilot failed: Win32Exception")]
    [InlineData("Starting zorvaktool failed: Win32Exception", "Starting … failed: Win32Exception")]
    [InlineData("Reading VATSIM failed: HttpRequestException", "Reading VATSIM failed: HttpRequestException")]
    [InlineData("The settings file can't be written: IOException", "The settings file can't be written: IOException")]
    [InlineData("VATSIM data: no answer for ATC", "VATSIM data: no answer for ATC")]
    [InlineData("Connecting vPilot failed: TimeoutException", "Connecting vPilot failed: TimeoutException")]
    [InlineData("The vPilot plugin sent a line that can't be read: the link is dropped.", "The vPilot plugin sent a line that can't be read: the link is dropped.")]
    [InlineData("www.krellwyn.example: answered 503, held until 12:30Z", "…: answered 503, held until 12:30Z")]
    [InlineData("The window stopped a move to another site (krellwyn.example) and said so.", "The window stopped a move to another site (…) and … so.")]
    [InlineData("The window can't open: COMException 0x8007139F", "The window can't open: COMException 0x8007139F")]
    [InlineData("Updates: the published version was not given (404).", "Updates: the published version was not given (404).")]
    [InlineData("wayPoint's own window can't be used (RenderProcessExited): the page opens in your browser.", "wayPoint's own window can't be used (…): the page opens in your browser.")]
    [InlineData("A wallpaper file can't be read: UnauthorizedAccessException", "A wallpaper file can't be read: UnauthorizedAccessException")]
    public void A_log_line_stays_readable(string line, string cleaned) => Assert.Equal(cleaned, ReportWords.Clean(line));

    [Fact]
    public void A_stack_trace_keeps_its_own_frames()
    {
        var path = $@"C:\{"Users"}\zorvak\src\Example.cs:line 46";
        Assert.Equal("at WayPoint.App.Program.Main(String[] …) in …", ReportWords.Clean($"   at WayPoint.App.Program.Main(String[] args) in {path}"));
    }

    [Fact]
    public void No_word_of_the_list_is_one_the_list_must_not_have()
    {
        foreach (var name in new[] { "mark", "violet", "volanta", "discord", "navmap", "Mark", "Apple", "Facebook", "Google", "Steam", "said", "cut", "most", "frame", "Frame", "www" }) Assert.Equal("…", ReportWords.Clean(name));
    }
}
