using System.Text.Json;
using WayPoint.Core.Pages;

namespace WayPoint.Core.Network;

/// <summary>What the filing page said about itself. A field that is absent or ambiguous is null. No page text but these values.</summary>
/// <param name="Errors">How many error marks are visible; never their words.</param>
/// <param name="Buttons">Visible "File Plan (FPL)" buttons.</param>
/// <param name="Usable">Those of them that can be pressed.</param>
public sealed record FilingLook(
    bool Ready, bool SignIn, bool Robot, double Origin, int Errors, int Buttons, int Usable, IReadOnlyDictionary<string, string?> Fields)
{
    /// <summary>The site's security check stands before the page; nothing on it is read.</summary>
    public static FilingLook Checking { get; } = new(true, false, true, 0, 0, 0, 0, new Dictionary<string, string?>());
}

/// <summary>
/// The only script wayPoint runs on the filing page. It reads the eight labelled fields, counts error marks and the one
/// button, and clicks nothing but that button, after reading everything again in the same call.
/// </summary>
public static class FilingPageScript
{
    private const int Longest = 4000;

    /// <summary>
    /// The form's own names for its fields, read on the real page on 19 Dec 2026. A field is found by its name; by a label
    /// only where no field has the name.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Named { get; } = new Dictionary<string, string>
    {
        ["callsign"] = "callsign", ["type"] = "aircraft", ["departure"] = "departure", ["destination"] = "arrival",
        ["alternate"] = "alternate", ["level"] = "altitude", ["offBlock"] = "off_block_time", ["route"] = "route",
        ["equipment"] = "equipment", ["transponder"] = "transponder", ["speed"] = "speed", ["eet"] = "enroute_time",
        ["endurance"] = "fuel_time",
    };

    /// <summary>The labels are the way back if the names change.</summary>
    public static IReadOnlyList<(string Field, string Name, IReadOnlyList<string> Labels)> Fields { get; } =
    [
        ("callsign", "callsign", ["Callsign"]),
        ("type", "aircraft type", ["Aircraft Type (ICAO)", "Aircraft Type", "Aircraft"]),
        ("departure", "departure", ["Departure", "Departure Airport"]),
        ("destination", "arrival", ["Arrival", "Destination", "Arrival Airport"]),
        ("alternate", "alternate", ["Alternate", "Alternate Airport"]),
        ("level", "level", ["Altitude (ft)", "Altitude", "Cruising Level", "Level"]),
        ("offBlock", "off block", ["Off Block UTC (HHMM)", "Off Block", "Off Blocks", "Off Block Time", "Departure Time"]),
        ("route", "route", ["Route"]),
    ];

    /// <summary>
    /// The further fields: compared with the plan only where the page has them, and never demanded. The real page has no
    /// field for persons on board, and splits item 18 over many, so neither is compared there.
    /// </summary>
    public static IReadOnlyList<(string Field, string Name, IReadOnlyList<string> Labels)> More { get; } =
    [
        ("equipment", "equipment", ["Equipment (ICAO/FAA)", "Equipment", "Aircraft Equipment"]),
        ("transponder", "transponder", ["Transponder", "Surveillance"]),
        ("speed", "cruise speed", ["Airspeed (knots)", "Cruise Speed", "Cruising Speed", "True Airspeed", "Speed"]),
        ("eet", "time enroute", ["Enroute Time (HHMM)", "EET", "Enroute Time", "Time Enroute", "Estimated Enroute Time"]),
        ("endurance", "endurance", ["Fuel Endurance (HHMM)", "Endurance", "Fuel Endurance", "Fuel on Board"]),
        ("pob", "persons on board", ["Persons on Board", "POB"]),
        ("remarks", "remarks", ["Remarks", "Other Information"]),
    ];

    private static IEnumerable<(string Field, string Name, IReadOnlyList<string> Labels)> All => Fields.Concat(More);

    public const string Button = "File Plan (FPL)";

    private const string Body = """
          var words = function (text) {
            return String(text || '').replace(/\s+/g, ' ').replace(/^\s*\*\s*/, '').replace(/\s*[*:]\s*$/, '').trim().toLowerCase();
          };
          var controls = 'input, textarea, select';
          var field = function (id) {
            var names = table[id];
            var own = Array.prototype.filter.call(document.querySelectorAll(controls), function (el) {
              return el.name === named[id] && el.type !== 'hidden';
            });
            if (own.length > 0) return own.length === 1 ? own[0].value : null;
            var found = [];
            var take = function (el) { if (el && el.matches(controls) && found.indexOf(el) < 0) found.push(el); };
            Array.prototype.forEach.call(document.querySelectorAll('label'), function (l) {
              if (names.indexOf(words(l.textContent)) >= 0) take(l.control);
            });
            Array.prototype.forEach.call(document.querySelectorAll('[aria-label]'), function (el) {
              if (names.indexOf(words(el.getAttribute('aria-label'))) >= 0) take(el);
            });
            return found.length === 1 && typeof found[0].value === 'string' ? found[0].value : null;
          };
          var visible = function (el) {
            return el.getClientRects().length > 0 && window.getComputedStyle(el).visibility !== 'hidden';
          };
          var buttons = function () {
            return Array.prototype.filter.call(document.querySelectorAll('button, input[type=submit], input[type=button]'), function (b) {
              return words(b.tagName === 'INPUT' ? b.value : b.textContent) === button && visible(b);
            });
          };
          var usable = function () {
            return buttons().filter(function (b) { return !b.disabled && b.getAttribute('aria-disabled') !== 'true'; });
          };
          var errors = function () {
            return Array.prototype.filter.call(document.querySelectorAll('[role=alert], [aria-invalid=true]'), function (el) {
              return visible(el) && (el.getAttribute('aria-invalid') === 'true' || words(el.textContent) !== '');
            }).length;
          };
          var read = function () {
            var values = {};
            for (var name in table) values[name] = field(name);
            return values;
          };
          if (command.do === 'press') {
            if (performance.timeOrigin !== command.origin) return { pressed: false };
            var now = read();
            for (var name in core) if (typeof command.values[name] !== 'string' || now[name] !== command.values[name]) return { pressed: false };
            for (var more in command.values) if (now[more] !== command.values[more]) return { pressed: false };
            var one = usable();
            if (errors() !== 0 || buttons().length !== 1 || one.length !== 1) return { pressed: false };
            one[0].click();
            return { pressed: true };
          }
          return {
            ready: document.readyState !== 'loading',
            signIn: signIn(),
            robot: robot(),
            origin: performance.timeOrigin,
            errors: errors(),
            buttons: buttons().length,
            usable: usable().length,
            fields: read()
          };
        }
        """;

    public static string Source { get; } =
        "function (command) {\n"
        + $"var table = {JsonSerializer.Serialize(All.ToDictionary(f => f.Field, f => f.Labels.Select(l => l.ToLowerInvariant()).ToArray()))};\n"
        + $"var named = {JsonSerializer.Serialize(Named)};\n"
        + $"var core = {JsonSerializer.Serialize(Fields.ToDictionary(f => f.Field, f => true))};\n"
        + $"var button = {JsonSerializer.Serialize(Button.ToLowerInvariant())};\n"
        + PageSigns.Robot + PageSigns.SignIn + Body;

    public static string Look() => JsonSerializer.Serialize(new { @do = "look" });

    public static string Press(IReadOnlyDictionary<string, string> values, double origin) =>
        JsonSerializer.Serialize(new { @do = "press", origin, values });

    /// <summary>Strict: a wrong shape is null. Names that were never asked for are dropped.</summary>
    public static FilingLook? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || Bool(root, "ready") is not { } ready || Bool(root, "signIn") is not { } signIn || Bool(root, "robot") is not { } robot
                || !root.TryGetProperty("origin", out var o) || o.ValueKind != JsonValueKind.Number || !o.TryGetDouble(out var origin)
                || Count(root, "errors") is not { } errors || Count(root, "buttons") is not { } buttons || Count(root, "usable") is not { } usable
                || !root.TryGetProperty("fields", out var f) || f.ValueKind != JsonValueKind.Object) return null;
            Dictionary<string, string?> fields = [];
            foreach (var (name, _, _) in All)
            {
                if (!f.TryGetProperty(name, out var v)) { fields[name] = null; continue; }
                if (v.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)) return null;
                fields[name] = v.GetString() is { Length: <= Longest } value ? value : null;
            }
            return new(ready, signIn, robot, origin, errors, buttons, usable, fields);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    public static bool Pressed(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object && Bool(doc.RootElement, "pressed") == true;
        }
        catch (JsonException) { return false; }
    }

    private static bool? Bool(JsonElement root, string name) => root.TryGetProperty(name, out var v)
        && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;

    private static int? Count(JsonElement root, string name) => root.TryGetProperty(name, out var v)
        && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) && n >= 0 ? n : null;
}
