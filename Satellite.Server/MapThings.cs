using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using SPTarkov.Server.Core.Models.Common;

namespace Satellite.Server;

// What's on a location besides the people, as the game plugin reads it.
//
// Places (maps/<location>/places.json): where every container, lock, spawn point, quest place and extract stands. The
// plugin looks them up in every raid; the file is only written again when they changed (a map mod moved something).
// It is meant to be read by other tools as well, so its shape is written down here:
//   {"loc":"TarkovStreets","v":1,"seen":<unix seconds>,"coords":"[east, north, height]...",
//    "boxes":[{"id","tpl","p":[e,n,h],"key"?}],                 containers (tpl: the container's template id)
//    "locks":[{"id","kind","key","p"}],                          doors, trunks... (key: the key's template id)
//    "spawns":[{"p","cat","sides","zone","infil"?}],             cat: Player, Bot, Boss...; sides: Usec, Bear, Savage...
//    "zones":[{"id","p"}],                                       places quests send you
//    "exits":[{"name","text","scav","p"}],                       every extract (text: its name in English)
//    "stops":[{"id","p"}],"route":[[[e,n],..],..]}               the BTR's stops, and its road as lines
//
// Loot (kept in memory for each game, while it's in a raid): {"loc","loose":[[id,tpl,e,n,h,count,quest]],
// "inside":{"box id":[[tpl,count],..]},"open":["lock id",..]}.
//
// Both are sent to the page with "names": {tpl: {"n": name, "s": short name, "p": price in roubles, "q": 1 if a
// quest item, "k": 1 if a key}} for every item they name.
public partial class LiveMapRoute
{
    private const int PlacesFormat = 1;

    // the config's switch for each layer, and the layer as the plugin names it
    private static readonly (string Key, string Layer)[] LayerSwitches =
    [
        ("looseLoot", "loose"), ("containerContents", "contents"), ("locks", "locks"), ("switches", "switches"),
        ("spawnPoints", "spawns"), ("botDetails", "brains"), ("botLoot", "carried")
    ];

    private string[] LayersOff => Allowed.LayersOff;

    private static JsonArray LayerList(string[] layers) => new(layers.Select(k => (JsonNode?)JsonValue.Create(k)).ToArray());

    private JsonArray LayersOffList() => LayerList(LayersOff);

#if RECORDING
    // the layers config.jsonc's "history" "layers" keeps out of the raids recorded (none when it hasn't any)
    private string[] HistoryLayersOff => Allowed.HistoryLayersOff;

    // What the game isn't asked for at all, and what's taken out of what it sends before it goes anywhere: the layers
    // the live map and Raid history both keep off, while raids are recorded; the live map's alone while they aren't.
    private string[] InnerLayersOff() => RecordOn() ? Allowed.BothLayersOff : LayersOff;

    // what only the live map keeps off: recorded, and taken out on the way to the live pages
    private string[] LiveOnlyLayersOff() => RecordOn() ? Allowed.LiveOnlyLayersOff : [];

    // what only Raid history keeps off: taken out of the recording, the live map still showing it
    private string[] RecordOnlyLayersOff() => RecordOn() ? Allowed.RecordOnlyLayersOff : [];

    // the layers off where it goes: Raid history's (a replay) or the live map's
    private string[] LayersOffFor(bool history) => history ? HistoryLayersOff : LayersOff;
#else
    private string[] InnerLayersOff() => LayersOff;

    private static string[] LiveOnlyLayersOff() => [];

    private string[] LayersOffFor(bool history) => LayersOff;
#endif

    // what lies about in a raid without these layers
    private static void DropLayers(JsonObject things, string[] off)
    {
        if (off.Contains("loose"))
        {
            things["loose"] = new JsonArray();
        }

        if (off.Contains("contents"))
        {
            things["inside"] = new JsonObject();
        }

        if (off.Contains("locks"))
        {
            things["open"] = new JsonArray();
        }

        if (off.Contains("carried"))
        {
            things.Remove("carried");
        }
    }

    // "layers" ("history" "layers" for Raid history) in config.jsonc: the ones turned off
    private string[] ReadLayersOff(bool history)
    {
        var off = new List<string>();
        var file = ConfigFile();
        try
        {
            if (File.Exists(file))
            {
                var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
                var config = JsonNode.Parse(File.ReadAllText(file), null, options);
                var layers = history ? config?["history"]?["layers"] : config?["layers"];
                foreach (var (key, layer) in LayerSwitches)
                {
                    if (layers?[key] is JsonValue value && value.TryGetValue<bool>(out var on) && !on)
                    {
                        off.Add(layer);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            logger.Warning($"[Satellite] Couldn't read the layers in config.jsonc, so all of them may be shown: {ex.Message}");
        }

        if (off.Count > 0)
        {
            logger.Info(history
                ? $"[Satellite] config.jsonc keeps these layers out of Raid history: {string.Join(", ", off)}."
                : $"[Satellite] config.jsonc keeps these layers off the live map: {string.Join(", ", off)}.");
        }

        return off.ToArray();
    }

    // ---- places ---------------------------------------------------------------------------------------------------

    private readonly Dictionary<string, string> _places = new(StringComparer.Ordinal);

    // POST api/places: the places on the location the game is in. Saved when they differ from what's kept.
    private async Task SavePlaces(MongoId sessionId, HttpContext context, CancellationToken cancellationToken)
    {
        if (GameSession(sessionId) == null)
        {
            context.Response.StatusCode = 403;
            return;
        }

        var sent = JsonNode.Parse(await ReadBody(context, cancellationToken)) as JsonObject;
        var location = sent?["loc"] is JsonValue loc && loc.TryGetValue<string>(out var name) ? name : "";
        if (sent == null || !LocationName().IsMatch(location))
        {
            context.Response.StatusCode = 400;
            return;
        }

        // only what has the shape it should, in the order it's described in
        var kept = new JsonObject { ["loc"] = location, ["v"] = PlacesFormat };
        var lists = new JsonObject();
        foreach (var list in PlaceLists)
        {
            lists[list] = list == "route" ? Lines(sent[list]) : Plain(sent[list], 20_000);
        }

        var print = lists.ToJsonString();
        var folder = Path.Combine(MapsFolder, location);
        var file = Path.Combine(folder, "places.json");
        var same = false;
        lock (_mapsLock)
        {
            if (File.Exists(file))
            {
                try
                {
                    var old = JsonNode.Parse(File.ReadAllText(file)) as JsonObject;
                    var oldLists = new JsonObject();
                    foreach (var list in PlaceLists)
                    {
                        oldLists[list] = old?[list]?.DeepClone();
                    }

                    // nothing moved
                    same = oldLists.ToJsonString() == print;
                }
                catch (JsonException)
                {
                    // a broken file is written again
                }
            }

            if (!same)
            {
                Write(kept, lists, folder, file, location);
            }
        }

        await SendJson(context, same ? "{\"saved\":false}" : "{\"saved\":true}", cancellationToken);
    }

    // writes places.json (under _mapsLock)
    private void Write(JsonObject kept, JsonObject lists, string folder, string file, string location)
    {
        kept["seen"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        kept["coords"] = "[east, north, height] in metres: the game's own x, z and y";
        foreach (var (key, value) in lists.ToList())
        {
            lists.Remove(key);
            kept[key] = value;
        }

        Directory.CreateDirectory(folder);
        var text = kept.ToJsonString();
        File.WriteAllText(file, text);
        _places[location] = text;
    }

    private static readonly string[] PlaceLists = ["boxes", "locks", "switches", "spawns", "zones", "exits", "stops", "route"];

    // Lines of points: [[[east,north],..],..] (the BTR's road). Anything else comes back empty.
    private static JsonArray Lines(JsonNode? lines)
    {
        var kept = new JsonArray();
        if (lines is not JsonArray all)
        {
            return kept;
        }

        foreach (var line in all)
        {
            if (kept.Count >= 500 || line is not JsonArray points || points.Count < 2 || points.Count > 5000)
            {
                continue;
            }

            var clean = new JsonArray();
            foreach (var point in points)
            {
                if (point is JsonArray pair && pair.Count == 2 && pair.All(n => n is JsonValue v && v.TryGetValue<double>(out var d) && double.IsFinite(d)))
                {
                    clean.Add(new JsonArray(pair[0]!.GetValue<double>(), pair[1]!.GetValue<double>()));
                }
            }

            if (clean.Count >= 2)
            {
                kept.Add(clean);
            }
        }

        return kept;
    }

    // A list of flat objects: strings, numbers, true or false, and lists of up to three numbers. Anything else in
    // them is dropped; a list that isn't one comes back empty.
    // a number in JSON, or NaN
    private static double Number(JsonNode? node) => node is JsonValue v && v.TryGetValue<double>(out var d) ? d : double.NaN;

    private static JsonArray Plain(JsonNode? list, int most)
    {
        var kept = new JsonArray();
        if (list is not JsonArray items)
        {
            return kept;
        }

        foreach (var item in items)
        {
            if (kept.Count >= most || item is not JsonObject thing)
            {
                continue;
            }

            var clean = new JsonObject();
            foreach (var (key, value) in thing)
            {
                if (key.Length > 16)
                {
                    continue;
                }

                switch (value)
                {
                    case JsonValue v when v.TryGetValue<string>(out var text) && text.Length <= 200:
                        clean[key] = text;
                        break;
                    case JsonValue v when v.TryGetValue<double>(out var number) && double.IsFinite(number):
                        clean[key] = number;
                        break;
                    case JsonValue v when v.TryGetValue<bool>(out var flag):
                        clean[key] = flag;
                        break;
                    case JsonArray numbers when numbers.Count is > 0 and <= 3
                        && numbers.All(n => n is JsonValue nv && nv.TryGetValue<double>(out var d) && double.IsFinite(d)):
                        clean[key] = new JsonArray(numbers.Select(n => (JsonNode?)JsonValue.Create(n!.GetValue<double>())).ToArray());
                        break;
                }
            }

            kept.Add(clean);
        }

        return kept;
    }

    // GET api/places?loc=: a location's places, without the layers config.jsonc keeps off, with the names of the
    // containers and keys in them, and of the BTR's stops in the page's language (&lang=de);
    // {"loc":..,"none":true} when there are none yet
    private Answer PlacesFor(string location, bool history = false, string language = "")
    {
        location = WithoutSnow(location);
        if (!LocationName().IsMatch(location))
        {
            return new Answer("{\"none\":true}", null);
        }

        // (a replay's are kept apart: Raid history may show layers and extracts the live map keeps off)
        if (!GameLanguages.ContainsKey(language))
        {
            language = "en";
        }

        var sentKey = (history ? location + "#history" : location) + "#" + language;
        var under = Allowed;

        string? text;
        lock (_mapsLock)
        {
            // made already, of the places as they still are
            if (_places.TryGetValue(location, out text) && _placesSent.TryGetValue(sentKey, out var sent) && ReferenceEquals(sent.From, text) && ReferenceEquals(sent.Under, under)
                && _placesFlea.GetValueOrDefault(sentKey) == _fleaVersion)
            {
                return sent.Sent;
            }

            text = PlacesText(location);
        }

        if (text == null || JsonNode.Parse(text) is not JsonObject places)
        {
            return new Answer(new JsonObject { ["loc"] = location, ["none"] = true }.ToJsonString(), null);
        }

        var off = LayersOffFor(history);
        if (off.Contains("locks"))
        {
            places["locks"] = new JsonArray();
        }

        if (off.Contains("switches"))
        {
            places["switches"] = new JsonArray();
        }

        if (off.Contains("spawns"))
        {
            places["spawns"] = new JsonArray();
        }
        else
        {
            places["bosses"] = Bosses(location);
        }

        // the extracts are a kind of marker: config.jsonc's markers.extracts keeps these off too
#if RECORDING
        if ((history ? HistoryOff : Off).Contains("Extract"))
#else
        if (Off.Contains("Extract"))
#endif
        {
            places["exits"] = new JsonArray();
        }

        var named = new HashSet<string>();
        foreach (var list in new[] { "boxes", "locks" })
        {
            foreach (var thing in places[list] as JsonArray ?? [])
            {
                foreach (var key in new[] { "tpl", "key" })
                {
                    if (thing?[key] is JsonValue v && v.TryGetValue<string>(out var tpl))
                    {
                        named.Add(tpl);
                    }
                }
            }
        }

        places["names"] = Names(named);
        if (places["stops"] is JsonArray { Count: > 0 })
        {
            places["stopNames"] = StopNames(location, language);
        }

        var answer = Packed(places.ToJsonString());
        lock (_mapsLock)
        {
            _placesSent[sentKey] = (text, under, answer);
            _placesFlea[sentKey] = _fleaVersion;
        }

        return answer;
    }

    // the page's languages (web/lang.js), by what the game calls each
    private static readonly Dictionary<string, string> GameLanguages = new(StringComparer.Ordinal)
    {
        ["en"] = "en", ["ru"] = "ru", ["zh"] = "ch", ["de"] = "ge", ["fr"] = "fr", ["es"] = "es", ["pt"] = "po", ["pl"] = "pl", ["ja"] = "jp", ["ko"] = "kr"
    };

    // What the BTR's driver calls each of a location's stops, by the stop's id: {"p4":"Sawmill",..}. The game puts the
    // text's key together from the location's id and the stop's own (BtrController, SubServicePlayerLine):
    // "Trading/Dialog/PlayerTaxi/Woods/p4/Name". The ones with no text (p9 and up) are where it drives onto the map and
    // off it: he never offers those.
    private JsonObject StopNames(string location, string language)
    {
        var names = new JsonObject();
        var start = "Trading/Dialog/PlayerTaxi/" + location.Split('~')[0] + "/";
        const string End = "/Name";
        try
        {
            // English first, so a stop the other language hasn't got still has a name
            foreach (var game in new[] { "en", GameLanguages[language] }.Distinct())
            {
                foreach (var (key, value) in locales.GetLocaleDb(game) ?? [])
                {
                    if (key.Length > start.Length + End.Length && key.StartsWith(start, StringComparison.Ordinal) && key.EndsWith(End, StringComparison.Ordinal)
                        && !string.IsNullOrWhiteSpace(value))
                    {
                        names[key[start.Length..^End.Length]] = RichText.Plain(value);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            logger.Warning($"[Satellite] Couldn't read the names of the BTR's stops: {ex.Message}");
        }

        return names;
    }

    // a location's places.json, as it's kept; null: none (under _mapsLock)
    private string? PlacesText(string location)
    {
        if (!_places.TryGetValue(location, out var text))
        {
            var file = Path.Combine(MapsFolder, location, "places.json");
            text = File.Exists(file) ? File.ReadAllText(file) : null;
            if (text != null)
            {
                _places[location] = text;
            }
        }

        return text;
    }

    // a location's places as a page is answered, and the places.json text it was made of
    private readonly Dictionary<string, (string From, Limits Under, Answer Sent)> _placesSent = new(StringComparer.Ordinal);

    // the prices each was made with (FleaPrices): made again when Better Flea's change
    private readonly Dictionary<string, int> _placesFlea = new(StringComparer.Ordinal);

    // ---- loot -----------------------------------------------------------------------------------------------------

    // POST api/things: what lies about in the game's raid now. Kept, and the pages told it changed.
    private async Task SaveThings(MongoId sessionId, HttpContext context, CancellationToken cancellationToken)
    {
        var id = GameSession(sessionId);
        if (id == null)
        {
            context.Response.StatusCode = 403;
            return;
        }

        if (!ThingsTaken(id, await ReadBody(context, cancellationToken)))
        {
            context.Response.StatusCode = 400;
            return;
        }

        await SendJson(context, "{\"saved\":true}", cancellationToken);
    }

    // POST api/more: where the raid's containers and quest places stand, once a raid. For the game's pages, only the
    // ones the location's places.json doesn't have (a cache that spawns by chance, a quest place a mod adds), or has
    // somewhere else: some of a location's containers have other ids from raid to raid (about 150 of Streets'), so an id
    // in places.json can be another container in this raid. All of the raid's containers are kept too (Spots), for its
    // recording: a replay goes by them, whatever places.json says by then.
    private async Task SaveMore(MongoId sessionId, HttpContext context, CancellationToken cancellationToken)
    {
        var id = GameSession(sessionId);
        if (id == null)
        {
            context.Response.StatusCode = 403;
            return;
        }

        var sent = JsonNode.Parse(await ReadBody(context, cancellationToken)) as JsonObject;
        var location = sent?["loc"] is JsonValue loc && loc.TryGetValue<string>(out var name) ? name : "";
        if (sent == null || !LocationName().IsMatch(location))
        {
            context.Response.StatusCode = 400;
            return;
        }

        // the ids places.json has already, and where each stands
        var known = new Dictionary<string, JsonArray?>(StringComparer.Ordinal);
        string? text;
        lock (_mapsLock)
        {
            text = PlacesText(WithoutSnow(location));
        }

        try
        {
            if (text != null && JsonNode.Parse(text) is JsonObject places)
            {
                foreach (var list in new[] { "boxes", "zones" })
                {
                    foreach (var thing in places[list] as JsonArray ?? [])
                    {
                        if (thing?["id"] is JsonValue v && v.TryGetValue<string>(out var thingId))
                        {
                            known[thingId] = thing["p"] as JsonArray;
                        }
                    }
                }
            }
        }
        catch (JsonException)
        {
            // all of them are new, then
        }

        // (a place more than a metre from where places.json has it is another one under the same id)
        bool Same(JsonArray? had, JsonNode? now) =>
            had is { Count: >= 3 } && now is JsonArray { Count: >= 3 } at
            && Math.Pow(Number(had[0]) - Number(at[0]), 2) + Math.Pow(Number(had[1]) - Number(at[1]), 2) + Math.Pow(Number(had[2]) - Number(at[2]), 2) <= 1;

        var allBoxes = Plain(sent["boxes"], 5000);
        JsonArray New(JsonArray all) =>
            new(all.Where(t => t?["id"] is JsonValue v && v.TryGetValue<string>(out var thing) && !(known.TryGetValue(thing, out var had) && Same(had, t["p"])))
                .Select(t => t!.DeepClone()).ToArray());

        var boxes = New(allBoxes);
        var zones = New(Plain(sent["zones"], 5000));
        var session = _sessions.GetOrAdd(id, key => new Session(key));
        session.More = boxes.Count + zones.Count > 0
            ? new JsonObject { ["loc"] = location, ["boxes"] = boxes, ["zones"] = zones }.ToJsonString()
            : null;
        session.Spots = allBoxes.Count > 0 ? new JsonObject { ["loc"] = location, ["boxes"] = allBoxes }.ToJsonString() : null;
        session.SpotsAt = Now;

        // the pages ask for the loot again, which brings them
        session.ThingsMade = null;
        if (session.Things != null)
        {
            var count = Interlocked.Increment(ref session.ThingsSent);
            Publish(session, "{\"t\":\"things\",\"v\":" + count + ",\"loc\":" + JsonSerializer.Serialize(location) + "}");
        }

        await SendJson(context, "{\"saved\":true}", cancellationToken);
    }

    // What lies about in a raid, taken in (by POST, or over the plugin's link): false when it isn't that
    private bool ThingsTaken(string id, byte[] body)
    {
        var sent = JsonNode.Parse(body) as JsonObject;
        var location = sent?["loc"] is JsonValue loc && loc.TryGetValue<string>(out var name) ? name : "";
        if (sent == null || !LocationName().IsMatch(location) || sent["loose"] is not JsonArray
            || sent["inside"] is not JsonObject || sent["open"] is not JsonArray)
        {
            return false;
        }

        // (what only one of the live map and Raid history keeps off is kept, and taken out on its way there: ThingsFor)
        DropLayers(sent, InnerLayersOff());

        var session = _sessions.GetOrAdd(id, key => new Session(key));
        session.Things = sent.ToJsonString();
        var count = Interlocked.Increment(ref session.ThingsSent);
        Publish(session, "{\"t\":\"things\",\"v\":" + count + ",\"loc\":" + JsonSerializer.Serialize(location) + "}");
#if RECORDING
        RecordThings(session);
#endif
        return true;
    }

    // GET api/things[?session=]: what lies about in that game's raid (the game heard from last), with names
    // (record: for the raid's recording, without what only Raid history keeps off; else for the live pages, without
    // what only the live map keeps off)
    private Answer ThingsFor(string? wanted, bool record = false)
    {
        var session = Pick(wanted);
        if (session?.Things is not { } text)
        {
            return new Answer("{\"none\":true}", null);
        }

        // made already for this report: every page watching asks at once when it changes
        var under = Allowed;
        if (!record && session.ThingsMade is { } made && ReferenceEquals(made.From, text) && ReferenceEquals(made.Under, under))
        {
            return made.Sent;
        }

        if (JsonNode.Parse(text) is not JsonObject things)
        {
            return new Answer("{\"none\":true}", null);
        }

        // (all that's off there, not only what the other shows: it may have been kept before that was turned off)
        DropLayers(things, record ? under.HistoryLayersOff : under.LayersOff);

        var named = new HashSet<string>();
        foreach (var row in things["loose"] as JsonArray ?? [])
        {
            if (row is JsonArray r && r.Count > 1 && r[1] is JsonValue v && v.TryGetValue<string>(out var tpl))
            {
                named.Add(tpl);
            }
        }

        var held = (things["inside"] as JsonObject ?? []).Concat(things["carried"] as JsonObject ?? []);
        foreach (var (_, items) in held)
        {
            foreach (var row in items as JsonArray ?? [])
            {
                if (row is JsonArray r && r.Count > 0 && r[0] is JsonValue v && v.TryGetValue<string>(out var tpl))
                {
                    named.Add(tpl);
                }
            }
        }

        // the raid's containers and quest places places.json doesn't have, when they're of this raid's location
        if (session.More is { } moreText && JsonNode.Parse(moreText) is JsonObject more
            && more["loc"]?.GetValue<string>() == things["loc"]?.GetValue<string>())
        {
            more.Remove("loc");
            foreach (var box in more["boxes"] as JsonArray ?? [])
            {
                if (box?["tpl"] is JsonValue v && v.TryGetValue<string>(out var tpl))
                {
                    named.Add(tpl);
                }
            }

            things["more"] = more;
        }

        things["sid"] = session.Id;
        things["v"] = session.ThingsSent;
        things["names"] = Names(named);
        // packed quickly rather than small: it's made again every few seconds of a raid
        var answer = Packed(things.ToJsonString(), System.IO.Compression.CompressionLevel.Fastest);
        if (!record)
        {
            session.ThingsMade = new ThingsAnswer(text, under, answer);
        }

        return answer;
    }

    // ---- names and prices -------------------------------------------------------------------------------------------

    private const string KeyNode = "543be5e94bdc2df1348b4568";
    // what every magazine comes from: a spare one is said to be a magazine on the page, as its short name often says only
    // the gun ("VSS/VAL")
    private const string MagazineNode = "5448bc234bdc2d3c308b4569";
    // the kinds of item said by their full names on the page, their short names not saying what they are: a poster's is
    // the picture ("Ritual" for "Ritual poster", "Rinaki" for "Killa fangirl poster"), a round's or an ammo pack's the
    // round without its calibre ("FMJ" for "5.45x39mm FMJ")
    private static readonly System.Text.RegularExpressions.Regex OpenedCrateRegex =
        new(@"^(?:Opened|Unlocked) (\p{Ll}.*)$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static System.Text.RegularExpressions.Regex OpenedCrate() => OpenedCrateRegex;

    // (BattlePassDocument: game 1.3's season documents, short names only "Test", "User", "Medical", "PMC" and the like:
    // "Test" by a loose spawn on Shoreline looked like something left in by mistake)
    private static readonly HashSet<string> FullNameKinds = new(StringComparer.Ordinal) { "Flyer", "Ammo", "AmmoBox", "BattlePassDocument" };
    // what all money comes from (roubles, dollars, euros, GP coins)
    private const string MoneyNode = "543be5dd4bdc2deb348b4569";

    private bool IsMoney(string id) =>
        MongoId.IsValidMongoId(id) && templates.Items.TryGetValue(new MongoId(id), out var item) && item.Parent.ToString() == MoneyNode;

    private readonly Lock _namesLock = new();
    private Dictionary<string, string>? _locale;
    // the colour a mod gave an item's name in the game's rich text, by item id ("#ff8000"): see NameOf
    private readonly Dictionary<string, string> _tints = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, double>? _handbook;
    // the short names that more than one item goes by, each with its own full name ("Poster", "FMJ", "GEN M3", "BEAR"):
    // an item with one is said by its full name on the page (see SharedShortNames)
    private HashSet<string>? _sharedShort;
    // the families of items told apart by what's in brackets at the end of their names ("TerraGroup Labs keycard (Red)",
    // "Balaclava (Green)") where any one is said by its full name: the rest are too, so one family reads the same
    // (the Red keycard's "Red" is a flare's too, and Black was left as just "Black")
    private HashSet<string>? _fullFamilies;
    // the names of the game's kinds of item ("keycard", "hat", "knife", "fuel"), lower case: a short name that's only
    // one of them says nothing of which it is (Sanitar's "Keycard" is the Keycard with a blue marking), so the page
    // says the full name
    private HashSet<string>? _kindWords;
    private readonly Dictionary<string, JsonObject> _names = new(StringComparer.Ordinal);

    private JsonObject Names(IEnumerable<string> ids)
    {
        var all = new JsonObject();
        lock (_namesLock)
        {
            var mode = PriceMode();
            var seller = mode is "most" or "trader" ? SellerOf() : null;
            foreach (var id in ids)
            {
                if (!_names.TryGetValue(id, out var entry))
                {
                    _names[id] = entry = NameOf(id);
                }

                var copy = entry.DeepClone();
                // handbook prices only (a game without the flea market, FleaPrices), else Better Flea's price, once
                // it's been asked for, over SPT's
                if (copy is JsonObject named && HandbookOnly())
                {
                    _handbook ??= (templates.Handbook?.Items ?? []).GroupBy(i => i.Id.ToString()).ToDictionary(g => g.Key, g => g.First().Price ?? 0);
                    named["p"] = Math.Round(_handbook.GetValueOrDefault(id));
                }
                else if (copy is JsonObject fleaNamed && FleaPrice(id) is { } flea)
                {
                    fleaNamed["p"] = Math.Round(flea);
                }

                // "most": the flea's (as above) or the best trader's, whichever pays more (the trader's for an item
                // the flea won't take); "trader": the best trader's
                if (seller != null && copy is JsonObject sold)
                {
                    var onFlea = mode == "most" && FleaSells(id) && sold["p"] is JsonValue fp && fp.TryGetValue<double>(out var fleaPrice) ? fleaPrice : 0;
                    sold["p"] = Math.Round(Math.Max(onFlea, TraderPrice(id, seller)));
                }

                // money (roubles, dollars, euros, GP coins) is worth what the handbook says whatever the prices: no trader
                // buys roubles, so by a trader's price 20,000 of them were worth 0
                if (copy is JsonObject cash && IsMoney(id))
                {
                    _handbook ??= (templates.Handbook?.Items ?? []).GroupBy(i => i.Id.ToString()).ToDictionary(g => g.Key, g => g.First().Price ?? 0);
                    var face = _handbook.GetValueOrDefault(id);
                    if (face > 0 && !(cash["p"] is JsonValue cp && cp.TryGetValue<double>(out var had) && had >= face))
                    {
                        cash["p"] = Math.Round(face);
                    }
                }

                all[id] = copy;
            }
        }

        return all;
    }

    // the English texts of items, quests and the rest (under _namesLock)
    private Dictionary<string, string> Locale()
    {
        if (_locale == null)
        {
            // SPT writes "<id> Name", some mods "<id> name": both are looked up the same
            _locale = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var (key, value) in locales.GetLocaleDb("en") ?? [])
                {
                    // (without the rich text some mods add to names, but with an item name's colour: see RichText)
                    if (key.EndsWith(" Name", StringComparison.OrdinalIgnoreCase) && RichText.Colour(value) is { } tint)
                    {
                        _tints[key[..^5]] = tint;
                    }

                    _locale[key] = RichText.Plain(value);
                }
            }
            catch (Exception ex)
            {
                logger.Warning($"[Satellite] Couldn't read the item names: {ex.Message}");
            }
        }

        return _locale;
    }

    // what sort of container a template is, by the game's own name for it, for the page to draw it by. 1.3.5 renamed the
    // map containers to lc_* (lc_bag_sport, lc_furn_register...); the 4.1 names are kept for the ones that weren't.
    private static readonly (Regex Name, string Sort)[] ContainerSorts =
    [
        (new Regex("^(Safe|lc_safe|lc_furn_gunsafe)", RegexOptions.IgnoreCase), "safe"),
        (new Regex("^(CashRegister|lc_furn_register)", RegexOptions.IgnoreCase), "register"),
        (new Regex("^(Drawer|lc_furn_drawer)", RegexOptions.IgnoreCase), "drawer"),
        (new Regex("^(SportBag|suitcase|lc_bag_sport|lc_bag_suitcase|lc_bag_wallet)", RegexOptions.IgnoreCase), "bag"),
        (new Regex("^(Jacket|lc_cloth_jacket)", RegexOptions.IgnoreCase), "jacket"),
        (new Regex("^(ToolBox|tools|lc_bag_tool)", RegexOptions.IgnoreCase), "tools"),
        (new Regex("^(PCblock|lc_furn_pc)", RegexOptions.IgnoreCase), "pc"),
        (new Regex("^(GrenadeBox|lc_crate_grenade)", RegexOptions.IgnoreCase), "grenade"),
        (new Regex("^(terraWBox|AmmoBox|WeaponBox|lc_crate_ammo|lc_crate_weapon_(long|sqr))", RegexOptions.IgnoreCase), "weapon"),
        (new Regex("^(MedBag|MedBox|meds|lc_bag_med|lc_crate_med|lc_drop_med)", RegexOptions.IgnoreCase), "med"),
        (new Regex("^(Food|lc_crate_food)", RegexOptions.IgnoreCase), "food"),
        (new Regex("(cache|stash|^lc_spec_boss)", RegexOptions.IgnoreCase), "cache"),
        (new Regex("(Dead|body|corpse)", RegexOptions.IgnoreCase), "body"),
        (new Regex("^WeaponCrate", RegexOptions.IgnoreCase), "crate")
    ];

    // The kind of loot an item is, for the page's "Kinds of loot" switches: by the handbook's category it's under, the
    // top one (Weapons, Ammo, Keys...), or under "Barter items" the one below (Valuables, Electronics...). null for an
    // item the handbook doesn't list. (under _namesLock)
    private Dictionary<string, string>? _kinds;

    private static readonly Dictionary<string, string> TopKinds = new(StringComparer.Ordinal)
    {
        ["5b47574386f77428ca22b33f"] = "gear", ["5b47574386f77428ca22b342"] = "keys", ["5b47574386f77428ca22b346"] = "ammo",
        ["5b47574386f77428ca22b345"] = "special", ["5b619f1a86f77450a702a6f3"] = "other", ["5b5f71a686f77447ed5636ab"] = "mods",
        ["5b47574386f77428ca22b341"] = "info", ["5b47574386f77428ca22b340"] = "food", ["5b47574386f77428ca22b343"] = "info",
        ["5b5f78b786f77447ed5636af"] = "money", ["5b5f78dc86f77409407a7f8e"] = "weapons", ["5b47574386f77428ca22b344"] = "meds"
    };

    private const string BarterNode = "5b47574386f77428ca22b33e";

    private string? KindOf(string id)
    {
        if (_kinds == null)
        {
            _kinds = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                var locale = Locale();
                var parent = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var category in templates.Handbook?.Categories ?? [])
                {
                    parent[category.Id.ToString()] = category.ParentId?.ToString() ?? "";
                }

                string Kind(string category)
                {
                    // the chain up from the item's category, top first
                    var chain = new List<string>();
                    for (var at = category; !string.IsNullOrEmpty(at) && chain.Count < 12; at = parent.GetValueOrDefault(at) ?? "")
                    {
                        chain.Insert(0, at);
                    }

                    if (chain.Count == 0)
                    {
                        return "other";
                    }

                    if (chain[0] != BarterNode)
                    {
                        return TopKinds.GetValueOrDefault(chain[0]) ?? "other";
                    }

                    var below = chain.Count > 1 ? locale.GetValueOrDefault(chain[1]) ?? "" : "";
                    return below switch
                    {
                        "Valuables" => "valuables",
                        "Electronics" or "Energy elements" => "electronics",
                        "Medical supplies" => "meds",
                        "Tools" or "Building materials" => "tools",
                        _ => "household"
                    };
                }

                foreach (var item in templates.Handbook?.Items ?? [])
                {
                    _kinds[item.Id.ToString()] = Kind(item.ParentId.ToString());
                }
            }
            catch (Exception ex)
            {
                logger.Warning($"[Satellite] Couldn't sort the items into kinds: {ex.Message}");
            }
        }

        return _kinds.TryGetValue(id, out var kind) ? kind : null;
    }

    private HashSet<string> SharedShortNames()
    {
        if (_sharedShort != null)
        {
            return _sharedShort;
        }

        var locale = Locale();
        var fulls = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var (key, item) in templates.Items)
        {
            if (item.Type != "Item")
            {
                continue;
            }

            var id = key.ToString();
            var shortName = locale.GetValueOrDefault(id + " ShortName");
            var name = locale.GetValueOrDefault(id + " Name");
            if (string.IsNullOrWhiteSpace(shortName) || string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            if (!fulls.TryGetValue(shortName, out var set))
            {
                fulls[shortName] = set = new HashSet<string>(StringComparer.Ordinal);
            }

            set.Add(name);
        }

        _sharedShort = fulls.Where(f => f.Value.Count > 1).Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        _kindWords = templates.Items.Values.Where(i => i.Type == "Node" && !string.IsNullOrWhiteSpace(i.Name))
            .Select(i => i.Name!.ToLowerInvariant()).ToHashSet(StringComparer.Ordinal);
        _fullFamilies = new HashSet<string>(StringComparer.Ordinal);
        foreach (var shared in _sharedShort)
        {
            foreach (var name in fulls[shared])
            {
                if (FamilyOf(name) is { } family)
                {
                    _fullFamilies.Add(family);
                }
            }
        }

        return _sharedShort;
    }

    // a name's family: all of it before a last part in brackets ("TerraGroup Labs keycard"), null when it has none
    private static string? FamilyOf(string name)
    {
        var trimmed = name.TrimEnd();
        if (!trimmed.EndsWith(')'))
        {
            return null;
        }

        var open = trimmed.LastIndexOf(" (", StringComparison.Ordinal);
        return open > 0 ? trimmed[..open] : null;
    }

    // a short name that's only a kind of item's name ("Keycard", "Hat", "Knives"): not one in capitals ("SAW", a grip's)
    private bool KindWord(string shortName)
    {
        SharedShortNames();
        if (!shortName.Any(char.IsLower))
        {
            return false;
        }

        var word = shortName.Trim().ToLowerInvariant();
        return _kindWords!.Contains(word) || (word.EndsWith('s') && _kindWords.Contains(word[..^1]));
    }

    private bool InFullFamily(string name)
    {
        SharedShortNames();
        return FamilyOf(name) is { } family && _fullFamilies!.Contains(family);
    }

    // the template name of what an item is one of ("Flyer", "Ammo"), "" if unknown
    private string KindName(string id) =>
        MongoId.IsValidMongoId(id) && templates.Items.TryGetValue(new MongoId(id), out var item)
        && templates.Items.TryGetValue(item.Parent, out var kind) ? kind.Name ?? "" : "";

    private JsonObject NameOf(string id)
    {
        var locale = Locale();
        var name = locale.GetValueOrDefault(id + " Name");
        var shortName = locale.GetValueOrDefault(id + " ShortName");
        // an item a mod gave no name goes by its short name, else its template's own name, before its id
        var internalName = MongoId.IsValidMongoId(id) && templates.Items.TryGetValue(new MongoId(id), out var template) ? template.Name : null;
        var entry = new JsonObject
        {
            ["n"] = !string.IsNullOrWhiteSpace(name) ? name
                : !string.IsNullOrWhiteSpace(shortName) ? shortName
                : !string.IsNullOrWhiteSpace(internalName) ? internalName
                : id,
            ["s"] = shortName ?? ""
        };
        // Game 1.3 names its padlocked crates on the maps "Opened technical supply crate", "Unlocked medical supply crate"
        // (lc_crate_tech_lock, lc_crate_med_lock..): as a map's container it's just the crate, the page saying
        // "(padlocked)" itself. Only the maps' containers: an "Unlocked weapon crate (Rare)" in the stash means it.
        if (KindName(id) == "LootContainer")
        {
            foreach (var key in new[] { "n", "s" })
            {
                if (entry[key]?.GetValue<string>() is { } said && OpenedCrate().Match(said) is { Success: true } m)
                {
                    entry[key] = char.ToUpperInvariant(m.Groups[1].Value[0]) + m.Groups[1].Value[1..];
                }
            }
        }
        // "sa": the page says its full name, not its short one: the short one is another item's too ("Poster" for 31
        // posters, "BEAR" for a dogtag and caps), it's only a kind of item's name ("Keycard": see _kindWords), one of its
        // family's is (see _fullFamilies), or it's a poster, round, ammo pack or season document (see FullNameKinds)
        if (!string.IsNullOrWhiteSpace(shortName) && !string.IsNullOrWhiteSpace(name)
            && (SharedShortNames().Contains(shortName) || KindWord(shortName) || InFullFamily(name) || FullNameKinds.Contains(KindName(id))))
        {
            entry["sa"] = 1;
        }
        // "t": the colour a mod gave its name in the game, for the page to show it in (Loot > More > Mods' name colours on the page)
        if (_tints.TryGetValue(id, out var tint))
        {
            entry["t"] = tint;
        }

        if (!MongoId.IsValidMongoId(id))
        {
            return entry;
        }

        var mongo = new MongoId(id);
        var price = templates.Prices != null && templates.Prices.TryGetValue(mongo, out var p) ? p : 0;
        if (price <= 0)
        {
            _handbook ??= (templates.Handbook?.Items ?? []).GroupBy(i => i.Id.ToString()).ToDictionary(g => g.Key, g => g.First().Price ?? 0);
            price = _handbook.GetValueOrDefault(id);
        }

        entry["p"] = Math.Round(price);
        if (KindOf(id) is { } kind)
        {
            entry["g"] = kind;
        }

        if (templates.Items.TryGetValue(mongo, out var item))
        {
            // "sr": money's stack, [fewest, most]: SPT puts a stack of between StackMinRandom and StackMaxRandom (no more
            // than StackMaxSize) wherever it spawns money, lying about or in a container (LocationLootGenerator), so a
            // cash register's roubles are 5,500 to 13,500, not "1 ₽ each"
            if (KindOf(id) == "money" && item.Properties is { StackMaxSize: > 1 } stack
                && stack.StackMinRandom is { } fewest && stack.StackMaxRandom is { } most && most > 0)
            {
                // (byte and int? on SPT 4.1, plain numbers on 5.0)
                int low = fewest, high = most, cap = (int?)stack.StackMaxSize ?? high;
                entry["sr"] = new JsonArray(Math.Min(low, cap), Math.Min(Math.Max(low, high), cap));
            }

            if (item.Properties?.QuestItem == true)
            {
                entry["q"] = 1;
                // "sq": a quest item the main story (the game's story chapters) sends you for
                if (StoryItems().Contains(id))
                {
                    entry["sq"] = 1;
                }
            }

            // "u": can't be taken off somebody wearing it in that slot, of those sides ("Scabbard|Bear,Usec": a PMC's
            // melee), so what somebody carries is worth only what can be looted
            if (item.Properties?.Unlootable == true && !string.IsNullOrEmpty(item.Properties.UnlootableFromSlot))
            {
                var sides = item.Properties.UnlootableFromSide?.Select(s => s.ToString()) ?? [];
                entry["u"] = item.Properties.UnlootableFromSlot + "|" + string.Join(",", sides);
            }

            var sort = ContainerSorts.FirstOrDefault(s => s.Name.IsMatch(item.Name ?? "")).Sort;
            if (sort != null && templates.Items.GetValueOrDefault(item.Parent)?.Name == "LootContainer")
            {
                entry["c"] = sort;
            }

            // "k": a key; "mg": a magazine
            for (var (at, steps) = (item, 0); at != null && steps < 20; at = templates.Items.GetValueOrDefault(at.Parent), steps++)
            {
                var node = at.Id.ToString();
                if (node == KeyNode)
                {
                    entry["k"] = 1;
                    break;
                }

                if (node == MagazineNode)
                {
                    entry["mg"] = 1;
                    break;
                }
            }
        }

        return entry;
    }
}
