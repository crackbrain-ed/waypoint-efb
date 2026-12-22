using System.IO.Compression;

namespace WayPoint.Core.Plugins.Contracts;

/// <summary>Data built into the plugins' own file. A plugin reads no file itself, and none is ever read from beside the program.</summary>
public static class BuiltInFile
{
    /// <param name="beside">Of the plugin: the file it is in is the one looked in.</param>
    /// <param name="name">The name the data was built in under. It is packed with gzip.</param>
    public static byte[] Unpacked(Type beside, string name)
    {
        using var stream = beside.Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"{name} is not in the build");
        return Unpacked(stream);
    }

    /// <param name="name">The name the text was built in under. It is not packed.</param>
    public static string Text(Type beside, string name)
    {
        using var stream = beside.Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException($"{name} is not in the build");
        using var text = new StreamReader(stream);
        return text.ReadToEnd();
    }

    internal static byte[] Unpacked(Stream packed)
    {
        using var unzip = new GZipStream(packed, CompressionMode.Decompress);
        using var held = new MemoryStream();
        unzip.CopyTo(held);
        return held.ToArray();
    }
}
