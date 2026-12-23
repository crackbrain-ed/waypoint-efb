namespace WayPoint.Core.Plugins.Contracts;

/// <summary>
/// A narrow object through which a plugin reaches the PC or the network. A plugin reaches nothing by itself. The members come
/// with the task that builds the service; what each one is for, and its limit, is said here.
/// </summary>
public interface IHostService;

/// <summary>
/// <c>sim.read</c>: the plugin may declare variables (<see cref="PluginVariable"/>), and the core reads them. It never has a
/// member that writes, sends an event or runs code in the sim.
/// </summary>
public interface ISimReader : IHostService;

/// <summary><c>loopback.get</c>: a GET to this PC's localhost, on a port from a declared variable, at a declared path.</summary>
public interface ILoopbackReader : IHostService
{
    /// <summary>The text of the answer. No answer, and one that is not a plain 200 of a sensible size, is "can't tell".</summary>
    /// <param name="path">One of <see cref="LoopbackAccess.Paths"/>.</param>
    Task<Answer<string>> GetAsync(string path, CancellationToken ct);
}

/// <summary><c>outside.http</c>: the hosts the plugin declared, https only, through the limiter.</summary>
public interface IOutsideClient : IHostService
{
    /// <summary>The reason given when the answer was "there is nothing to tell" (204), which for some services is an answer.</summary>
    const string NoContent = "status 204";

    /// <summary>The text of the answer. No answer, one that is not a plain 200 of a sensible size, and a turn the limiter does not give are "can't tell".</summary>
    /// <param name="address">On a host of one of <see cref="PluginManifest.Sites"/>. No redirect is followed.</param>
    Task<Answer<string>> GetAsync(string address, CancellationToken ct);

    /// <summary>
    /// The same with the pilot's saved key, for an airline that declares one: wayPoint puts it on the request, on a declared host of this
    /// very plugin alone, and the plugin never sees it. "Can't tell" while none is saved, and then nothing is asked.
    /// </summary>
    Task<Answer<string>> GetWithKeyAsync(string address, CancellationToken ct) => Answer.NoneAsync<string>();

    /// <summary>The same, for a service that says in a 400 what it does not know: that answer is given too, with its text.</summary>
    /// <param name="within">For a long answer, up to twice the usual time, and never longer than the site declares. Null for the usual.</param>
    async Task<Answer<OutsideReply>> ReplyAsync(string address, CancellationToken ct, TimeSpan? within = null)
    {
        var answer = await GetAsync(address, ct);
        return answer.Is(out var text) ? Answer.Of(new OutsideReply(false, text)) : answer.As<OutsideReply>();
    }

    /// <summary>What wayPoint calls itself, for a service that wants to know in the address who asks.</summary>
    string CalledAs => "wayPoint";
}

/// <param name="Refused">It came as a 400: the service did not take the question.</param>
public sealed record OutsideReply(bool Refused, string Text);

/// <summary><c>page.window</c>: a window of wayPoint's own for the declared hosts. It never gives a cookie or the profile folder.</summary>
public interface IOwnPages : IHostService
{
    /// <summary>Opens a page in a window that is not shown. No turn at the site, no window on this PC and an address that is not the plugin's are "can't tell".</summary>
    /// <param name="address">On a host of one of <see cref="PluginManifest.Sites"/>.</param>
    /// <param name="script">The name of a file of the plugin's own folder, as <see cref="PluginSignIn.Script"/> is.</param>
    Answer<IOwnWindow> Open(string address, string script);
}

/// <summary>One window of a plugin's own. All it gives is what the plugin's script returned.</summary>
public interface IOwnWindow
{
    /// <summary>What the script returned, as JSON. No page yet, a security check and a window that is gone are "can't tell".</summary>
    /// <param name="command">JSON, handed to the script as the value <c>command</c>. It is never a part of the script.</param>
    Task<Answer<string>> AskAsync(string command, CancellationToken ct);

    void Close();
}

/// <param name="WrittenAt">When the file was last written.</param>
public sealed record FileText(string Text, DateTimeOffset WrittenAt);

/// <summary><c>files.read</c>: the text of files in the folder of <see cref="ProgramAccess.Reads"/>, read only.</summary>
public interface IRootedFiles : IHostService
{
    /// <summary>The whole text of a file of a sensible size. Anything else is "can't tell", and never says where it was looked for.</summary>
    /// <param name="path">Below the folder: plain names with "\" between them. No link below it is followed.</param>
    Task<Answer<FileText>> ReadAsync(string path, CancellationToken ct);

    /// <summary>
    /// The lines of <see cref="ProgramAccess.DailyLog"/>, one by one from the newest back, until <paramref name="found"/> says that
    /// it has what it looks for. Whether it did, or "can't tell" when the log could not be read. It goes back a few files and a
    /// sensible size, and a line without its end is left out. The lines are text from outside and may hold names.
    /// </summary>
    Task<Answer<bool>> LinesBackAsync(Func<string, bool> found, CancellationToken ct);
}

/// <summary>
/// <c>install.read</c>: the plugin may declare its program (<see cref="ProgramAccess"/>), and the core reads the install records
/// and the key named there, read only. No member takes a key or gives what a record holds.
/// </summary>
public interface IInstallReader : IHostService
{
    /// <summary>Whether the declared program is on this PC. Not for the sim loop.</summary>
    Answer<bool> Found();
}

/// <summary><c>process.watch</c>: whether the plugin's own program runs.</summary>
public interface IOwnProcess : IHostService
{
    /// <summary>By the declared process name. Not for the sim loop.</summary>
    Answer<bool> Running();
}

/// <summary>
/// <c>secret</c>: one secret of the plugin's own, which it declares as a setting. There is nothing to call: the text never reaches
/// the plugin. wayPoint keeps it, and puts it on the questions marked <see cref="OutsideQuestion.WithKey"/>.
/// </summary>
public interface IOwnSecrets : IHostService;

/// <summary>
/// <c>plugin.file</c>: the plugin may declare its one companion file (<see cref="OwnFile"/>), and the core puts it beside the
/// program. No member takes a path.
/// </summary>
public interface ICompanionFile : IHostService;

/// <summary><c>pipe.own</c>: the one declared pipe to the plugin's own companion (<see cref="OwnPipe"/>). What comes over it, the core reads and hands on line by line.</summary>
public interface ICompanionPipe : IHostService
{
    /// <summary>
    /// The one line of plain characters of the action under way, to the companion it is for: "connect" or "disconnect", then the
    /// number the action was given, then what else the companion needs, with a space between them. Anything else, and a line that
    /// comes after its action had its time, is "can't tell".
    /// </summary>
    Task<Answer<bool>> SendAsync(string line, CancellationToken ct);
}
