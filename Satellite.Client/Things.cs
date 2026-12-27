using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using EFT.InventoryLogic;
using Satellite.Shared;
using UnityEngine;

namespace Satellite.Client
{
    // What lies about in this raid: the loose items, what's in each container (and on each body), and which doors
    // are open. Only while a page is looking, every few seconds, and only sent when something changed. Items go by
    // their template id; the server adds names and prices. (Where the containers and doors stand comes with the map:
    // the map scanner sends it, into places.json.) Places are [east, north, height] in metres, the game's x, z and y.
    internal static class Things
    {
        internal const string LootRoute = "/satellite/api/things";
        private const string MoreRoute = "/satellite/api/more";
        private const float MoreAgain = 30f;
        private const int MoreTries = 3;

        // the scene is all there by then
        private const float Settle = 12f;
        private const float LootGap = 4f;

        private static GameWorld _world;
        private static float _startedAt = -1f;
        private static bool _looked;
        private static bool _looking;
        private static readonly List<LootableContainer> Boxes = new List<LootableContainer>();
        private static readonly List<WorldInteractiveObject> Locked = new List<WorldInteractiveObject>();
        private static float _nextLoot;
        private static int _lootPrint;
        private static volatile bool _sending;
        // the loot report, written and sent from buffers that are kept: see Outbox
        private static readonly StringBuilder Report = new StringBuilder(256 * 1024);
        private static readonly Outbox Out = new Outbox();
        // the loot that's a mounted gun (asked of each piece of loot once, not every time)
        private static readonly Dictionary<int, bool> Mounted = new Dictionary<int, bool>();
        // Where this raid's containers and quest places stand, sent once a raid (see LookAround): the map scanner's
        // places.json has only what was there when it scanned, so a cache that spawns by chance, or a quest place a
        // mod adds, isn't in it. Null once sent.
        private static byte[] _more;
        private static volatile bool _moreSending;
        private static float _moreNext;
        private static volatile int _moreTries;
        // what looking at the loot costs the game, for the plugin's line in the log
        internal static double Spent, Worst;
        internal static int Looks;
        private static readonly System.Diagnostics.Stopwatch Clock = new System.Diagnostics.Stopwatch();
        // The loot report is made a little at a time, never more than SliceMs of a frame (on Streets, made at once,
        // it held the game up 6 to 50 ms every few seconds): what lies about and who's alive are taken as they stand
        // when it starts, and gone through over the frames after.
        private const double SliceMs = 1.5;
        private static readonly System.Diagnostics.Stopwatch Slice = new System.Diagnostics.Stopwatch();
        private static bool _building;
        // the player's raid is over (Release): nothing more is looked at in it
        private static bool _over;
        private static readonly List<LootItem> LootNow = new List<LootItem>();
        private static readonly List<Player> AliveNow = new List<Player>();

        // what the server's config.jsonc keeps off the page: "loose", "contents", "locks", "spawns", "carried"
        private static volatile HashSet<string> _off = new HashSet<string>();

        internal static void ServerOff(HashSet<string> off)
        {
            _off = off ?? new HashSet<string>();
        }

        private static bool On(string layer)
        {
            return !_off.Contains(layer);
        }

        // Called every frame from the plugin. watched: a page is open. Never in the game's way: if it fails, it says so
        // once and rests until the next raid.
        internal static void Tick(Plugin plugin, bool watched)
        {
            try
            {
                Look(plugin, watched);
            }
            catch (Exception e)
            {
                if (_broken != _world)
                {
                    Plugin.Log.LogError($"Couldn't read the loot and places: {e}");
                }

                _broken = _world;
                _sending = false;
            }
        }

        private static GameWorld _broken;

        private static void Look(Plugin plugin, bool watched)
        {
            var world = Singleton<GameWorld>.Instance;
            if (world != null && world == _broken)
            {
                return;
            }

            if (!World.InRaid() || world == null)
            {
                _world = null;
                return;
            }

            if (world != _world)
            {
                _world = world;
                _startedAt = -1f;
                _looked = false;
                _looking = false;
                _lootPrint = 0;
                _building = false;
                _over = false;
                Boxes.Clear();
                Locked.Clear();
                Mounted.Clear();
                _more = null;
                _moreNext = 0f;
                _moreTries = 0;
            }

            // nothing is sent until the server has said which map (which version of the location) this is, so the
            // places of one version never land on another's
            if (!World.Started() || !Variant.Resolved || _over)
            {
                return;
            }

            if (_startedAt < 0f)
            {
                _startedAt = Time.unscaledTime;
            }

            // (only once a page is open: searching the scene is a hitch on a big location, and a raid nobody watches
            // is to cost nothing)
            if (watched && !_looked && !_looking && Time.unscaledTime - _startedAt > Settle)
            {
                _looking = true;
                plugin.StartCoroutine(LookAround(world));
            }

            if (_more != null && !_moreSending && Time.unscaledTime >= _moreNext)
            {
                SendMore(plugin);
            }

            if (_looked && watched && !_sending && !_building && Time.unscaledTime >= _nextLoot)
            {
                _nextLoot = Time.unscaledTime + LootGap;
                _building = true;
                Looks++;
                plugin.StartCoroutine(Sliced(MakeLoot(plugin, world)));
            }
        }

        // The player's raid is over: what was held of it let go of now (see Recorded.Release)
        internal static void Release()
        {
            _over = true;
            Boxes.Clear();
            Locked.Clear();
            Mounted.Clear();
            LootNow.Clear();
            AliveNow.Clear();
        }

        // ---- the containers and locks ---------------------------------------------------------------------------

        // The containers and the things a key opens, found once a raid: what's in the one and whether the other is still
        // locked is what the loot report says. (Where each stands comes with the map, from the map scanner.)
        private static IEnumerator LookAround(GameWorld world)
        {
            foreach (var box in UnityEngine.Object.FindObjectsOfType<LootableContainer>())
            {
                if (box != null && !string.IsNullOrEmpty(box.Id))
                {
                    Boxes.Add(box);
                }
            }

            yield return null;
            if (Singleton<GameWorld>.Instance != world)
            {
                yield break;
            }

            foreach (var thing in UnityEngine.Object.FindObjectsOfType<WorldInteractiveObject>())
            {
                if (thing != null && !string.IsNullOrEmpty(thing.KeyId) && !(thing is LootableContainer))
                {
                    Locked.Add(thing);
                }
            }

            _looked = true;
            _looking = false;

            yield return null;
            if (Singleton<GameWorld>.Instance != world)
            {
                yield break;
            }

            _more = More(world);
        }

        // {"loc":..,"boxes":[{"id","tpl","p","key"?}],"zones":[{"id","p"}]}: every container this raid has and every
        // place a quest can send you, as the map scanner writes them into places.json (the server keeps only the
        // ones that aren't in it). Made once a raid, from the containers already found and one search for the places.
        private static byte[] More(GameWorld world)
        {
            var to = new StringBuilder(32 * 1024);
            to.Append("{\"loc\":");
            World.Text(to, World.Location());
            to.Append(",\"boxes\":[");
            var count = 0;
            foreach (var box in Boxes)
            {
                if (box == null || !box.isActiveAndEnabled)
                {
                    continue;
                }

                Comma(to, count++);
                to.Append("{\"id\":");
                World.Text(to, box.Id);
                to.Append(",\"tpl\":");
                World.Text(to, box.Template ?? "");
                to.Append(",\"p\":");
                At(to, box.transform.position);
                if (!string.IsNullOrEmpty(box.KeyId))
                {
                    to.Append(",\"key\":");
                    World.Text(to, box.KeyId);
                }

                to.Append('}');
            }

            // the middle of each trigger's area, as the scanner takes it
            to.Append("],\"zones\":[");
            count = 0;
            foreach (var trigger in UnityEngine.Object.FindObjectsOfType<TriggerWithId>())
            {
                if (trigger == null || string.IsNullOrEmpty(trigger.Id))
                {
                    continue;
                }

                var area = trigger.GetComponent<Collider>();
                Comma(to, count++);
                to.Append("{\"id\":");
                World.Text(to, trigger.Id);
                to.Append(",\"p\":");
                At(to, area != null ? area.bounds.center : trigger.transform.position);
                to.Append('}');
            }

            to.Append("]}");
            return Encoding.UTF8.GetBytes(to.ToString());
        }

        // [east, north, height]
        private static void At(StringBuilder to, Vector3 at)
        {
            to.Append('[');
            World.Number(to, at.x);
            to.Append(',');
            World.Number(to, at.z);
            to.Append(',');
            World.Number(to, at.y);
            to.Append(']');
        }

        // sent once; again in a while, a few times at most, only when the server couldn't be reached (an answer, even a
        // refusal from a server without the route, ends it). A new world throws it away.
        private static void SendMore(Plugin plugin)
        {
            var bytes = _more;
            _moreSending = true;
            _moreNext = Time.unscaledTime + MoreAgain;
            _moreTries++;
            plugin.Post(MoreRoute, bytes, (ok, answer) =>
            {
                if ((ok || answer != null || _moreTries >= MoreTries) && ReferenceEquals(_more, bytes))
                {
                    _more = null;
                }

                _moreSending = false;
            });
        }

        // ---- what lies about in this raid -------------------------------------------------------------------------

        // {"loc":..,"loose":[[id,tpl,east,north,height,count,quest],..],"inside":{"box id":[[tpl,count],..],..},
        //  "bodies":[[id,east,north,height,name,side,kp,profile],..],"open":["door id",..]}: quest is 1 for a quest
        //  item; kp is 1 for a body a person playing killed (not a bot); profile is whose body it is (the corpse
        //  marker has it too); inside
        //  only lists containers (and bodies) with something in them; open lists the locks that aren't locked any more
        // Each frame's share of it run, timed (for the plugin's line in the log: the worst is one frame's) and kept out
        // of the game's way: a failure says so once and rests until the next raid, as Tick does.
        private static IEnumerator Sliced(IEnumerator work)
        {
            while (true)
            {
                bool more;
                Clock.Restart();
                try
                {
                    more = work.MoveNext();
                }
                catch (Exception e)
                {
                    if (_broken != _world)
                    {
                        Plugin.Log.LogError($"Couldn't read the loot and places: {e}");
                    }

                    _broken = _world;
                    _sending = false;
                    _building = false;
                    yield break;
                }

                var ms = Clock.Elapsed.TotalMilliseconds;
                Spent += ms;
                Worst = Math.Max(Worst, ms);
                if (!more)
                {
                    break;
                }

                yield return work.Current;
            }

            _building = false;
        }

        // past this frame's share: on in the next frame (false: the raid is over, give up)
        private static bool Full()
        {
            return Slice.Elapsed.TotalMilliseconds > SliceMs;
        }

        private static IEnumerator MakeLoot(Plugin plugin, GameWorld world)
        {
            Slice.Restart();
            LootNow.Clear();
            foreach (var loot in world.LootItems.GetValuesEnumerator())
            {
                LootNow.Add(loot);
            }

            AliveNow.Clear();
            foreach (var player in world.AllAlivePlayersList)
            {
                // (one that died on a mounted gun is still on the game's list: see World)
                if (player != null && !World.Dead(player))
                {
                    AliveNow.Add(player);
                }
            }

            var to = Report;
            to.Length = 0;
            to.Append("{\"loc\":");
            World.Text(to, World.Location());
            to.Append(",\"loose\":[");
            var count = 0;
            if (On("loose"))
            {
                foreach (var loot in LootNow)
                {
                    if (Full())
                    {
                        yield return null;
                        if (Singleton<GameWorld>.Instance != world || _over)
                        {
                            yield break;
                        }

                        Slice.Restart();
                    }

                    // not the bodies, nor the mounted guns (the game keeps both as loot)
                    if (loot == null || loot is Corpse || loot.Item == null || string.IsNullOrEmpty(loot.TemplateId))
                    {
                        continue;
                    }

                    var which = loot.GetInstanceID();
                    if (!Mounted.TryGetValue(which, out var mounted))
                    {
                        Mounted[which] = mounted = loot.GetComponent<StationaryWeapon>() != null;
                    }

                    if (mounted)
                    {
                        continue;
                    }

                    var at = loot.transform.position;
                    Comma(to, count++);
                    to.Append('[');
                    World.Text(to, loot.ItemId ?? "");
                    to.Append(',');
                    World.Text(to, loot.TemplateId);
                    to.Append(',');
                    World.Number(to, at.x);
                    to.Append(',');
                    World.Number(to, at.z);
                    to.Append(',');
                    World.Number(to, at.y);
                    to.Append(',');
                    World.Whole(to, Math.Max(1, loot.Item.StackObjectsCount));
                    to.Append(',').Append(loot.Item.QuestItem ? '1' : '0');
                    to.Append(']');
                }
            }

            to.Append("],\"inside\":{");
            var filled = 0;
            if (On("contents"))
            {
                // the location's containers, and the crates of the airdrops
                foreach (var box in Boxes)
                {
                    if (Full())
                    {
                        yield return null;
                        if (Singleton<GameWorld>.Instance != world || _over)
                        {
                            yield break;
                        }

                        Slice.Restart();
                    }

                    filled = Inside(to, box, filled);
                }

                foreach (var box in World.Crates())
                {
                    filled = Inside(to, box, filled);
                }
            }

            // the bodies, each its own container: what it wears and carries (not what's in its secure container, nor
            // the parts of its guns, which come with the gun)
            if (On("contents"))
            {
                foreach (var loot in LootNow)
                {
                    var body = loot as Corpse;
                    if (body != null && Full())
                    {
                        yield return null;
                        if (Singleton<GameWorld>.Instance != world || _over)
                        {
                            yield break;
                        }

                        Slice.Restart();
                    }

                    var root = body != null ? body.Item as CompoundItem : null;
                    if (root == null || string.IsNullOrEmpty(body.ItemId))
                    {
                        continue;
                    }

                    Carried.Clear();
                    CarriedSlot.Clear();
                    CarriedIn.Clear();
                    Carry(root, 0);
                    if (Carried.Count == 0)
                    {
                        continue;
                    }

                    Comma(to, filled++);
                    World.Text(to, body.ItemId);
                    to.Append(':');
                    Rows(to, false);
                }
            }

            to.Append("},\"bodies\":[");
            var bodies = 0;
            if (On("contents"))
            {
                foreach (var loot in LootNow)
                {
                    var body = loot as Corpse;
                    if (body == null || string.IsNullOrEmpty(body.ItemId))
                    {
                        continue;
                    }

                    var at = body.transform.position;
                    Comma(to, bodies++);
                    to.Append('[');
                    World.Text(to, body.ItemId);
                    to.Append(',');
                    World.Number(to, at.x);
                    to.Append(',');
                    World.Number(to, at.z);
                    to.Append(',');
                    World.Number(to, at.y);
                    to.Append(',');
                    World.Text(to, body.PlayerProfileID != null && World.Names.TryGetValue(body.PlayerProfileID, out var name) ? name : "");
                    to.Append(',');
                    World.Text(to, body.PlayerProfileID != null && World.Sides.TryGetValue(body.PlayerProfileID, out var side) ? side : body.Side.ToString());
                    to.Append(',').Append(body.PlayerProfileID != null && World.KilledByPlayers.Contains(body.PlayerProfileID) ? '1' : '0');
                    to.Append(',');
                    World.Text(to, body.PlayerProfileID ?? "");
                    // what it was alive ("Scav", "Boss"), where that's known
                    to.Append(',');
                    World.Text(to, body.PlayerProfileID != null && World.Kinds.TryGetValue(body.PlayerProfileID, out var was) ? was : "");
                    to.Append(']');
                }
            }

            to.Append("],\"open\":[");
            var opened = 0;
            if (On("locks"))
            {
                foreach (var thing in Locked)
                {
                    if (thing != null && thing.DoorState != EDoorState.Locked)
                    {
                        Comma(to, opened++);
                        World.Text(to, thing.Id ?? "");
                    }
                }
            }

            // the containers this raid has: a location doesn't put every one of its containers in every raid
            to.Append("],\"have\":[");
            var have = 0;
            foreach (var box in Boxes)
            {
                if (box != null && box.isActiveAndEnabled)
                {
                    Comma(to, have++);
                    World.Text(to, box.Id);
                }
            }

            // what each living bot wears and carries, by its profile id (its marker's "pid"): as a body's, without the
            // secure container
            to.Append("],\"carried\":{");
            var carrying = 0;
            if (On("carried"))
            {
                foreach (var player in AliveNow)
                {
                    if (Full())
                    {
                        yield return null;
                        if (Singleton<GameWorld>.Instance != world || _over)
                        {
                            yield break;
                        }

                        Slice.Restart();
                    }

                    CompoundItem worn = null;
                    try
                    {
                        if (player != null && World.IsBot(player) && !string.IsNullOrEmpty(player.ProfileId) && player.Inventory != null)
                        {
                            worn = player.Inventory.Equipment;
                        }
                    }
                    catch (Exception)
                    {
                        // this one is left out
                    }

                    if (worn == null)
                    {
                        continue;
                    }

                    Carried.Clear();
                    CarriedSlot.Clear();
                    CarriedIn.Clear();
                    Carry(worn, 0, true);
                    if (Carried.Count == 0)
                    {
                        continue;
                    }

                    Comma(to, carrying++);
                    World.Text(to, player.ProfileId);
                    to.Append(':');
                    Rows(to, true);
                }
            }

            to.Append("}}");
            LootNow.Clear();
            AliveNow.Clear();
            // nothing changed since it was last sent (nearly always): nothing is made of it and nothing sent
            var size = Out.Take(to);
            var print = Out.Print();
            if (print == _lootPrint)
            {
                yield break;
            }

            _sending = true;
            plugin.Post(LootRoute, Out.Bytes, size, (ok, answer) =>
            {
                // sent again next time if it didn't arrive
                _lootPrint = ok ? print : 0;
                _sending = false;
            });
        }

        // what's in one container, if anything: "box id":[[tpl,count],..]
        private static int Inside(StringBuilder to, LootableContainer box, int filled)
        {
            var root = box != null && box.ItemOwner != null ? box.ItemOwner.RootItem as CompoundItem : null;
            if (root == null || root.Grids == null)
            {
                return filled;
            }

            var first = true;
            foreach (var grid in root.Grids)
            {
                foreach (var item in Il2Cpp.Items(grid.Items))
                {
                    if (first)
                    {
                        Comma(to, filled++);
                        World.Text(to, box.Id);
                        to.Append(":[");
                    }
                    else
                    {
                        to.Append(',');
                    }

                    first = false;
                    to.Append('[');
                    World.Text(to, item.StringTemplateId);
                    to.Append(',');
                    World.Whole(to, Math.Max(1, item.StackObjectsCount));
                    to.Append(']');
                }
            }

            if (!first)
            {
                to.Append(']');
            }

            return filled;
        }

        private static readonly List<Item> Carried = new List<Item>();
        // for each of those, the slot it's worn in; null for what lies in a pocket, a rig or a bag
        private static readonly List<string> CarriedSlot = new List<string>();
        // for each of those, the slot of what it lies in ("TacticalVest", "Pockets", "Backpack"), however deep; null for
        // what's worn
        private static readonly List<string> CarriedIn = new List<string>();

        // What Carry found, as the page reads it: [template, how many], with the slot it's worn in ("Headwear") when it's
        // worn; for a living bot (where), [template, how many, null, the slot of what it lies in] when it lies in its rig,
        // pockets or backpack, so the page can say what's in each
        private static void Rows(StringBuilder to, bool where)
        {
            to.Append('[');
            for (var i = 0; i < Carried.Count; i++)
            {
                if (i > 0)
                {
                    to.Append(',');
                }

                to.Append('[');
                World.Text(to, Carried[i].StringTemplateId);
                to.Append(',');
                World.Whole(to, Math.Max(1, Carried[i].StackObjectsCount));
                if (CarriedSlot[i] != null)
                {
                    to.Append(',');
                    World.Text(to, CarriedSlot[i]);
                }
                else if (where && CarriedIn[i] != null)
                {
                    to.Append(",null,");
                    World.Text(to, CarriedIn[i]);
                }

                to.Append(']');
            }

            to.Append(']');
        }

        // What a body (or a bag on it) holds: whatever is worn in its slots, and what lies in its pockets, rig and bags,
        // a few bags deep. Not the secure container, which can't be looted, except on a living bot (secure): what's in
        // it is told too, each in the slot "SecuredContainer", so the page can say it's there and that it can't be looted
        // (a bot that puts what it finds in there no longer seems to have lost it).
        private static void Carry(CompoundItem holder, int depth, bool secure = false, string top = null)
        {
            if (depth > 3 || Carried.Count > 200)
            {
                return;
            }

            if (depth == 0 && holder.Slots != null)
            {
                foreach (var slot in holder.Slots)
                {
                    var worn = slot != null ? slot.ContainedItem : null;
                    if (worn == null)
                    {
                        continue;
                    }

                    if (slot.ID == "SecuredContainer")
                    {
                        if (secure && worn is CompoundItem kept && kept.Grids != null)
                        {
                            foreach (var grid in kept.Grids)
                            {
                                foreach (var item in Il2Cpp.Items(grid.Items))
                                {
                                    if (Carried.Count > 200)
                                    {
                                        return;
                                    }

                                    Carried.Add(item);
                                    CarriedSlot.Add("SecuredContainer");
                                    CarriedIn.Add(null);
                                }
                            }
                        }

                        continue;
                    }

                    // pockets are a slot of their own; what's in them counts, not the pockets
                    if (slot.ID != "Pockets")
                    {
                        Carried.Add(worn);
                        CarriedSlot.Add(slot.ID);
                        CarriedIn.Add(null);
                    }

                    if (worn is CompoundItem bag)
                    {
                        Carry(bag, depth + 1, false, slot.ID);
                    }
                }

                return;
            }

            if (holder.Grids == null)
            {
                return;
            }

            foreach (var grid in holder.Grids)
            {
                foreach (var item in Il2Cpp.Items(grid.Items))
                {
                    Carried.Add(item);
                    CarriedSlot.Add(null);
                    CarriedIn.Add(top);
                    if (item is CompoundItem inner && inner.Grids != null && inner.Grids.Length > 0)
                    {
                        Carry(inner, depth + 1, false, top);
                    }
                }
            }
        }

        // ---- writing --------------------------------------------------------------------------------------------

        private static void Comma(StringBuilder to, int before)
        {
            if (before > 0)
            {
                to.Append(',');
            }
        }
    }
}
