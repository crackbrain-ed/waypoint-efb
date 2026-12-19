using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace WayPoint.Core.Apps;

/// <summary>One program the sim starts by itself.</summary>
public sealed record SimStart(string Name, string Path, bool Disabled);

public sealed record SimStarts(bool Readable, IReadOnlyList<SimStart> Entries);

/// <summary>Reads the sim's exe.xml. It is only ever read.</summary>
public static partial class SimStartList
{
    public const int MaxLength = 1024 * 1024;

    [GeneratedRegex("""^\s*<\?xml[^>]*?encoding\s*=\s*["']([A-Za-z0-9._-]+)["']""")]
    private static partial Regex Declared();

    /// <summary>The file's bytes as text, in the encoding it declares: the file normally says Windows-1252.</summary>
    public static string Decode(byte[] file)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var head = Encoding.ASCII.GetString(file, 0, Math.Min(file.Length, 200));
        var encoding = Encoding.UTF8;
        if (Declared().Match(head.TrimStart('?')) is { Success: true } m)
        {
            try { encoding = Encoding.GetEncoding(m.Groups[1].Value); }
            catch (ArgumentException) { }
        }
        using var reader = new StreamReader(new MemoryStream(file), encoding, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    public static SimStarts Parse(string? text)
    {
        if (text is null) return new(true, []);
        if (text.Length > MaxLength) return new(false, []);
        try
        {
            using var reader = XmlReader.Create(new StringReader(text.TrimStart('\uFEFF')),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var document = XDocument.Load(reader);
            return new(true, document.Descendants("Launch.Addon")
                .Select(a => new SimStart(a.Element("Name")?.Value.Trim() ?? "", a.Element("Path")?.Value.Trim().Trim('"') ?? "",
                    string.Equals(a.Element("Disabled")?.Value.Trim(), "True", StringComparison.OrdinalIgnoreCase)))
                .Where(e => e.Path.Length > 0).ToList());
        }
        catch (XmlException) { return new(false, []); }
    }
}
