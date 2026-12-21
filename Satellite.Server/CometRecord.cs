using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;

namespace Satellite.Server;

// Reader for historical decision archives.
public partial class LiveMapRoute
{
    private async Task SendCometDebug(HttpContext context, CancellationToken token)
    {
        var q = context.Request.Query;
        var id = q["id"].ToString();
        if (!RaidId().IsMatch(id) || q["p"].ToString().Length > 64 || q["filter"].ToString().Length > 80)
        {
            context.Response.StatusCode = 400;
            return;
        }

        var path = Path.Combine(HistoryFolder, id + ".comet.gz");
        if (!File.Exists(path))
        {
            await SendJson(context, "{\"none\":true}", token);
            return;
        }

        int.TryParse(q["cursor"], out var cursor);
        // (the page's playhead can be a fraction of a millisecond)
        double.TryParse(q["at"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var atMs);
        var at = double.IsFinite(atMs) ? (long)Math.Clamp(atMs, 0, long.MaxValue) : 0L;
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 65536, true);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        var page = await CometDebugPage.Read(reader, q["p"].ToString(), q["filter"].ToString(), Math.Max(0, at),
            Math.Max(0, cursor), q["sum"] == "1", token);
        await SendJson(context, Packed(page.ToJsonString()), token);
    }

    // GET api/history/comet?id=<raid>&p=<profile id>: that one's decisions, {"ev":[{"t":ms,"d":{...}},..]}, oldest
    // first; with &sum=1, COMET's reports of the whole raid instead (recorded with history.cometDebug). {"none":true}:
    // the raid has none recorded.
    private async Task SendComet(HttpContext context, string id, string profile, bool summaries, CancellationToken cancellationToken)
    {
        var file = Path.Combine(HistoryFolder, id + ".comet.gz");
        if (!RaidId().IsMatch(id) || !File.Exists(file) || !summaries && (profile.Length == 0 || profile.Length > 64))
        {
            await SendJson(context, "{\"none\":true}", cancellationToken);
            return;
        }

        var answer = new StringBuilder(1 << 16).Append("{\"ev\":[");
        var first = true;
        try
        {
            await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, true);
            await using var unpacked = new GZipStream(stream, CompressionMode.Decompress);
            using var reader = new StreamReader(unpacked, Encoding.UTF8);
            string? line;
            while ((line = await reader.ReadLineAsync(cancellationToken)) != null)
            {
                // <ms> whose feature stage {...}; a setting's line ("c") isn't a decision
                if (line.Length == 0 || line[0] == 'c')
                {
                    continue;
                }

                var cols = line.Split('\t', 5);
                if (cols.Length < 5 || !(summaries ? cols[3] == "summary" && cols[2].StartsWith("T0", StringComparison.Ordinal) : cols[1] == profile))
                {
                    continue;
                }

                if (!first)
                {
                    answer.Append(',');
                }

                first = false;
                answer.Append("{\"t\":").Append(cols[0]).Append(",\"d\":").Append(cols[4]).Append('}');
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            // what could be read of it (a raid going on, or a file cut short)
        }

        await SendJson(context, answer.Append("]}").ToString(), cancellationToken);
    }
}
