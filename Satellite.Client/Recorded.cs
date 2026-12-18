using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;

namespace Satellite.Client
{
    // What a raid's recording needs beyond where everybody is (see the server's Recorder): each said once, as an event.
    //   "switch"      a switch and how it stands: {"id","nm":its name,"st":"Open"|"Shut"|..,"at":[east,north,height]},
    //                 every one as the raid begins, and again whenever one changes
    //   "end"         the player's raid is over: {"st":"Survived"|"Killed"|..,"ex":the extract's name}
    //   "left"        a bot left the raid alive (it extracted): {"wk":what kind it was,"at":[..]}
    //   "orbit.main"  what each ORBIT squad is out to do, whenever that changes: {"s":ORBIT's own snapshot}
    //   "orbit.field" ORBIT's field over the map, every two minutes: {"s":ORBIT's own snapshot}
    //   "door"        a door opened, shut or unlocked: {"id","nm":its name,"st":how it stands now,"was":before,
    //                 "at":[..]}, whose: the nearest one alive within DoorReach of it (with nobody that near, not told)
    //                 A padlock shot off (Tarkov 1.3's shootable padlocks, on doors and crates) is a door event too:
    //                 {"id","nm" (the door's or the crate's),"st":"Shut","was":"Locked","pl":1,"pc":1 on a crate,
    //                 "gr":1 when a grenade blew it off,"at":the padlock}, whose: who shot it or threw the grenade.
    //                 The door's own unlock that follows isn't told again.
    // ORBIT's snapshots are passed on as they are (every public field, by its own name), so a newer ORBIT's are
    // recorded whole without this plugin knowing them; places in them are the game's own x, y (height), z.
    internal static class Recorded
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // ---- switches ----
        private static GameWorld _world;
        private static readonly Dictionary<WorldInteractiveObject, string> Switches = new Dictionary<WorldInteractiveObject, string>();
        private static bool _switchesFailed;
        private static readonly Dictionary<WorldInteractiveObject, string> Doors = new Dictionary<WorldInteractiveObject, string>();
        // how each door last stood still (Locked, Shut or Open): what it was before a change, as the game's own "before"
        // is only the moment in between (Interacting), so an unlock would look like a door shut
        private static readonly Dictionary<WorldInteractiveObject, EDoorState> DoorStood = new Dictionary<WorldInteractiveObject, EDoorState>();
        private const float DoorReach = 4f;

        // called with every report of a raid that's watched or recorded
        internal static void Tick()
        {
            var world = Singleton<GameWorld>.Instance;
            if (world == null || !World.Watched)
            {
                return;
            }

            if (world != _world)
            {
                Forget();
                _world = world;
                FindSwitches();
            }

            Orbit();
            Pickups.Flush();
            FikaSide.Look();
            PhobosField();
        }

        // Somebody playing is gone from the raid without dying: {"wk":their kind,"at":[..],"x":1 when Fika says they
        // extracted (else they only left: a disconnect, say)}
        internal static void PersonLeft(Player player, string name, string kind, Vector3 at)
        {
            try
            {
                var who = !ReferenceEquals(player, null) ? player.ProfileId : null;
                if (string.IsNullOrEmpty(who))
                {
                    return;
                }

                var extracted = FikaSide.Extracted(player);
                Events.Add("left", who, name, Time.realtimeSinceStartup, to =>
                {
                    to.Append("{\"wk\":");
                    World.Text(to, kind ?? "");
                    to.Append(extracted ? ",\"x\":1" : ",\"x\":0");
                    World.Spot(to, "at", at);
                    to.Append('}');
                });
            }
            catch (Exception)
            {
                // not told
            }
        }

        // ---- Phobos's field over the map, every two minutes: {"s":{GridCols, GridRows, WorldMinX, WorldMinZ,
        // CellSize, Advection:[{X,Y,Fx,Fz}], Convergence:[..], Zones:[{X,Y,Radius,Force,Decay}]}}, named as ORBIT's is
        private static float _phobosAt = -1000f;

        private static void PhobosField()
        {
            var now = Time.realtimeSinceStartup;
            if (World.BrainsOff || now - _phobosAt < 120f)
            {
                return;
            }

            _phobosAt = now;
            try
            {
                var system = Hooks.Get(Objectives.PhobosManager(), "LocationSystem");
                if (system == null || !(Hooks.Get(system, "GridSize") is Vector2Int grid) || !(Hooks.Get(system, "WorldMin") is Vector2 low))
                {
                    return;
                }

                var text = new StringBuilder(8192);
                text.Append("{\"GridCols\":").Append(grid.x).Append(",\"GridRows\":").Append(grid.y).Append(",\"WorldMinX\":");
                Number(text, low.x);
                text.Append(",\"WorldMinZ\":");
                Number(text, low.y);
                text.Append(",\"CellSize\":");
                Number(text, Hooks.Float(system, "CellSize"));
                text.Append(",\"Advection\":");
                Cells(text, Hooks.Get(system, "AdvectionField") as Array, grid);
                text.Append(",\"Convergence\":");
                Cells(text, Hooks.Get(system, "ConvergenceField") as Array, grid);
                text.Append(",\"Zones\":[");
                var count = 0;
                if (Hooks.Get(system, "Zones") is IEnumerable zones)
                {
                    foreach (var zone in zones)
                    {
                        if (zone == null || !(Hooks.Get(zone, "Coords") is Vector2Int at) || count >= 500)
                        {
                            continue;
                        }

                        text.Append(count++ > 0 ? "," : "").Append("{\"X\":").Append(at.x).Append(",\"Y\":").Append(at.y).Append(",\"Radius\":");
                        Number(text, Hooks.Float(zone, "Radius"));
                        text.Append(",\"Force\":");
                        Number(text, Hooks.Float(zone, "Force"));
                        text.Append(",\"Decay\":");
                        Number(text, Hooks.Float(zone, "Decay"));
                        text.Append('}');
                    }
                }

                text.Append("]}");
                if (text.Length > 300_000)
                {
                    return;
                }

                var said = text.ToString();
                Events.Add("phobos.field", null, null, now, to => to.Append("{\"s\":").Append(said).Append('}'));
            }
            catch (Exception)
            {
                // not this time
            }
        }

        private static void Cells(StringBuilder to, Array field, Vector2Int grid)
        {
            to.Append('[');
            var count = 0;
            if (field != null && field.Rank == 2)
            {
                for (var x = 0; x < grid.x && x < field.GetLength(0); x++)
                {
                    for (var y = 0; y < grid.y && y < field.GetLength(1); y++)
                    {
                        if (!(field.GetValue(x, y) is Vector2 v) || v.sqrMagnitude < 0.0001f || count >= 6000)
                        {
                            continue;
                        }

                        to.Append(count++ > 0 ? "," : "").Append("{\"X\":").Append(x).Append(",\"Y\":").Append(y).Append(",\"Fx\":");
                        Number(to, v.x);
                        to.Append(",\"Fz\":");
                        Number(to, v.y);
                        to.Append('}');
                    }
                }
            }

            to.Append(']');
        }

        // The player's raid is over: the switches and doors let go of at once, not when the next raid begins, so the
        // game's clean-up after the raid finds nothing of it held here. (The world is kept, so they aren't looked for
        // again in the raid that's ending.)
        internal static void Release()
        {
            Unhook(Switches, SwitchChanged);
            Unhook(Doors, DoorChanged);
            DoorStood.Clear();
            ForgetPadlocks();
            Things.Release();
        }

        private static void Unhook(Dictionary<WorldInteractiveObject, string> all, Action<WorldInteractiveObject, EDoorState, EDoorState> changed)
        {
            foreach (var one in all.Keys)
            {
                try
                {
                    if (one != null)
                    {
                        one.OnDoorStateChanged -= changed;
                    }
                }
                catch (Exception)
                {
                    // gone with its scene
                }
            }

            all.Clear();
        }

        internal static void Forget()
        {
            _phobosAt = -1000f;
            foreach (var one in Switches.Keys)
            {
                try
                {
                    if (one != null)
                    {
                        one.OnDoorStateChanged -= SwitchChanged;
                    }
                }
                catch (Exception)
                {
                    // gone with its scene
                }
            }

            Switches.Clear();
            foreach (var one in Doors.Keys)
            {
                try
                {
                    if (one != null)
                    {
                        one.OnDoorStateChanged -= DoorChanged;
                    }
                }
                catch (Exception)
                {
                    // gone with its scene
                }
            }

            Doors.Clear();
            DoorStood.Clear();
            ForgetPadlocks();
            _world = null;
            _mainRevision = int.MinValue;
            _fieldAt = -1000f;
        }

        // a room's light switch, by its id or name ("switch_custom_Light_00012"), as the page tells them too
        private static readonly System.Text.RegularExpressions.Regex LightSwitch =
            new System.Text.RegularExpressions.Regex("(^|[^a-z])lights?([^a-z]|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        private static void FindSwitches()
        {
            if (_switchesFailed)
            {
                return;
            }

            try
            {
                // (asked for by the type the game keeps them under: asked for as Switch, nothing comes back)
                foreach (var one in LocationScene.GetAllObjects<WorldInteractiveObject>(true))
                {
                    // a door: told only when somebody opens, shuts or unlocks it (at most 1500 a map)
                    if (one is Door && !Doors.ContainsKey(one) && Doors.Count < 1500)
                    {
                        Doors[one] = string.IsNullOrEmpty(one.Id) ? "i" + one.GetInstanceID() : one.Id;
                        DoorStood[one] = one.DoorState;
                        one.OnDoorStateChanged += DoorChanged;
                        continue;
                    }

                    if (!(one is Switch) || one == null || Switches.ContainsKey(one))
                    {
                        continue;
                    }

                    // (a room's light switch isn't one anybody looks for: Customs alone has 76. Only power switches, levers,
                    // extract and door switches, alarms and buttons, 150 at most)
                    var id = string.IsNullOrEmpty(one.Id) ? "i" + one.GetInstanceID() : one.Id;
                    if (LightSwitch.IsMatch(id) || LightSwitch.IsMatch(one.name ?? "") || Switches.Count >= 150)
                    {
                        continue;
                    }

                    Switches[one] = id;
                    one.OnDoorStateChanged += SwitchChanged;
                    Said(one, id, one.DoorState);
                }
            }
            catch (Exception e)
            {
                _switchesFailed = true;
                Plugin.Log.LogWarning($"Switches aren't recorded: {e.Message}");
            }
        }

        private static void SwitchChanged(WorldInteractiveObject one, EDoorState before, EDoorState after)
        {
            try
            {
                if (one != null && before != after && Switches.TryGetValue(one, out var id))
                {
                    Said(one, id, after);
                }
            }
            catch (Exception)
            {
                // not told
            }
        }

        private static void DoorChanged(WorldInteractiveObject one, EDoorState before, EDoorState after)
        {
            try
            {
                // (the moments in between, interacting and being breached, aren't told: only where it ends up, against
                // where it last stood: Locked to Shut or Open is an unlock)
                if (one == null || !Doors.TryGetValue(one, out var id) || _world == null)
                {
                    return;
                }

                if (after == EDoorState.Locked)
                {
                    DoorStood[one] = after;
                    return;
                }

                if (!(after == EDoorState.Open || after == EDoorState.Shut))
                {
                    return;
                }

                var stood = DoorStood.TryGetValue(one, out var last) ? last : before;
                DoorStood[one] = after;
                if (stood == after)
                {
                    return;
                }

                // (a padlock shot off it has just unlocked it: that's told as the padlock, by who shot it, not as an
                // unlock by whoever stands nearest)
                if (stood == EDoorState.Locked && PadlockJustBroke(one))
                {
                    return;
                }

                before = stood;

                var at = one.transform.position;
                string who = null;
                var best = DoorReach * DoorReach;
                foreach (var player in _world.AllAlivePlayersList)
                {
                    if (player == null)
                    {
                        continue;
                    }

                    var d = (player.Position - at).sqrMagnitude;
                    if (d < best)
                    {
                        best = d;
                        who = player.ProfileId;
                    }
                }

                // (nobody by it: the map moving its own doors, not news)
                if (who == null)
                {
                    return;
                }

                World.Names.TryGetValue(who, out var name);

                var doorName = one.name ?? "";
                var now = after.ToString();
                var was = before.ToString();
                Events.Add("door", who, name, Time.realtimeSinceStartup, to =>
                {
                    to.Append("{\"id\":");
                    World.Text(to, id);
                    to.Append(",\"nm\":");
                    World.Text(to, doorName);
                    to.Append(",\"st\":");
                    World.Text(to, now);
                    to.Append(",\"was\":");
                    World.Text(to, was);
                    World.Spot(to, "at", at);
                    to.Append('}');
                });
            }
            catch (Exception)
            {
                // not told
            }
        }

        private static void Said(WorldInteractiveObject one, string id, EDoorState state)
        {
            var at = one.transform.position;
            var name = one.name ?? "";
            var stands = state.ToString();
            Events.Add("switch", null, null, Time.realtimeSinceStartup, to =>
            {
                to.Append("{\"id\":");
                World.Text(to, id);
                to.Append(",\"nm\":");
                World.Text(to, name);
                to.Append(",\"st\":");
                World.Text(to, stands);
                World.Spot(to, "at", at);
                to.Append('}');
            });
        }

        // ---- the raid's end, and bots that leave it alive ----
        // (planned with the plugin's other patches, which are made together: see Hooks)
        internal static void Hook()
        {
            try
            {
                var sight = AccessTools.Method(typeof(EnemyInfo), nameof(EnemyInfo.SetVisible), new[] { typeof(bool) });
                Hooks.Plan(sight, prefix: new HarmonyMethod(typeof(Recorded), nameof(BeforeSight)),
                    postfix: new HarmonyMethod(typeof(Recorded), nameof(AfterSight)), what: "Bot sightings");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Bot sightings are unavailable: {e.Message}");
            }

            try
            {
                var end = AccessTools.Method(typeof(Player), nameof(Player.OnGameSessionEnd));
                Hooks.Plan(end, postfix: new HarmonyMethod(typeof(Recorded).GetMethod(nameof(Ended), Any)));
            }
            catch (Exception)
            {
                // the raid's end isn't told
            }

            try
            {
                // (SPT 5.0: the bot is BotData's _owner, a property of the interop's; 4.1 looked for its field by type)
                var remove = AccessTools.Method(typeof(BotLeaveData), nameof(BotLeaveData.RemoveFromMap));
                Hooks.Plan(remove, prefix: new HarmonyMethod(typeof(Recorded).GetMethod(nameof(Leaving), Any)));
            }
            catch (Exception)
            {
                // bots that extract aren't told
            }
        }

        // ---- padlocks shot off ----
        // (Tarkov 1.3: a padlock is a TriggerBallistic; a hit or a blast that breaks it spends it, _isDone, and its
        // handlers unlock the door or crate and hide the lock. Both are the trigger's own, called by the game's
        // events, so hooked here; the state before is kept, so a hit on one spent already isn't told.)
        // What each padlock holds shut is the HandlerInteractable listening to its trigger id: looked up the first
        // time one breaks in a raid, so a crate by a door isn't taken for the door.
        private static Dictionary<IntPtr, WorldInteractiveObject> _padlockHolds;
        // the doors and crates whose padlock broke just now (by pointer): the unlock that follows isn't told again
        private static readonly Dictionary<IntPtr, float> PadlockBroke = new Dictionary<IntPtr, float>();
        // the padlocks told (by pointer): one hook inside another (a door's blast check calling the trigger's) tells once
        private static readonly HashSet<IntPtr> PadlocksTold = new HashSet<IntPtr>();
        private const float PadlockUnlockWithin = 3f;
        private const float PadlockDoorReach = 3f;
        private const EDamageType Blasts = EDamageType.Explosion | EDamageType.GrenadeFragment | EDamageType.Landmine
            | EDamageType.Artillery | EDamageType.ThermobaricExplosion;

        internal static void HookPadlocks()
        {
            try
            {
                var type = typeof(EFT.GameTriggers.TriggerBallistic);
                var before = new HarmonyMethod(typeof(Recorded).GetMethod(nameof(BeforePadlock), Any));
                Hooks.Plan(AccessTools.Method(type, "OnBallisticHit"), prefix: before,
                    postfix: new HarmonyMethod(typeof(Recorded).GetMethod(nameof(PadlockShot), Any)), what: "Padlocks shot");
                var blown = new HarmonyMethod(typeof(Recorded).GetMethod(nameof(PadlockBlown), Any));
                Hooks.Plan(AccessTools.Method(type, "OnExplosion"), prefix: before, postfix: blown, what: "Padlocks shot");
                // (a door's padlock has its own blast check, over the trigger's: hooked as well, each padlock told once)
                Hooks.Plan(AccessTools.Method(typeof(EFT.GameTriggers.TriggerDoorBallistic), "OnExplosion"), prefix: before,
                    postfix: blown, what: "Padlocks shot");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Padlocks shot aren't recorded: {e.Message}");
            }
        }

        private static void ForgetPadlocks()
        {
            _padlockHolds = null;
            PadlockBroke.Clear();
            PadlocksTold.Clear();
        }

        // what a padlock holds shut (a door or a crate), or null when that isn't known
        private static WorldInteractiveObject PadlockHolds(EFT.GameTriggers.TriggerBallistic trigger)
        {
            // (a door's padlock names its door itself)
            var door = trigger.TryCast<EFT.GameTriggers.TriggerDoorBallistic>()?._door;
            if (door != null)
            {
                return door;
            }

            if (_padlockHolds == null)
            {
                _padlockHolds = new Dictionary<IntPtr, WorldInteractiveObject>();
                var byId = new Dictionary<string, WorldInteractiveObject>();
                foreach (var one in LocationScene.GetAllObjects<WorldInteractiveObject>(true))
                {
                    if (one != null && !string.IsNullOrEmpty(one.Id))
                    {
                        byId[one.Id] = one;
                    }
                }

                var openers = new Dictionary<string, WorldInteractiveObject>();
                foreach (var h in UnityEngine.Object.FindObjectsOfType<EFT.GameTriggers.BaseTriggerHandler>(true))
                {
                    var opener = h != null ? h.TryCast<EFT.GameTriggers.HandlerInteractable>() : null;
                    var id = opener != null ? opener._triggerId : null;
                    if (string.IsNullOrEmpty(id) || openers.ContainsKey(id))
                    {
                        continue;
                    }

                    var holds = opener._interactable;
                    if (holds == null && !string.IsNullOrEmpty(opener._interactableId))
                    {
                        byId.TryGetValue(opener._interactableId, out holds);
                    }

                    if (holds != null)
                    {
                        openers[id] = holds;
                    }
                }

                foreach (var one in UnityEngine.Object.FindObjectsOfType<EFT.GameTriggers.TriggerBallistic>(true))
                {
                    var id = one != null ? one._triggerId : null;
                    if (!string.IsNullOrEmpty(id) && openers.TryGetValue(id, out var holds))
                    {
                        _padlockHolds[one.Pointer] = holds;
                    }
                }
            }

            return _padlockHolds.TryGetValue(trigger.Pointer, out var held) ? held : null;
        }

        private static bool PadlockJustBroke(WorldInteractiveObject one) =>
            PadlockBroke.TryGetValue(one.Pointer, out var at) && Time.realtimeSinceStartup - at < PadlockUnlockWithin;

        private static void BeforePadlock(EFT.GameTriggers.TriggerBallistic __instance, out bool __state)
        {
            __state = true;
            try
            {
                __state = __instance == null || __instance._isDone;
                // (the unlock may come inside this call: marked now, in case this hit breaks it)
                if (!__state && _world != null && PadlockHolds(__instance) is { } holds)
                {
                    PadlockBroke[holds.Pointer] = Time.realtimeSinceStartup;
                }
            }
            catch (Exception)
            {
                // not told
            }
        }

        private static void PadlockShot(EFT.GameTriggers.TriggerBallistic __instance, EFT.Ballistics.DamageInfo __0, bool __state)
        {
            if (__state)
            {
                return;
            }

            string who = null;
            var blast = false;
            try
            {
                // (a grenade's fragments reach a padlock as hits too: told as blown off)
                blast = __0 != null && (__0.DamageType & Blasts) != 0;
                who = __0?.Player?.iPlayer?.ProfileId;
            }
            catch (Exception)
            {
                // nobody known
            }

            Padlock(__instance, who, blast);
        }

        private static void PadlockBlown(EFT.GameTriggers.TriggerBallistic __instance, int __2, bool __state)
        {
            if (!__state)
            {
                Padlock(__instance, World.ProfileOfRaidId(__2), true);
            }
        }

        private static void Padlock(EFT.GameTriggers.TriggerBallistic trigger, string who, bool grenade)
        {
            try
            {
                if (trigger == null || _world == null)
                {
                    return;
                }

                var holds = PadlockHolds(trigger);
                if (!trigger._isDone)
                {
                    // (hit, not broken: the mark from before the hit is let go of)
                    if (holds != null)
                    {
                        PadlockBroke.Remove(holds.Pointer);
                    }

                    return;
                }

                if (!PadlocksTold.Add(trigger.Pointer))
                {
                    return;
                }

                var struck = trigger._targetCollider;
                var at = struck != null ? struck.transform.position : trigger.transform.position;
                string id = "", thingName = "";
                var crate = false;
                if (holds != null)
                {
                    PadlockBroke[holds.Pointer] = Time.realtimeSinceStartup;
                    thingName = holds.name ?? "";
                    if (holds.TryCast<Door>() != null)
                    {
                        // (by the id the door's own events have)
                        id = Doors.TryGetValue(holds, out var known) ? known
                            : string.IsNullOrEmpty(holds.Id) ? "i" + holds.GetInstanceID() : holds.Id;
                    }
                    else
                    {
                        crate = true;
                        id = holds.Id ?? "";
                    }
                }
                else
                {
                    // (what it holds isn't known: the nearest door, and with none near, a crate)
                    var best = PadlockDoorReach * PadlockDoorReach;
                    foreach (var door in Doors)
                    {
                        if (door.Key == null)
                        {
                            continue;
                        }

                        var d = (door.Key.transform.position - at).sqrMagnitude;
                        if (d < best)
                        {
                            best = d;
                            id = door.Value;
                            thingName = door.Key.name ?? "";
                        }
                    }

                    crate = id.Length == 0;
                }

                string name = null;
                if (!string.IsNullOrEmpty(who))
                {
                    World.Names.TryGetValue(who, out name);
                }

                Events.Add("door", who, name, Time.realtimeSinceStartup, to =>
                {
                    to.Append("{\"id\":");
                    World.Text(to, id);
                    to.Append(",\"nm\":");
                    World.Text(to, thingName);
                    to.Append(",\"st\":\"Shut\",\"was\":\"Locked\",\"pl\":1");
                    if (crate) to.Append(",\"pc\":1");
                    if (grenade) to.Append(",\"gr\":1");
                    World.Spot(to, "at", at);
                    to.Append('}');
                });
            }
            catch (Exception)
            {
                // not told
            }
        }

        // Squad callouts, including reloads and requests for help. Excludes pain and death sounds.
        private static readonly HashSet<EPhraseTrigger> Callouts = new HashSet<EPhraseTrigger>
        {
            EPhraseTrigger.OnEnemyGrenade, EPhraseTrigger.OnGrenade, EPhraseTrigger.FollowMe,
            EPhraseTrigger.Gogogo, EPhraseTrigger.Suppress, EPhraseTrigger.Covering,
            EPhraseTrigger.Going, EPhraseTrigger.Regroup, EPhraseTrigger.Roger,
            EPhraseTrigger.Negative, EPhraseTrigger.GetInCover, EPhraseTrigger.GetBack,
            EPhraseTrigger.HoldPosition, EPhraseTrigger.OnYourOwn, EPhraseTrigger.Repeat,
            EPhraseTrigger.Stop, EPhraseTrigger.Ready, EPhraseTrigger.OnPosition,
            EPhraseTrigger.CoverMe, EPhraseTrigger.LostVisual, EPhraseTrigger.OnLostVisual,
            EPhraseTrigger.Rat, EPhraseTrigger.OnFirstContact, EPhraseTrigger.OnRepeatedContact,
            EPhraseTrigger.OnEnemyConversation, EPhraseTrigger.OnEnemyShot, EPhraseTrigger.SniperPhrase,
            EPhraseTrigger.EnemyDown, EPhraseTrigger.GoodWork, EPhraseTrigger.OnFriendlyDown,
            EPhraseTrigger.LootBody, EPhraseTrigger.LootGeneric, EPhraseTrigger.OnLoot,
            EPhraseTrigger.CheckHim, EPhraseTrigger.OnWeaponReload, EPhraseTrigger.NeedMedkit,
            EPhraseTrigger.NeedSniper, EPhraseTrigger.NeedHelp, EPhraseTrigger.OnSix,
            EPhraseTrigger.LeftFlank, EPhraseTrigger.RightFlank, EPhraseTrigger.InTheFront,
            EPhraseTrigger.NoisePhrase, EPhraseTrigger.OpenDoor, EPhraseTrigger.OnFight,
            EPhraseTrigger.GoForward, EPhraseTrigger.UnderFire, EPhraseTrigger.NeedAmmo,
            EPhraseTrigger.OnOutOfAmmo,
        };

        public static void VoicePlayed(object __instance, EPhraseTrigger __0, bool __runOriginal, bool __result)
        {
            if (!__runOriginal || !__result || !World.Watched || World.BrainsOff || Events.Raid.Length == 0
                || !Callouts.Contains(__0)) return;
            var player = Hooks.Get(__instance, "Player") as Player;
            if (player == null || (player.AIData?.BotOwner?.BotsGroup?.MembersCount ?? 0) < 2) return;
            Events.Add("bot.voice", player.ProfileId, player.Profile?.Nickname, Time.realtimeSinceStartup, to =>
            {
                to.Append("{\"phrase\":");
                World.Text(to, __0.ToString());
                to.Append('}');
            });
        }

        private static void BeforeSight(EnemyInfo __instance, bool __0, out bool __state)
        {
            __state = __0 && !__instance.IsVisible;
        }

        private static void AfterSight(EnemyInfo __instance, bool __state)
        {
            if (!__state || !__instance.IsVisible || !World.Watched || World.BrainsOff || Events.Raid.Length == 0) return;
            var target = __instance.Person;
            var observer = __instance.Owner;
            if (observer == null || target == null || !target.IsAI || string.IsNullOrEmpty(target.ProfileId)) return;
            // one sighting per contact: a bot that keeps seeing the same one (in and out of view as it peeks) says
            // it again only after 5 s without it, as the page shows them
            var key = (observer.ProfileId, target.ProfileId);
            var now = Time.realtimeSinceStartup;
            bool again = LastSight.TryGetValue(key, out var last) && now - last < 5f;
            LastSight[key] = now;
            if (again) return;
            ReportSight(observer.ProfileId, target.ProfileId);
        }

        private static readonly Dictionary<(string, string), float> LastSight = new Dictionary<(string, string), float>();

        internal static void ForgetSights() => LastSight.Clear();

        private static void ReportSight(string observer, string target)
        {
            Events.Add("bot.sight", observer, null, Time.realtimeSinceStartup, to =>
            {
                to.Append("{\"target\":");
                World.Text(to, target);
                to.Append('}');
            });
        }

        // Player.OnGameSessionEnd(ExitStatus exitStatus, float pastTime, string locationId, string exitName)
        public static void Ended(Player __instance, object __0, string __2, string __3)
        {
            try
            {
                if (__instance == null || !__instance.IsYourPlayer || __2 == "hideout")
                {
                    return;
                }

                var status = Convert.ToString(__0);
                var exit = __3 ?? "";
                Release();
                var at = __instance.Position;
                // "inv": what they have on them now, [template, how many] (the server prices it: what they got out with)
                var had = new List<KeyValuePair<string, int>>();
                try
                {
                    Had(__instance.Inventory != null ? __instance.Inventory.Equipment : null, had, 0);
                }
                catch (Exception)
                {
                    had.Clear();
                }

                Events.Add("end", __instance.ProfileId, null, Time.realtimeSinceStartup, to =>
                {
                    to.Append("{\"st\":");
                    World.Text(to, status);
                    to.Append(",\"ex\":");
                    World.Text(to, exit);
                    World.Spot(to, "at", at);
                    if (had.Count > 0)
                    {
                        to.Append(",\"inv\":[");
                        for (var i = 0; i < had.Count; i++)
                        {
                            to.Append(i > 0 ? ",[" : "[");
                            World.Text(to, had[i].Key);
                            to.Append(',').Append(had[i].Value).Append(']');
                        }

                        to.Append(']');
                    }

                    to.Append('}');
                });
            }
            catch (Exception)
            {
                // not told
            }
        }

        // everything somebody has on them: what's worn in each slot (not the pockets themselves) and what's in it, the
        // secure container's too, a few bags deep
        private static void Had(EFT.InventoryLogic.CompoundItem holder, List<KeyValuePair<string, int>> into, int depth)
        {
            if (holder == null || depth > 4 || into.Count > 400)
            {
                return;
            }

            if (holder.Slots != null)
            {
                foreach (var slot in holder.Slots)
                {
                    var worn = slot != null ? slot.ContainedItem : null;
                    if (worn == null)
                    {
                        continue;
                    }

                    if (depth > 0 || (slot.ID != "Pockets" && slot.ID != "SecuredContainer"))
                    {
                        into.Add(new KeyValuePair<string, int>(worn.TemplateId.ToString(), Math.Max(1, worn.StackObjectsCount)));
                    }

                    if (depth == 0 && worn is EFT.InventoryLogic.CompoundItem bag)
                    {
                        Had(bag, into, depth + 1);
                    }
                }
            }

            if (holder.Grids == null)
            {
                return;
            }

            foreach (var grid in holder.Grids)
            {
                foreach (var item in Il2Cpp.Items(grid.Items))
                {
                    into.Add(new KeyValuePair<string, int>(item.TemplateId.ToString(), Math.Max(1, item.StackObjectsCount)));
                    if (item is EFT.InventoryLogic.CompoundItem inner && inner.Grids != null && inner.Grids.Length > 0)
                    {
                        Had(inner, into, depth + 1);
                    }
                }
            }
        }

        // a bot taken off the map while it's alive: it extracted
        public static void Leaving(BotLeaveData __instance)
        {
            try
            {
                if (!World.Watched || __instance == null)
                {
                    return;
                }

                var player = __instance._owner?.GetPlayer;
                if (player == null || player.HealthController == null || !player.HealthController.IsAlive)
                {
                    return;
                }

                var who = player.ProfileId;
                World.Names.TryGetValue(who, out var name);
                World.Kinds.TryGetValue(who, out var kind);
                var at = player.Position;
                Events.Add("left", who, name, Time.realtimeSinceStartup, to =>
                {
                    to.Append("{\"wk\":");
                    World.Text(to, kind ?? "");
                    World.Spot(to, "at", at);
                    to.Append('}');
                });
            }
            catch (Exception)
            {
                // not told
            }
        }

        // ---- ORBIT: what its squads are out to do, and its field ----
        private static bool _orbitLooked;
        private static PropertyInfo _available;
        private static PropertyInfo _revision;
        private static MethodInfo _main;
        private static MethodInfo _field;
        private static int _mainRevision = int.MinValue;
        private static float _mainAt = -1000f;
        private static float _fieldAt = -1000f;
        private static readonly StringBuilder Dumped = new StringBuilder(4096);

        private static void Orbit()
        {
            if (World.BrainsOff)
            {
                return;
            }

            if (!_orbitLooked)
            {
                _orbitLooked = true;
                try
                {
                    var telemetry = Types.Find("Orbit.Api.OrbitTelemetry");
                    const BindingFlags open = BindingFlags.Public | BindingFlags.Static;
                    _available = telemetry?.GetProperty("IsAvailable", open);
                    _revision = telemetry?.GetProperty("MainObjectivesRevision", open);
                    _main = telemetry?.GetMethod("GetMainObjectivesSnapshot", open, null, Type.EmptyTypes, null);
                    _field = telemetry?.GetMethod("GetFieldSnapshot", open, null, Type.EmptyTypes, null);
                }
                catch (Exception)
                {
                    // an ORBIT without them
                }
            }

            var now = Time.realtimeSinceStartup;
            try
            {
                if (_main == null && _field == null || (_available != null && !(_available.GetValue(null, null) is bool on && on)))
                {
                    return;
                }

                // what the squads are out to do: when ORBIT says it changed (or, from an ORBIT that doesn't say, every
                // ten seconds), and never more than once in two seconds
                if (_main != null && now - _mainAt >= 2f)
                {
                    var revision = _revision != null ? Convert.ToInt32(_revision.GetValue(null, null)) : (int)(now / 10f);
                    if (revision != _mainRevision)
                    {
                        _mainRevision = revision;
                        _mainAt = now;
                        Snapshot("orbit.main", _main.Invoke(null, null), now, 60_000);
                    }
                }

                if (_field != null && now - _fieldAt >= 120f)
                {
                    _fieldAt = now;
                    Snapshot("orbit.field", _field.Invoke(null, null), now, 200_000);
                }
            }
            catch (Exception)
            {
                // not this time
            }
        }

        private static void Snapshot(string kind, object what, float now, int most)
        {
            if (what == null)
            {
                return;
            }

            Dumped.Length = 0;
            Dump(Dumped, what, 0);
            if (Dumped.Length < 3 || Dumped.Length > most)
            {
                return;
            }

            var text = Dumped.ToString();
            Events.Add(kind, null, null, now, to => to.Append("{\"s\":").Append(text).Append('}'));
        }

        // anything as JSON: numbers, words, lists, and every public field and property of the rest, by its own name
        private static readonly Dictionary<Type, MemberInfo[]> Members = new Dictionary<Type, MemberInfo[]>();

        private static void Dump(StringBuilder to, object what, int depth)
        {
            if (what == null || depth > 7)
            {
                to.Append("null");
                return;
            }

            switch (what)
            {
                case string text:
                    World.Text(to, text);
                    return;
                case bool yes:
                    to.Append(yes ? "true" : "false");
                    return;
                case float f:
                    Number(to, f);
                    return;
                case double d:
                    Number(to, (float)d);
                    return;
                case Enum word:
                    World.Text(to, word.ToString());
                    return;
                case Vector3 v:
                    to.Append("{\"x\":");
                    Number(to, v.x);
                    to.Append(",\"y\":");
                    Number(to, v.y);
                    to.Append(",\"z\":");
                    Number(to, v.z);
                    to.Append('}');
                    return;
            }

            var type = what.GetType();
            if (type.IsPrimitive || what is decimal)
            {
                to.Append(Convert.ToString(what, System.Globalization.CultureInfo.InvariantCulture));
                return;
            }

            if (what is IDictionary map)
            {
                to.Append('{');
                var first = true;
                foreach (DictionaryEntry pair in map)
                {
                    if (!first)
                    {
                        to.Append(',');
                    }

                    first = false;
                    World.Text(to, Convert.ToString(pair.Key, System.Globalization.CultureInfo.InvariantCulture));
                    to.Append(':');
                    Dump(to, pair.Value, depth + 1);
                }

                to.Append('}');
                return;
            }

            if (what is IEnumerable list)
            {
                to.Append('[');
                var count = 0;
                foreach (var one in list)
                {
                    if (count >= 4000)
                    {
                        break;
                    }

                    if (count++ > 0)
                    {
                        to.Append(',');
                    }

                    Dump(to, one, depth + 1);
                }

                to.Append(']');
                return;
            }

            if (!Members.TryGetValue(type, out var members))
            {
                var found = new List<MemberInfo>();
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
                {
                    found.Add(field);
                }

                foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (property.CanRead && property.GetIndexParameters().Length == 0)
                    {
                        found.Add(property);
                    }
                }

                members = found.ToArray();
                Members[type] = members;
            }

            to.Append('{');
            var wrote = false;
            foreach (var member in members)
            {
                object value;
                try
                {
                    value = member is FieldInfo field ? field.GetValue(what) : ((PropertyInfo)member).GetValue(what, null);
                }
                catch (Exception)
                {
                    continue;
                }

                if (value == null)
                {
                    continue;
                }

                if (wrote)
                {
                    to.Append(',');
                }

                wrote = true;
                World.Text(to, member.Name);
                to.Append(':');
                Dump(to, value, depth + 1);
            }

            to.Append('}');
        }

        private static void Number(StringBuilder to, float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                to.Append("null");
                return;
            }

            World.Number(to, value);
        }
    }

    // Fika, when it's in the game, found by name: a player who is down (its revive system), who it says extracted,
    // and what the other players pick up (its copies of them tell that through a method of their own).
    internal static class FikaSide
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static bool _looked;
        private static Type _player;
        private static PropertyInfo _downed;
        private static PropertyInfo _manager;

        internal static void Look()
        {
            if (_looked)
            {
                return;
            }

            _looked = true;
            try
            {
                _player = Types.Find("Fika.Core.Main.Players.FikaPlayer");
                var downed = _player?.GetProperty("Downed", Any);
                _downed = downed != null && downed.PropertyType == typeof(bool) ? downed : null;
                var manager = Types.Find("Fika.Core.Networking.IFikaNetworkManager");
                _manager = manager != null ? typeof(Singleton<>).MakeGenericType(manager).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static) : null;
            }
            catch (Exception)
            {
                _downed = null;
            }

            try
            {
                var observed = Types.Find("Fika.Core.Main.Players.ObservedPlayer");
                var moved = observed?.GetMethod("OnItemAddedOrRemoved", Any | BindingFlags.DeclaredOnly);
                if (moved != null)
                {
                    new Harmony("com.fums.satellite.fika").Patch(moved, postfix: new HarmonyMethod(typeof(Pickups).GetMethod(nameof(Pickups.Moved), Any)));
                }
            }
            catch (Exception)
            {
                // the other players' pick-ups aren't told
            }
        }

        internal static bool Downed(Player player)
        {
            try
            {
                return _downed != null && _player.IsInstanceOfType(player) && _downed.GetValue(player, null) is bool down && down;
            }
            catch (Exception)
            {
                return false;
            }
        }

        internal static bool Extracted(Player player)
        {
            try
            {
                var handler = Hooks.Get(_manager?.GetValue(null, null), "CoopHandler");
                var id = Hooks.Get(player, "NetId");
                return id != null && Hooks.Get(handler, "ExtractedPlayers") is IList gone && gone.Contains(id);
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
