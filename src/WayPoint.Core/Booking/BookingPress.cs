using System.Text.Json;
using WayPoint.Core.Aircraft;

namespace WayPoint.Core.Booking;

/// <summary>A press that may have booked, kept beyond its flight.</summary>
/// <param name="Plugin">The airline's plugin. For whoever reads the file: the press counts for every airline at the host.</param>
/// <param name="At">The time the press was written down with. It is what tells one press from another.</param>
public sealed record BookingPress(string Plugin, string Host, string From, string To, DateTimeOffset At)
{
    /// <summary>Both are airport codes. Anything else came from a changed file and is neither shown nor compared with a page.</summary>
    public bool RouteKnown => KnownAirports.IsCode(From) && KnownAirports.IsCode(To);

    /// <summary>Never the content: a line of the log may hold this.</summary>
    public override string ToString() => nameof(BookingPress);
}

/// <summary>Whether the note of earlier presses can be used. Without it wayPoint can't tell what may be booked, so it presses nowhere.</summary>
public enum PressNote
{
    Read,
    /// <summary>In use, or no access: it is as it was, and is tried again.</summary>
    CantOpen,
    /// <summary>It opens and says nothing that can be understood. It stays as it is.</summary>
    CantRead,
}

/// <summary>
/// The presses that may have booked, one for each site, over all flights. A press is written here before its click, and goes only once it is
/// known what became of it. A file that can't be used is never written, renamed or deleted here.
/// </summary>
/// <param name="folder">Null: nothing is written, and the presses are kept for this run alone.</param>
public sealed class BookingPressFile(string? folder, Action<string> log)
{
    public const string FileName = "booking-presses.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private List<BookingPress>? _presses;
    private PressNote _note;
    /// <summary>What is held is not in the file yet. The file then holds too much, or what the flight's own record has as well.</summary>
    private bool _unsaved;
    /// <summary>What came while the file could not be opened: done once it can.</summary>
    private readonly List<BookingPress> _toKeep = [];
    private readonly List<DateTimeOffset> _ended = [];

    private string Path_ => Path.Combine(folder!, FileName);
    /// <summary>What could not be read, once the pilot has said that no booking is there. Nothing reads it.</summary>
    private string Aside => Path.Combine(folder!, "booking-presses.unreadable.json");

    public PressNote Note
    {
        get
        {
            Held();
            return _note;
        }
    }

    // The first use reads it.
    private List<BookingPress> Held()
    {
        if (_presses is null) Read();
        return _presses!;
    }

    /// <summary>Reads a file again that could not be used, and writes what is not in it yet.</summary>
    public void Again()
    {
        Held();
        if (_note != PressNote.Read) Read();
        else if (_unsaved) Write(_presses!);
    }

    private void Read()
    {
        (_presses, _note) = ([], PressNote.Read);
        if (folder is null) return;
        try
        {
            var read = JsonSerializer.Deserialize<List<BookingPress?>>(File.ReadAllText(Path_), Json);
            if (read is null || read.Any(p => p is not { Host.Length: > 0, Plugin: not null, From: not null, To: not null } || p.At == default)) _note = PressNote.CantRead;
            else _presses = read.OfType<BookingPress>().ToList();
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }
        catch (JsonException) { _note = PressNote.CantRead; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _note = PressNote.CantOpen; }
        if (_note != PressNote.Read)
        {
            log($"The note of earlier bookings can't be {(_note == PressNote.CantOpen ? "opened" : "read")}: wayPoint books nothing until it can.");
            return;
        }
        var changed = _presses.RemoveAll(p => _ended.Any(p.At.EqualsExact)) > 0;
        foreach (var press in _toKeep.Where(p => Of(p.Host) is null))
        {
            _presses.Add(press);
            changed = true;
        }
        _ended.Clear();
        _toKeep.Clear();
        if (changed) Write(_presses);
    }

    /// <summary>True: it is in the file. What is held is the caller's to change.</summary>
    private bool Write(List<BookingPress> presses)
    {
        _unsaved = true;
        if (folder is not null)
            try
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path_ + ".tmp", JsonSerializer.Serialize(presses, Json));
                File.Move(Path_ + ".tmp", Path_, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log($"The note of earlier bookings could not be written: {e.GetType().Name}");
                return false;
            }
        _unsaved = false;
        return true;
    }

    /// <summary>The press that may have booked at this site; null when there is none, or when nobody can tell (<see cref="Note"/>).</summary>
    public BookingPress? Of(string host) => Held().Find(p => Site(p.Host).Equals(Site(host), StringComparison.OrdinalIgnoreCase));

    /// <summary>An address typed with and without "www." is one site. Any other host is another one.</summary>
    private static string Site(string host) => host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host[4..] : host;

    /// <summary>The press written down with exactly this time.</summary>
    public BookingPress? Made(DateTimeOffset at) => Held().Find(p => p.At.EqualsExact(at));

    /// <summary>Before the click. False: it is not written, or the site has one already, so nothing may be pressed.</summary>
    public bool Add(BookingPress press)
    {
        if (Note != PressNote.Read || Of(press.Host) is not null) return false;
        List<BookingPress> all = [.. Held(), press];
        var before = _unsaved;
        if (!Write(all))
        {
            _unsaved = before;
            return false;
        }
        _presses = all;
        return true;
    }

    /// <summary>
    /// A press known from its flight's record alone, whose flight is about to be let go. The one the site has already stays. It counts
    /// for this run in any case.
    /// </summary>
    /// <returns>False: it would be forgotten with this run.</returns>
    public bool Keep(BookingPress press)
    {
        // Nothing is pressed anywhere while the file can't be read, now or after a restart.
        if (Note == PressNote.CantRead) return true;
        if (_note == PressNote.CantOpen) Read();
        if (_note != PressNote.Read)
        {
            if (!_toKeep.Any(p => p.At.EqualsExact(press.At))) _toKeep.Add(press);
            _ended.RemoveAll(press.At.EqualsExact);
            return _note == PressNote.CantRead;
        }
        if (Of(press.Host) is null && Made(press.At) is null) _presses!.Add(press);
        else if (!_unsaved) return true;
        return Write(_presses!);
    }

    /// <summary>It is known what became of the press with exactly this time. A write that fails leaves it in the file, the safe side.</summary>
    public void End(DateTimeOffset at)
    {
        _toKeep.RemoveAll(p => p.At.EqualsExact(at));
        if (Note == PressNote.CantOpen && !_ended.Any(at.EqualsExact)) _ended.Add(at);
        if (Held().RemoveAll(p => p.At.EqualsExact(at)) > 0) Write(_presses!);
    }

    /// <summary>
    /// The pilot looked and says that no booking of this press is there. What can't be opened keeps what it holds: that is only the
    /// pilot's word for a flight they have, and the file may know better once it opens.
    /// </summary>
    /// <returns>False: the file still has it, so the site stays held back.</returns>
    public bool Forget(DateTimeOffset at)
    {
        _toKeep.RemoveAll(p => p.At.EqualsExact(at));
        if (Note != PressNote.Read || Made(at) is null) return true;
        var left = _presses!.Where(p => !p.At.EqualsExact(at)).ToList();
        var before = _unsaved;
        if (!Write(left))
        {
            _unsaved = before;
            return false;
        }
        _presses = left;
        return true;
    }

    /// <summary>The same for a file that says nothing: it is kept under another name, and a new one begins empty.</summary>
    /// <returns>False: it is where it was, and still holds every site back.</returns>
    public bool SetAside()
    {
        if (Note != PressNote.CantRead) return false;
        try { File.Move(Path_, Aside, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"The note of earlier bookings could not be set aside: {e.GetType().Name}");
            return false;
        }
        Read();
        if (_note == PressNote.Read) Write(_presses!);
        return _note == PressNote.Read;
    }
}
