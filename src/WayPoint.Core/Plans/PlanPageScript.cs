using System.Text.Json;
using WayPoint.Core.Pages;

namespace WayPoint.Core.Plans;

/// <summary>What the planning page said about itself. Values are for display and comparison only.</summary>
public sealed record PageLook(bool Ready, bool SignIn, int Buttons, double Origin, IReadOnlyDictionary<string, string?> Fields, bool Robot = false)
{
    /// <summary>The site's security check stands before the page; nothing on it is read.</summary>
    public static PageLook Checking { get; } = new(true, false, 0, 0, new Dictionary<string, string?>(), Robot: true);

    /// <summary>The options of the type field that are not a plain type; empty where the field is no list.</summary>
    public IReadOnlyList<RawAirframe> Airframes { get; init; } = [];
}

/// <summary>
/// The only script wayPoint runs on a page. It reads the named fields, whether there is a password field and how many
/// "Generate Flight" buttons there are, what the type list offers, and whether a robot check waits, and it clicks nothing
/// but that one button.
/// </summary>
public static class PlanPageScript
{
    private const int Longest = 40, LongestName = 60;

    public const string Source = """
        function (command) {
          var field = function (name) {
            var found = document.getElementsByName(name);
            if (found.length === 1 && typeof found[0].value === 'string') return found[0].value;
            // The page takes the hour and the minute in its address, and shows them in one field: "19 Dec 2026 - 16:05".
            if (found.length === 0 && (name === 'deph' || name === 'depm')) {
              var date = document.getElementsByName('date');
              var m = date.length === 1 && String(date[0].value).match(/^\s*\d{1,2} ?[A-Za-z]{3} ?\d{2,4}(?: -)? (\d{2}):(\d{2})\s*$/);
              if (m) return name === 'deph' ? m[1] : m[2];
            }
            return null;
          };
          var buttons = function () {
            return Array.prototype.filter.call(document.querySelectorAll('button, input[type=submit], #options-generate'), function (b) {
              var words = b.tagName === 'INPUT' ? b.value : b.textContent;
              return String(words).replace(/\s+/g, ' ').trim().toLowerCase() === 'generate flight';
            });
          };
        """ + PageSigns.Robot + PageSigns.SignIn + """
          var airframes = function () {
            var found = document.getElementsByName('type');
            if (found.length !== 1 || found[0].tagName !== 'SELECT') return [];
            var out = [];
            for (var i = 0; i < found[0].options.length && out.length < 100; i++) {
              var option = found[0].options[i];
              var value = String(option.value);
              if (value === '' || /^[A-Za-z0-9]{2,4}$/.test(value)) continue;
              out.push({ value: value.slice(0, 41), text: String(option.text).trim().slice(0, 60) });
            }
            return out;
          };
          var usable = function (b) {
            var style = window.getComputedStyle(b);
            return !b.disabled && b.getClientRects().length > 0 && style.visibility !== 'hidden';
          };
          if (command.do === 'press') {
            if (performance.timeOrigin !== command.origin) return { pressed: false };
            for (var name in command.values) if (field(name) !== command.values[name]) return { pressed: false };
            var one = buttons().filter(usable);
            if (one.length !== 1) return { pressed: false };
            one[0].click();
            return { pressed: true };
          }
          var fields = {};
          command.fields.forEach(function (name) { fields[name] = field(name); });
          return {
            ready: document.readyState !== 'loading',
            signIn: signIn(),
            buttons: buttons().filter(usable).length,
            origin: performance.timeOrigin,
            robot: robot(),
            fields: fields,
            airframes: airframes()
          };
        }
        """;

    public static string Look(IEnumerable<string> names) => JsonSerializer.Serialize(new { @do = "look", fields = names });

    public static string Press(IReadOnlyDictionary<string, string> values, double origin) =>
        JsonSerializer.Serialize(new { @do = "press", origin, values });

    /// <summary>Strict: a wrong shape is null. Names that were never sent are dropped.</summary>
    public static PageLook? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || Bool(root, "ready") is not { } ready || Bool(root, "signIn") is not { } signIn || Bool(root, "robot") is not { } robot
                || !root.TryGetProperty("buttons", out var b) || b.ValueKind != JsonValueKind.Number || !b.TryGetInt32(out var buttons)
                || !root.TryGetProperty("origin", out var o) || o.ValueKind != JsonValueKind.Number || !o.TryGetDouble(out var origin)
                || !root.TryGetProperty("fields", out var f) || f.ValueKind != JsonValueKind.Object) return null;
            Dictionary<string, string?> fields = [];
            foreach (var p in f.EnumerateObject())
            {
                if (!SimBriefAddress.Names.Contains(p.Name)) continue;
                if (p.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)) return null;
                fields[p.Name] = p.Value.GetString() is { } value ? Shown(value) : null;
            }
            List<RawAirframe> airframes = [];
            if (root.TryGetProperty("airframes", out var list))
            {
                if (list.ValueKind != JsonValueKind.Array) return null;
                foreach (var a in list.EnumerateArray().Take(Plans.Airframes.Most))
                {
                    if (a.ValueKind != JsonValueKind.Object || Text(a, "value") is not { } value || Text(a, "text") is not { } text) return null;
                    airframes.Add(new(value, Cut(text, LongestName)));
                }
            }
            return new(ready, signIn, buttons, origin, fields, robot) { Airframes = airframes };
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

    /// <summary>Cut for display. The mark of the cut is in no value wayPoint sends, so a cut value never matches.</summary>
    private static string Shown(string value) => Cut(value, Longest);

    private static string Cut(string value, int longest)
    {
        var clean = new string(value.Where(c => !char.IsControl(c)).ToArray());
        return clean.Length <= longest ? clean : clean[..(longest - 1)] + "…";
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
