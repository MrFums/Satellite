using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using SPTarkov.Server.Core.Servers.Http;

namespace Satellite.Server;

// api/limits (and what deletes recorded raids, below) SPT answers through its own web pages' way in, after it has
// looked at who's signed in: SPT hands a mod's other requests over before that. So who is an administrator is SPT's to say, on
// the server's own PC and through a proxy too.
[Route("satellite/api/limits")]
public class LimitsController(IEnumerable<IHttpListener> listeners) : ControllerBase
{
    [HttpGet]
    [HttpPost]
    public Task Limits() => listeners.OfType<LiveMapRoute>().First().LimitsAsked(HttpContext, HttpContext.RequestAborted);
}

#if RECORDING
// Deleting recorded raids, and how many are kept (which deletes the ones over it): an administrator's alone, as above.
[Route("satellite/api/history")]
public class DeletingController(IEnumerable<IHttpListener> listeners) : ControllerBase
{
    [HttpPost("delete")]
    [HttpPost("deleteAll")]
    [HttpPost("keep")]
    public Task Delete() => listeners.OfType<LiveMapRoute>().First().DeletingAsked(HttpContext, HttpContext.RequestAborted);
}
#endif

// What the map may show, for everybody: config.jsonc's "markers" and "layers", and the same two under "history". Read
// once, and changed from the page (Settings, What everyone sees) by an administrator of the SPT server: whoever is
// signed in as one on SPT's own web page, or is let in there as one without a password (on the server's own PC, as SPT
// ships). A change is written into config.jsonc, its comments kept, and counts from the next report on.
public partial class LiveMapRoute
{
    // Everything worked out from the four lists, made together and swapped whole, so a change is never half in.
    private sealed class Limits(string[] off, string[] historyOff, string[] layersOff, string[] historyLayersOff)
    {
        public readonly string[] Off = off, HistoryOff = historyOff, LayersOff = layersOff, HistoryLayersOff = historyLayersOff;
        // off for the live map and Raid history both
        public readonly string[] BothOff = off.Intersect(historyOff).ToArray(), BothLayersOff = layersOff.Intersect(historyLayersOff).ToArray();
        // off for the live map alone, and for Raid history alone
        public readonly string[] LiveOnlyOff = off.Except(historyOff).ToArray(), LiveOnlyLayersOff = layersOff.Except(historyLayersOff).ToArray();
        public readonly string[] RecordOnlyOff = historyOff.Except(off).ToArray(), RecordOnlyLayersOff = historyLayersOff.Except(layersOff).ToArray();
        // what the game plugin is told it needn't send, while raids aren't recorded and while they are
        public readonly string Answer = AnswerOf(off, layersOff);
        public readonly string AnswerBoth = AnswerOf(off.Intersect(historyOff).ToArray(), layersOff.Intersect(historyLayersOff).ToArray());
        // the live map's, for the pages ("event: limits")
        public readonly string Page = new JsonObject { ["off"] = OffList(off), ["layersOff"] = LayerList(layersOff) }.ToJsonString();

        private static string AnswerOf(string[] kinds, string[] layers) =>
            ",\"off\":" + OffList(kinds).ToJsonString() + ",\"layers\":" + LayerList(layers).ToJsonString();
    }

    private readonly Lock _limitsLock = new();
    private volatile Limits? _limits;

    private Limits Allowed
    {
        get
        {
            if (_limits is { } known)
            {
                return known;
            }

            lock (_limitsLock)
            {
                return _limits ??= ReadLimits();
            }
        }
    }

    private Limits ReadLimits()
    {
        var read = new Limits(ReadOff(false), ReadOff(true), ReadLayersOff(false), ReadLayersOff(true));
#if RECORDING
        var apart = read.LiveOnlyOff.Concat(read.LiveOnlyLayersOff).ToArray();
        if (apart.Length > 0 && RecordOn())
        {
            logger.Info($"[Satellite] Raid history records what the live map keeps off ({string.Join(", ", apart)}): a raid opens on the History tab once it's over.");
        }
#endif
        return read;
    }

    // ---- the page's side --------------------------------------------------------------------------------------------

    // GET api/limits: {"admin":false}, or for an administrator {"admin":true,"history":true when raids can be recorded,
    // "markers":[[key, the kind, live, history],..],"layers":[[key, the layer, live, history],..]} (live, history: shown)
    // POST {"key":"bosses","layer":false,"history":false,"on":false}: one of them changed; answered as GET is. The page
    // sends X-Satellite with it, which another site's page can't do unasked, so none can change them behind an
    // administrator's back.
    internal async Task LimitsAsked(HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        var admin = IsAdmin(context);
        if (!HttpMethods.IsPost(context.Request.Method))
        {
            await SendJson(context, LimitsFor(admin), cancellationToken);
            return;
        }

        if (!admin || !context.Request.Headers.ContainsKey("X-Satellite"))
        {
            context.Response.StatusCode = 403;
            return;
        }

        string key;
        bool layer, history, on;
        try
        {
            using var sent = JsonDocument.Parse(await ReadBody(context, cancellationToken));
            var root = sent.RootElement;
            key = root.GetProperty("key").GetString() ?? "";
            layer = root.GetProperty("layer").GetBoolean();
            history = root.GetProperty("history").GetBoolean();
            on = root.GetProperty("on").GetBoolean();
        }
        catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            context.Response.StatusCode = 400;
            return;
        }

        if (!(layer ? LayerSwitches.Any(s => s.Key == key) : Switches.Any(s => s.Key == key)))
        {
            context.Response.StatusCode = 400;
            return;
        }

        if (!SetLimit(key, layer, history, on))
        {
            context.Response.StatusCode = 500;
            return;
        }

        await SendJson(context, LimitsFor(true), cancellationToken);
    }

    private static bool IsAdmin(HttpContext context) =>
        context.User.Identity?.IsAuthenticated == true && context.User.HasClaim("isAdministrator", "true");

#if RECORDING
    // POST api/history/delete?id=, api/history/deleteAll, api/history/keep?keep=&mb=&per= (see Recorder): 403 for
    // anybody but an administrator
    internal async Task DeletingAsked(HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (!IsAdmin(context) || !context.Request.Headers.ContainsKey("X-Satellite"))
        {
            context.Response.StatusCode = 403;
            return;
        }

        var path = context.Request.Path.Value ?? "";
        var done = path.EndsWith("/deleteAll", StringComparison.OrdinalIgnoreCase) ? DeleteAllRecordings()
            : path.EndsWith("/keep", StringComparison.OrdinalIgnoreCase) ? SaveKeep(context)
            : DeleteRecording(context.Request.Query["id"].ToString());
        await SendJson(context, done, cancellationToken);
    }
#endif

    private string LimitsFor(bool admin)
    {
        if (!admin)
        {
            return "{\"admin\":false}";
        }

        var now = Allowed;
        var markers = new JsonArray();
        foreach (var (key, kind) in Switches)
        {
            markers.Add(new JsonArray(key, kind, !now.Off.Contains(kind), !now.HistoryOff.Contains(kind)));
        }

        var layers = new JsonArray();
        foreach (var (key, layer) in LayerSwitches)
        {
            layers.Add(new JsonArray(key, layer, !now.LayersOff.Contains(layer), !now.HistoryLayersOff.Contains(layer)));
        }

#if RECORDING
        const bool history = true;
#else
        const bool history = false;
#endif
        return new JsonObject { ["admin"] = true, ["history"] = history, ["markers"] = markers, ["layers"] = layers }.ToJsonString();
    }

    // one of them written into config.jsonc and taken up at once; false when it couldn't be written (nothing changes)
    private bool SetLimit(string key, bool layer, bool history, bool on)
    {
        lock (_limitsLock)
        {
            var section = layer ? "layers" : "markers";
            try
            {
                var file = ConfigFile();
                lock (ConfigLock)
                {
                    var text = File.Exists(file) ? File.ReadAllText(file) : "{\n}\n";
                    File.WriteAllText(file, WithSwitch(text, history ? ["history", section, key] : [section, key], on));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                logger.Warning($"[Satellite] Couldn't change {section}.{key} in config.jsonc: {ex.Message}");
                return false;
            }

            var was = Allowed;
            var name = layer ? LayerSwitches.First(s => s.Key == key).Layer : Switches.First(s => s.Key == key).Kind;
            string[] With(string[] list, bool mine) => !mine ? list : on ? list.Where(k => k != name).ToArray() : list.Append(name).Distinct().ToArray();
            _limits = new Limits(With(was.Off, !layer && !history), With(was.HistoryOff, !layer && history),
                With(was.LayersOff, layer && !history), With(was.HistoryLayersOff, layer && history));
        }

        // what's kept from before the change, for the pages: the loot made again, and the last report cut anew
        foreach (var session in _sessions.Values)
        {
            if (session.LastFull is { } last)
            {
                session.LastFull = Recut(last);
            }

            if (session.Things != null)
            {
                Interlocked.Increment(ref session.ThingsSent);
            }
        }

        return true;
    }

    // a full report from before a change, without what the live map now keeps off
    private string Recut(string report)
    {
        if (!report.StartsWith("{\"t\":\"full\"", StringComparison.Ordinal))
        {
            return report;
        }

        var now = Allowed;
        var node = JsonNode.Parse(Cut(report, now.Off, now.Off, [], _ => { }))!.AsObject();
        node["off"] = OffList(now.Off);
        node["layersOff"] = LayerList(now.LayersOff);
        if (now.LayersOff.Contains("brains"))
        {
            DropBrains(node);
        }

        return node.ToJsonString();
    }

    // config.jsonc's text with the switch at path set, everything else in it (comments, spacing) as it was. A section or
    // switch that isn't there is put in.
    internal static string WithSwitch(string text, string[] path, bool on)
    {
        var bytes = Encoding.UTF8.GetBytes(text.TrimStart('\uFEFF'));
        var value = on ? "true" : "false";
        // the deepest part of the path that's there: just after its section's "{", and how many names of it were found
        int inside = -1, found = 0, depth = 0;
        var empty = false;
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        while (reader.Read())
        {
            if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
            {
                if (depth++ == 0)
                {
                    inside = (int)reader.BytesConsumed;
                }
            }
            else if (reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray)
            {
                // (the section it should be in ends without it)
                if (depth-- == found + 1)
                {
                    break;
                }
            }
            else if (reader.TokenType == JsonTokenType.PropertyName && depth == found + 1)
            {
                var ours = reader.ValueTextEquals(path[found]);
                reader.Read();
                if (!ours)
                {
                    reader.Skip();
                    continue;
                }

                if (found == path.Length - 1 || reader.TokenType != JsonTokenType.StartObject)
                {
                    // the switch itself (or something that isn't a section where one should be): the value replaced
                    var from = (int)reader.TokenStartIndex;
                    reader.Skip();
                    return Splice(from, (int)reader.BytesConsumed, Nested(found + 1));
                }

                found++;
                depth++;
                inside = (int)reader.BytesConsumed;
            }
        }

        if (inside < 0)
        {
            throw new JsonException("no settings in it");
        }

        // (a comma after it unless nothing follows in that section)
        var rest = new Utf8JsonReader(bytes.AsSpan(inside - 1), new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        rest.Read();
        empty = rest.Read() && rest.TokenType == JsonTokenType.EndObject;
        return Splice(inside, inside, "\n" + new string(' ', 2 * (found + 1)) + JsonSerializer.Serialize(path[found]) + ": " + Nested(found + 1) + (empty ? "\n" : ","));

        // the value, in the sections of the path that come after the first so many names
        string Nested(int names)
        {
            var made = value;
            for (var i = path.Length - 1; i >= names; i--)
            {
                made = "{ " + JsonSerializer.Serialize(path[i]) + ": " + made + " }";
            }

            return made;
        }

        string Splice(int from, int to, string with) =>
            Encoding.UTF8.GetString(bytes, 0, from) + with + Encoding.UTF8.GetString(bytes, to, bytes.Length - to);
    }
}
