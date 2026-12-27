using System.Text.Json.Nodes;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Config;

namespace Satellite.Server;

// Where loot can spawn on a location and what, from the server's own loot tables (the ones it rolls each raid from,
// with whatever a loot mod changed in them at start-up), so the page can show them without a raid. Worked out as
// SPT 5.0's LocationLootGenerator rolls a raid: its draws, its container groups, its blacklist, its events.
//
//   /satellite/api/spawns?loc=<map>
//   {"loc", "loose":[[east,north,height,chance,[[tpl,share],..],[n,share]?],..],
//                                                                          each loose loot spawn point: how likely it is
//                                                                          to spawn anything, and of what it spawns, how
//                                                                          likely each item is (shares add up to 1); the
//                                                                          likeliest 40 and every rare one, and when that
//                                                                          leaves some out, how many and their shares
//                                                                          together
//    "boxes":{containerTpl:[[tpl,chance],..]},                             each kind of container: how likely each item
//                                                                          is to be in one (at least one of it), all of
//                                                                          them
//    "boxChance":{containerId:chance},                                     how likely each container is to be there
//    "boxForced":{containerId:[tpl,..]},                                   what's always put in a container when it's
//                                                                          there (quest items)
//    "names":{tpl:{..}}}                                                   as for api/places
public partial class LiveMapRoute
{
    // what a loose spawn point lists, at most (and every rare one past that); when that would leave out no more than
    // WholeTail, all of them ("…and 4 less likely things" was a line the page could as well have listed). The rest of a
    // longer list is kept here and sent for one point when its card is opened (api/spawnrest).
    private const int MostAtPoint = 40, WholeTail = 10;
    // worth (roubles) that makes an item rare enough to list at a point however unlikely it is there
    private const double RareWorth = 40000;
    // the raids rolled to work out the chances of the containers in no group (see BoxChances)
    private const int UngroupedRuns = 4000;

    // SPT's loot draw since 5.0 BE ec4e26d (2026-12-18), told apart by its new method: always-spawn points spawn as a
    // group by id when a roll is under the group's summed chance, a forced point's item is drawn from its distribution
    // when it has one, the raid's loose count is less the forced items put down, and containers are drawn without one
    // twice (a group's), or all that passed their roll (in no group). Older builds: the rules described below.
    private static readonly bool NewDraw = typeof(SPTarkov.Server.Core.Generators.Loot.LocationLootGenerator).GetMethod("ChooseAlwaysSpawnPoints",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) != null;

    private readonly Lock _spawnsLock = new();
    // made once for each location, and kept packed too: it runs to megabytes
    private readonly Dictionary<string, (Answer Answer, int Flea)> _spawns = new(StringComparer.Ordinal);
    // what each location's loose points leave out (see MostAtPoint), by the point's place in "loose"
    private readonly Dictionary<string, Dictionary<int, List<KeyValuePair<string, double>>>> _spawnRests = new(StringComparer.Ordinal);

    // What SPT's seasonal events do to loot now (SeasonalEventService). OffItems: the items of the events that aren't
    // on, which SPT's loot leaves out, but only while no event at all is on (then it leaves none out). Christmas and
    // Scourge: whether those are on (while Christmas isn't, its containers and spawn points are left out; while the
    // Scourge isn't, its forced spawns). When the service can't be asked: nothing left out.
    private sealed record Season(HashSet<string> OffItems, bool Christmas, bool Scourge);

    private Season SeasonNow()
    {
        var off = new HashSet<string>(StringComparer.Ordinal);
        bool christmas = true, scourge = true;
        try
        {
            // found by its name: SPT's own service, wherever a version keeps it
            var type = typeof(SPTarkov.Server.Core.Services.Locales.LocaleService).Assembly.GetTypes()
                .FirstOrDefault(t => t.Name == "SeasonalEventService");
            var seasonal = type != null ? services.GetService(type) : null;
            if (seasonal != null)
            {
                bool? Ask(string name) => seasonal.GetType().GetMethod(name, Type.EmptyTypes)?.Invoke(seasonal, null) as bool?;
                christmas = Ask("ChristmasEventEnabled") ?? true;
                scourge = Ask("ScourgeEventEnabled") ?? true;
                if (Ask("SeasonalEventEnabled") != true
                    && seasonal.GetType().GetMethod("GetInactiveSeasonalEventItems", Type.EmptyTypes)?.Invoke(seasonal, null) is System.Collections.IEnumerable items)
                {
                    off.UnionWith(items.Cast<object>().Select(t => t.ToString() ?? ""));
                }
            }
        }
        catch (Exception ex)
        {
            logger.Warning($"[Satellite] Couldn't tell which events are on; loot of every event is shown: {ex.Message}");
        }

        return new Season(off, christmas, scourge);
    }

    // SPT's own blacklist of loot (configs/item.json "lootableItemBlacklist", with what mods added to it): never spawned
    // in a raid. (Its "blacklist" isn't asked: SPT's map loot doesn't, and those do spawn.) Nothing when it can't be
    // asked.
    private Func<MongoId, bool> LootBlacklist()
    {
        try
        {
            if (services.GetService(typeof(SPTarkov.Server.Core.Services.Items.ItemFilterService)) is SPTarkov.Server.Core.Services.Items.ItemFilterService filter)
            {
                return filter.IsLootableItemBlacklisted;
            }

            logger.Warning("[Satellite] SPT's loot blacklist wasn't found; blacklisted items are shown with the rest");
        }
        catch (Exception ex)
        {
            logger.Warning($"[Satellite] Couldn't read the loot blacklist; blacklisted items are shown with the rest: {ex.Message}");
        }

        return _ => false;
    }

    private T? Service<T>() where T : class
    {
        try
        {
            return services.GetService(typeof(T)) as T;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private Answer SpawnsFor(string location, bool history = false)
    {
        location = WithoutSnow(location);
        if (!LocationName().IsMatch(location) || LayersOffFor(history).Contains("loose"))
        {
            return new Answer("{\"none\":true}", null);
        }

        lock (_spawnsLock)
        {
            // made with the prices as they still are (FleaPrices)
            if (_spawns.TryGetValue(location, out var made) && made.Flea == _fleaVersion)
            {
                return made.Answer;
            }
        }

        string text;
        try
        {
            text = MakeSpawns(location);
        }
        catch (Exception ex)
        {
            logger.Warning($"[Satellite] Couldn't read the loot tables of {location}: {ex.Message}");
            text = new JsonObject { ["loc"] = location, ["none"] = true }.ToJsonString();
        }

        var answer = Packed(text);
        lock (_spawnsLock)
        {
            _spawns[location] = (answer, _fleaVersion);
        }

        return answer;
    }

    // What one loose point leaves out (see MostAtPoint), for its card: {"rest":[[tpl,share],..],"names":{..}}, likeliest
    // first. i: the point's place in api/spawns' "loose".
    private Answer SpawnRestFor(string location, string at, bool history = false)
    {
        location = WithoutSnow(location);
        if (!int.TryParse(at, out var i) || SpawnsFor(location, history).Text.StartsWith("{\"none\"", StringComparison.Ordinal))
        {
            return new Answer("{\"rest\":[]}", null);
        }

        List<KeyValuePair<string, double>>? rest;
        lock (_spawnsLock)
        {
            rest = _spawnRests.TryGetValue(location, out var all) && all.TryGetValue(i, out var found) ? found : null;
        }

        var list = new JsonArray();
        foreach (var (tpl, share) in rest ?? [])
        {
            list.Add(new JsonArray(tpl, Math.Round(share, 5)));
        }

        return new Answer(new JsonObject { ["rest"] = list, ["names"] = Names((rest ?? []).Select(r => r.Key).ToHashSet(StringComparer.Ordinal)) }.ToJsonString(), null);
    }

    private string MakeSpawns(string location)
    {
        // a version a mod swapped in ("Interchange~backport") has the location's own tables
        var id = location.Split('~')[0];
        var table = locationTable.GetDictionary();
        var found = table.FirstOrDefault(pair => string.Equals(pair.Key, id, StringComparison.OrdinalIgnoreCase)
            || string.Equals(pair.Key.Replace("_", ""), id.Replace("_", ""), StringComparison.OrdinalIgnoreCase)).Value;
        if (found == null)
        {
            return new JsonObject { ["loc"] = location, ["none"] = true }.ToJsonString();
        }

        var config = Service<LocationConfig>();
        var season = SeasonNow();
        var blacklisted = LootBlacklist();
        // an item SPT won't spawn: blacklisted, or an event's that isn't on
        bool Gone(MongoId tpl) => blacklisted(tpl) || season.OffItems.Contains(tpl.ToString());

        var named = new HashSet<string>(StringComparer.Ordinal);
        var loose = new JsonArray();
        var rests = new Dictionary<int, List<KeyValuePair<string, double>>>();
        // an item searched for even when it's unlikely at a point: a key, a valuable, an intel item, or worth a lot
        var rare = new Dictionary<string, bool>(StringComparer.Ordinal);
        bool Rare(string tpl)
        {
            if (!rare.TryGetValue(tpl, out var yes))
            {
                var entry = NameOf(tpl);
                var kind = entry["g"]?.GetValue<string>();
                yes = kind is "keys" or "valuables" or "info" or "special" || (entry["p"]?.GetValue<double>() ?? 0) >= RareWorth;
                rare[tpl] = yes;
            }

            return yes;
        }

        var looseLoot = found.LooseLoot?.Value;
        // each point drawn as it is, its number (a weight, 1: always), whether it's forced, its id and its place, to work
        // its chance out after (the server goes by both: see below)
        var drawn = new List<(JsonArray Entry, double Weight, bool Forced, bool Always, string Id, string Place)>();
        if (looseLoot != null)
        {
            // the points this location's entry in configs/location.json "looseLootBlacklist" takes out of the draw
            var leftOut = MapEntry(config?.LooseLootBlacklist, id) ?? [];
            // forced: the map's forced points, and the points marked to spawn always (the server takes both out of the
            // draw). Christmas's points only while it's on, the Scourge's forced ones only while that is.
            bool Christmassy(Spawnpoint s) => !season.Christmas && s.Template?.Id?.StartsWith("christmas", StringComparison.OrdinalIgnoreCase) == true;
            // (since ec4e26d the Scourge's loose points too)
            bool Scourgy(Spawnpoint s) => !season.Scourge && s.Template?.Id?.Contains("scourge", StringComparison.OrdinalIgnoreCase) == true;
            var points = (looseLoot.Spawnpoints ?? []).Where(s => !Christmassy(s) && !(NewDraw && Scourgy(s)))
                .Select(s => (s.Template, s.ItemDistribution, Chance: s.Probability ?? (s.Template?.IsAlwaysSpawn == true ? 1d : 0d),
                    Forced: s.Template?.IsAlwaysSpawn == true, Always: s.Template?.IsAlwaysSpawn == true, s.LocationId))
                .Where(s => s.Forced || !leftOut.Contains(s.Template?.Id ?? ""))
                .Concat((looseLoot.SpawnpointsForced ?? []).Where(s => !Christmassy(s) && !Scourgy(s))
                    .Select(s => (s.Template, s.ItemDistribution, Chance: s.Probability ?? 1d, Forced: true, Always: false, s.LocationId)));
            foreach (var (template, distribution, chance, isForced, isAlways, place) in points)
            {
#if SPT41
                if (template?.Position == null)
                {
                    continue;
                }

#endif
                if (template?.Items == null)
                {
                    continue;
                }

                var shares = new Dictionary<string, double>(StringComparer.Ordinal);
                if (isForced && (!NewDraw || distribution == null))
                {
                    // a forced point puts its first item down, whatever its distribution says (GetForcedDynamicLoot;
                    // since ec4e26d only when it has none); nothing when that's an event's item out of season
                    var first = template.Items.FirstOrDefault();
                    if (first != null && !season.OffItems.Contains(first.Template.ToString()))
                    {
                        shares[first.Template.ToString()] = 1;
                    }
                }
                else
                {
                    // each item the point can spawn is one of its template's items, by its "composedKey" (older tables
                    // by its id); the distribution weighs them. The ones SPT won't spawn are left out first, and the
                    // rest weighed among themselves.
                    var tplOf = new Dictionary<string, MongoId>(StringComparer.Ordinal);
                    foreach (var item in template.Items)
                    {
                        if (Gone(item.Template))
                        {
                            continue;
                        }

                        tplOf[item.Id.ToString()] = item.Template;
                        if (!string.IsNullOrEmpty(item.ComposedKey))
                        {
                            tplOf[item.ComposedKey] = item.Template;
                        }
                    }

                    var weights = (distribution ?? []).Select(d => (Key: d.ComposedKey?.Key ?? "", Weight: Convert.ToDouble(d.RelativeProbability)))
                        .Where(d => d.Weight > 0 && tplOf.ContainsKey(d.Key)).ToList();
                    var total = weights.Sum(d => d.Weight);
                    foreach (var (key, weight) in weights)
                    {
                        var tpl = tplOf[key].ToString();
                        shares[tpl] = shares.GetValueOrDefault(tpl) + weight / total;
                    }
                }

                if (shares.Count == 0)
                {
                    // nothing it can spawn: still drawn by the server, so it's counted below, but not shown
                    drawn.Add((new JsonArray(0, 0, 0, 0.0, new JsonArray()), Math.Max(0, chance), isForced, isAlways, template.Id ?? "", place ?? template.Id ?? ""));
                    continue;
                }

                var list = new JsonArray();
                // the likeliest, and every rare one however unlikely (so a search finds a key where it can be)
                var ranked = shares.OrderByDescending(s => s.Value).ToList();
                var listed = ranked.Take(MostAtPoint).Concat(ranked.Skip(MostAtPoint).Where(s => Rare(s.Key))).ToList();
                if (ranked.Count - listed.Count <= WholeTail)
                {
                    listed = ranked;
                }
                else
                {
                    rests[loose.Count] = ranked.Except(listed).ToList();
                }

                foreach (var (tpl, share) in listed)
                {
                    named.Add(tpl);
                    list.Add(new JsonArray(tpl, Math.Round(share, 4)));
                }

#if SPT5
                var at = template.Position;
#else
                var at = template.Position.Value;
#endif
                var entry = new JsonArray(Math.Round(Convert.ToDouble(at.X), 2), Math.Round(Convert.ToDouble(at.Z), 2),
                    Math.Round(Convert.ToDouble(at.Y), 2), 0.0, list);
                // the ones left out: how many, and their shares together (so a list that isn't whole says so)
                if (listed.Count < ranked.Count)
                {
                    entry.Add(new JsonArray(ranked.Count - listed.Count, Math.Round(1 - listed.Sum(s => s.Value), 4)));
                }

                loose.Add(entry);
                drawn.Add((entry, Math.Max(0, chance), isForced, isAlways, template.Id ?? "", place ?? template.Id ?? ""));
            }

            // How the server fills a raid: so many points (its count, times the map's loose loot multiplier), the ones
            // at 1 first, the rest drawn by their numbers without one twice. A point's chance of being among them, drawn
            // so: 1 - e^(-weight x t), with t such that the chances add up to the points drawn.
            var multiplier = MapMultiplier(config?.LooseLootMultiplier, "looseLootMultiplier", id);

            // Forced points the server puts down once for each id, at one of them by their numbers; since ec4e26d an id's
            // always-spawn points only when a roll is under their numbers together (a Scourge one always), and the
            // raid's count is less the forced items put down
            double GroupChance(List<(JsonArray Entry, double Weight, bool Forced, bool Always, string Id, string Place)> g) =>
                !NewDraw || !g.Any(d => d.Always) ? 1
                : g[0].Id.Contains("scourge", StringComparison.OrdinalIgnoreCase) ? 1 : Math.Min(1, g.Sum(d => d.Weight));
            var forcedGroups = drawn.Where(d => d.Forced).GroupBy(d => d.Id, StringComparer.Ordinal).Select(g => g.ToList()).ToList();
            var forcedPut = NewDraw ? forcedGroups.Sum(GroupChance) : 0;
            var wanted = multiplier * Convert.ToDouble(looseLoot.SpawnpointCount?.Mean ?? 0) - forcedPut;
            var sure = drawn.Count(d => !d.Forced && d.Weight >= 1);
            var others = drawn.Where(d => !d.Forced && d.Weight < 1 && d.Weight > 0).ToList();
            var left = wanted - sure;
            double t = 0;
            if (left >= others.Count)
            {
                t = double.PositiveInfinity;
            }
            else if (left > 0)
            {
                double low = 0, high = 1;
                while (others.Sum(d => 1 - Math.Exp(-d.Weight * high)) < left && high < 1e9)
                {
                    high *= 2;
                }

                for (var i = 0; i < 60; i++)
                {
                    var mid = (low + high) / 2;
                    if (others.Sum(d => 1 - Math.Exp(-d.Weight * mid)) < left) low = mid;
                    else high = mid;
                }

                t = (low + high) / 2;
            }

            foreach (var (entry, weight, forced, _, _, _) in drawn)
            {
                entry[3] = forced || weight >= 1 ? 1 : 0;
            }

            // The drawn ones. The server draws by a point's id and takes the first point with that id: a later point with
            // the same id never spawns, and the first is drawn by all their numbers together (as Manimal's Labs Boiler
            // has two LEDX points under one id). Then it keeps one point a place: those at one place share its chance,
            // by their numbers.
            var byId = new Dictionary<string, double>(StringComparer.Ordinal);
            var firsts = new List<(JsonArray Entry, string Id, string Place)>();
            foreach (var d in others)
            {
                if (!byId.ContainsKey(d.Id))
                {
                    byId[d.Id] = 0;
                    firsts.Add((d.Entry, d.Id, d.Place));
                }

                byId[d.Id] += d.Weight;
            }

            foreach (var place in firsts.GroupBy(f => f.Place, StringComparer.Ordinal))
            {
                var total = place.Sum(f => byId[f.Id]);
                var there = double.IsPositiveInfinity(t) ? 1 : 1 - Math.Exp(-total * t);
                foreach (var f in place)
                {
                    f.Entry[3] = Math.Round(there * byId[f.Id] / total, 4);
                }
            }

            // Forced ones the server places once for each id: a quest item listed at several places is put at one of
            // them, drawn by their numbers (times the group's chance, since ec4e26d)
            foreach (var list in forcedGroups)
            {
                var there = GroupChance(list);
                if (list.Count < 2 && there >= 1)
                {
                    continue;
                }

                var sum = list.Sum(d => d.Weight);
                foreach (var d in list)
                {
                    d.Entry[3] = Math.Round(there * (sum > 0 ? d.Weight / sum : 1.0 / list.Count), 4);
                }
            }
        }

        // each kind of container: how many things go in one, and of what; so how likely each is to be in it at all
        var boxes = new JsonObject();
        var staticLoot = found.StaticLoot?.Value;
        if (staticLoot != null)
        {
            // the map's static loot multiplier times each count drawn, rounded as SPT rounds it
            var times = MapMultiplier(config?.StaticLootMultiplier, "staticLootMultiplier", id);
            var duplicates = config?.AllowDuplicateItemsInStaticContainers ?? true;
            foreach (var (container, details) in staticLoot)
            {
                var counts = (details.ItemCountDistribution ?? []).Select(c => (Count: Math.Round(times * Convert.ToDouble(c.Count)), Weight: Convert.ToDouble(c.RelativeProbability)))
                    .Where(c => c.Weight > 0).ToList();
                var countTotal = counts.Sum(c => c.Weight);
                var pool = (details.ItemDistribution ?? []).Where(i => !Gone(i.Tpl)).ToList();
                var items = pool.Select(i => (Tpl: i.Tpl.ToString(), Weight: Convert.ToDouble(i.RelativeProbability))).Where(i => i.Weight > 0).ToList();
                var itemTotal = items.Sum(i => i.Weight);
                if (countTotal <= 0 || itemTotal <= 0)
                {
                    continue;
                }

                // SPT draws with replacement while duplicates are allowed and fewer are wanted than its list holds;
                // otherwise without, except that money is never taken off the list (a cash register of roubles and
                // one rare 0.2 BTC draws roubles again and again: it doesn't hold the BTC just because it draws two)
                var grouped = items.GroupBy(i => i.Tpl).Select(g => (Tpl: g.Key, Weight: g.Sum(i => i.Weight))).OrderByDescending(i => i.Weight).ToList();
                var without = counts.Select(c => (int)c.Count).Where(n => n > 0 && (!duplicates || n >= pool.Count)).Distinct()
                    .ToDictionary(n => n, n => WithoutReplacement(grouped, n));
                var list = new JsonArray();
                foreach (var (tpl, weight) in grouped)
                {
                    // at least one of it among the draws, over how many draws there are
                    var share = weight / itemTotal;
                    var atLeastOne = counts.Sum(c => c.Weight / countTotal
                        * (c.Count <= 0 ? 0 : without.TryGetValue((int)c.Count, out var drawn) ? drawn[tpl] : 1 - Math.Pow(1 - share, c.Count)));
                    named.Add(tpl);
                    list.Add(new JsonArray(tpl, Math.Round(atLeastOne, 4)));
                }

                boxes[container.ToString()] = list;
            }
        }

        // what's always put in a container when it's there (StaticForced: quest items), each container by its id
        var boxForced = new JsonObject();
        foreach (var forced in found.StaticContainers?.Value?.StaticForced ?? [])
        {
            if (string.IsNullOrEmpty(forced.ContainerId))
            {
                continue;
            }

            if (boxForced[forced.ContainerId] is not JsonArray list)
            {
                boxForced[forced.ContainerId] = list = new JsonArray();
            }

            var tpl = forced.ItemTpl.ToString();
            if (!list.Any(n => n?.GetValue<string>() == tpl))
            {
                named.Add(tpl);
                list.Add(tpl);
            }
        }

        lock (_spawnsLock)
        {
            _spawnRests[location] = rests;
        }

        return new JsonObject
        {
            ["loc"] = location, ["loose"] = loose, ["boxes"] = boxes, ["boxChance"] = BoxChances(found, id, config, season),
            ["boxForced"] = boxForced, ["names"] = Names(named)
        }.ToJsonString();
    }

    // How likely each container is to be there in a raid, as SPT 5.0 picks them (LocationLootGenerator
    // .GenerateStaticContainers):
    // - always there: chance 1, marked to spawn always, or a kind configs/location.json says never to randomise;
    // - every other one too, when container randomisation is off or the map isn't in its "maps";
    // - else by its group (statics.json): the group's count is drawn evenly from its min to its max (times the
    //   config's multipliers), and that many containers are drawn from it by their chances, with replacement (one
    //   drawn twice is there once). So 1 - (1 - p/sum)^count, over each count; all of them when the count is over
    //   the group's size. One not in statics.json is never there; nor one over 1;
    // - in no group: each is rolled on its own chance first (as a whole percent of 99), then as many as passed are
    //   drawn from those by their chances, with replacement, so some that passed aren't there after all. That depends
    //   on which others passed: rolled here UngroupedRuns times (the same rolls every time);
    // - Christmas's containers, while it isn't on: never.
    private JsonObject BoxChances(Location found, string id, LocationConfig? config, Season season)
    {
        var chance = new Dictionary<string, double>(StringComparer.Ordinal);
        var settings = config?.ContainerRandomisationSettings;
        var keepKinds = settings?.ContainerTypesToNotRandomise;
        var randomised = settings == null || (settings.Enabled && settings.Maps.Keys.Any(k => string.Equals(k, id, StringComparison.OrdinalIgnoreCase)));
        var christmasIds = season.Christmas ? null : Service<SeasonalEventConfig>()?.ChristmasContainerIds;
        var statics = found.Statics;
        var groups = new Dictionary<string, List<(string Id, double P)>>(StringComparer.Ordinal);
        foreach (var container in found.StaticContainers?.Value?.StaticContainers ?? [])
        {
            var boxId = container.Template?.Id;
            if (string.IsNullOrEmpty(boxId) || chance.ContainsKey(boxId))
            {
                continue;
            }

            if (christmasIds?.Contains(boxId) == true)
            {
                chance[boxId] = 0;
                continue;
            }

            var kind = container.Template!.Items?.FirstOrDefault();
            if (container.Probability == 1f || container.Template.IsAlwaysSpawn == true || (kind != null && keepKinds?.Contains(kind.Template) == true))
            {
                chance[boxId] = 1;
                continue;
            }

            if (!randomised)
            {
                chance[boxId] = 1;
                continue;
            }

            chance[boxId] = 0;
            if (statics?.Containers == null || !statics.Containers.TryGetValue(boxId, out var data) || container.Probability is not { } p || p >= 1f)
            {
                continue;
            }

            var groupId = data.GroupId ?? "";
            if (!groups.TryGetValue(groupId, out var members))
            {
                groups[groupId] = members = [];
            }

            if (!members.Any(m => m.Id == boxId))
            {
                members.Add((boxId, p));
            }
        }

        double lowTimes = settings?.ContainerGroupMinSizeMultiplier ?? 1, highTimes = settings?.ContainerGroupMaxSizeMultiplier ?? 1;
        foreach (var (groupId, members) in groups)
        {
            if (groupId == "")
            {
                if (NewDraw)
                {
                    // since ec4e26d every one that passed its roll is there (all of them drawn, none twice)
                    foreach (var (boxId, p) in members)
                    {
                        chance[boxId] = Math.Min(99, Math.Floor(Math.Clamp(p * 100, 0, 100))) / 99;
                    }
                }
                else
                {
                    Ungrouped(members, chance);
                }

                continue;
            }

            // a group statics.json doesn't size draws none
            if (statics?.ContainersGroups == null || !statics.ContainersGroups.TryGetValue(groupId, out var size))
            {
                continue;
            }

            int low = (int)Math.Round((size.MinContainers ?? 0) * lowTimes), high = (int)Math.Round((size.MaxContainers ?? 0) * highTimes);
            int[] counts = high <= low ? [low] : Enumerable.Range(low, high - low + 1).ToArray();
            var sum = members.Sum(m => m.P);
            if (NewDraw)
            {
                // since ec4e26d drawn without one twice: a member's chance of being among n, 1 - e^(-p x t) with t such
                // that the chances add up to n (as the loose points)
                var ps = members.Select(m => m.P).ToList();
                var ts = counts.ToDictionary(n => n, n => n <= 0 ? 0 : n >= members.Count ? double.PositiveInfinity : SolveT(ps, n));
                foreach (var (boxId, p) in members)
                {
                    chance[boxId] = counts.Average(n => n <= 0 ? 0 : double.IsPositiveInfinity(ts[n]) ? 1 : 1 - Math.Exp(-p * ts[n]));
                }

                continue;
            }

            foreach (var (boxId, p) in members)
            {
                chance[boxId] = counts.Average(n => n <= 0 ? 0 : n > members.Count ? 1 : sum > 0 ? 1 - Math.Pow(1 - p / sum, n) : 0);
            }
        }

        var answer = new JsonObject();
        foreach (var (boxId, there) in chance)
        {
            answer[boxId] = Math.Round(Math.Clamp(there, 0, 1), 3);
        }

        return answer;
    }

    // t with sum(1 - e^(-w x t)) = n, for a draw of n by weights w without one twice
    private static double SolveT(List<double> weights, double n)
    {
        double low = 0, high = 1;
        while (weights.Sum(w => 1 - Math.Exp(-w * high)) < n && high < 1e9)
        {
            high *= 2;
        }

        for (var i = 0; i < 60; i++)
        {
            var mid = (low + high) / 2;
            if (weights.Sum(w => 1 - Math.Exp(-w * mid)) < n) low = mid;
            else high = mid;
        }

        return (low + high) / 2;
    }

    // The containers in no group: each rolled on its chance (SPT's GetChance100: a whole number from 1 to 99 at most
    // the chance in percent), then as many drawn from those that passed as passed, by their chances, with replacement.
    // Each run rolls them all, and gives each container the chance it's drawn if it passed (with the others as they
    // fell), so the runs only have to settle the others.
    private static void Ungrouped(List<(string Id, double P)> members, Dictionary<string, double> chance)
    {
        var count = members.Count;
        var passes = members.Select(m => Math.Min(99, Math.Floor(Math.Clamp(m.P * 100, 0, 100))) / 99).ToArray();
        var drawnIfPassed = new double[count];
        var passed = new bool[count];
        var random = new Random(5_000);
        for (var run = 0; run < UngroupedRuns; run++)
        {
            double sum = 0;
            var how = 0;
            for (var i = 0; i < count; i++)
            {
                passed[i] = random.NextDouble() < passes[i];
                if (passed[i])
                {
                    sum += members[i].P;
                    how++;
                }
            }

            for (var i = 0; i < count; i++)
            {
                var p = members[i].P;
                double total = passed[i] ? sum : sum + p;
                var draws = passed[i] ? how : how + 1;
                drawnIfPassed[i] += total > 0 ? 1 - Math.Pow(1 - p / total, draws) : 0;
            }
        }

        for (var i = 0; i < count; i++)
        {
            chance[members[i].Id] = passes[i] * drawnIfPassed[i] / UngroupedRuns;
        }
    }

    // a map's entry in one of configs/location.json's per-map lists (any case, as SPT is given the map's name in the
    // raid's own case)
    private static T? MapEntry<T>(Dictionary<string, T>? list, string id) where T : class
    {
        foreach (var (name, value) in list ?? [])
        {
            if (string.Equals(name, id, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        return null;
    }

    // A map's loose or static loot multiplier (configs/location.json "looseLootMultiplier", "staticLootMultiplier"): the
    // server's own copy when it hands it out, else the file; its "default" when the map has none, as SPT does; 1 when
    // neither has one
    // SPT's money, never taken off a container's list as it's drawn (ItemHelper.GetMoneyTpls)
    private static readonly HashSet<string> MoneyTpls = ["5449016a4bdc2d6f028b456f", "569668774bdc2da2298b4568", "5696686a4bdc2da3298b456a", "5d235b4d86f7742e017bc88a"];

    // How likely each item is to be drawn at least once in n draws without replacement, money put back each time
    // (ProbabilityObjectArray.DrawAndRemove with the money whitelist): worked out over every set of the others taken
    // so far, while they're few; past that, as with replacement (a little low for the likeliest).
    private static Dictionary<string, double> WithoutReplacement(List<(string Tpl, double Weight)> items, int n)
    {
        var others = items.Where(i => !MoneyTpls.Contains(i.Tpl)).ToList();
        var moneyWeight = items.Where(i => MoneyTpls.Contains(i.Tpl)).Sum(i => i.Weight);
        var total = items.Sum(i => i.Weight);
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var i in items)
        {
            result[i.Tpl] = MoneyTpls.Contains(i.Tpl) ? 1 - Math.Pow(1 - i.Weight / total, n) : 0;
        }

        // no money and at least as many draws as things: every one is in
        if (moneyWeight <= 0 && n >= items.Count)
        {
            foreach (var i in items)
            {
                result[i.Tpl] = 1;
            }

            return result;
        }

        if (others.Count > 14)
        {
            foreach (var i in others)
            {
                result[i.Tpl] = 1 - Math.Pow(1 - i.Weight / total, n);
            }

            return result;
        }

        // the chance of each set of the others having been taken, draw by draw
        var k = others.Count;
        var sets = new double[1 << k];
        var takenWeight = new double[1 << k];
        for (var mask = 1; mask < sets.Length; mask++)
        {
            var low = System.Numerics.BitOperations.TrailingZeroCount(mask);
            takenWeight[mask] = takenWeight[mask & (mask - 1)] + others[low].Weight;
        }

        sets[0] = 1;
        for (var draw = 0; draw < n; draw++)
        {
            var next = new double[sets.Length];
            for (var mask = 0; mask < sets.Length; mask++)
            {
                var p = sets[mask];
                if (p == 0)
                {
                    continue;
                }

                var left = total - takenWeight[mask];
                if (left <= 0)
                {
                    next[mask] += p;
                    continue;
                }

                next[mask] += p * moneyWeight / left;
                for (var j = 0; j < k; j++)
                {
                    if ((mask & (1 << j)) == 0)
                    {
                        next[mask | (1 << j)] += p * others[j].Weight / left;
                    }
                }
            }

            sets = next;
        }

        for (var mask = 1; mask < sets.Length; mask++)
        {
            for (var j = 0; j < k; j++)
            {
                if ((mask & (1 << j)) != 0)
                {
                    result[others[j].Tpl] += sets[mask];
                }
            }
        }

        return result;
    }

    private double MapMultiplier(Dictionary<string, double>? fromServer, string key, string id)
    {
        try
        {
            var list = fromServer;
            if (list == null)
            {
                var file = Path.Combine(AppContext.BaseDirectory, "SPT_Data", "configs", "location.json");
                if (!File.Exists(file))
                {
                    file = Path.Combine(Directory.GetCurrentDirectory(), "SPT_Data", "configs", "location.json");
                }

                if (File.Exists(file) && JsonNode.Parse(File.ReadAllText(file))?[key] is JsonObject read)
                {
                    list = read.Where(p => p.Value != null).ToDictionary(p => p.Key, p => p.Value!.GetValue<double>());
                }
            }

            if (list != null)
            {
                foreach (var name in new[] { id, "default" })
                {
                    foreach (var (each, times) in list)
                    {
                        if (string.Equals(each, name, StringComparison.OrdinalIgnoreCase))
                        {
                            return times;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            logger.Warning($"[Satellite] Couldn't read the {key} of {id}: {ex.Message}");
        }

        return 1;
    }

    // Who can spawn at a location's boss spawn zones, from the location's own boss waves (as a mod left them):
    // [[role, chance 0..1, [zone, ..]], ..], one entry per role and zone list, the likeliest kept. The page names the
    // roles it knows and lists, at a boss spawn point, those whose zones take it in.
    private JsonArray Bosses(string location)
    {
        var bosses = new JsonArray();
        try
        {
            var id = location.Split('~')[0];
            var found = locationTable.GetDictionary().FirstOrDefault(pair => string.Equals(pair.Key, id, StringComparison.OrdinalIgnoreCase)
                || string.Equals(pair.Key.Replace("_", ""), id.Replace("_", ""), StringComparison.OrdinalIgnoreCase)).Value;
            var best = new Dictionary<string, (string Role, double Chance, string[] Zones)>(StringComparer.Ordinal);
            foreach (var wave in found?.Base?.BossLocationSpawn ?? [])
            {
                var chance = (wave.BossChance ?? 0) / 100;
                if (string.IsNullOrEmpty(wave.BossName) || string.IsNullOrEmpty(wave.BossZone) || chance <= 0)
                {
                    continue;
                }

                var zones = wave.BossZone.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var key = wave.BossName + "|" + string.Join(",", zones);
                if (!best.TryGetValue(key, out var had) || had.Chance < chance)
                {
                    best[key] = (wave.BossName, Math.Min(1, chance), zones);
                }
            }

            foreach (var (role, chance, zones) in best.Values)
            {
                bosses.Add(new JsonArray(role, Math.Round(chance, 3), new JsonArray(zones.Select(z => (JsonNode?)z).ToArray())));
            }
        }
        catch (Exception ex)
        {
            logger.Warning($"[Satellite] Couldn't read the boss waves of {location}: {ex.Message}");
        }

        return bosses;
    }
}
