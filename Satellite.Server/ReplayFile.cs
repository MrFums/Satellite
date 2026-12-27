using System.IO;
using System.IO.Compression;

namespace Satellite.Server;

internal static class ReplayFile
{
    internal static void Append(TextWriter writer, long elapsed, string report)
    {
        writer.Write(elapsed);
        writer.Write('\t');
        writer.Write(report);
        writer.Write('\n');
    }

    internal static void Pack(string rec)
    {
        var part = rec + ".gz.part";
        using (var from = File.OpenRead(rec))
        using (var to = new GZipStream(File.Create(part), CompressionLevel.Optimal))
        {
            from.CopyTo(to);
        }

        File.Move(part, rec + ".gz", true);
        File.Delete(rec);
    }
}
