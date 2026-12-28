using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;

namespace Satellite.Client
{
    // Padlocks shot off doors and crates: the game has them since 1.3, so SPT 5.0 only.
    internal static partial class Recorded
    {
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
                // (kept before it's filled: if the look fails, it isn't tried again on every hit)
                _padlockHolds = new Dictionary<IntPtr, WorldInteractiveObject>();
                FindPadlocks(_padlockHolds);
            }

            return _padlockHolds.TryGetValue(trigger.Pointer, out var held) ? held : null;
        }

        // Every padlock and what it holds shut, from the game's own list of what has a trigger on it. (Never a search of
        // the scene: this runs as the first grenade of a raid goes off, and that froze the game for up to 0.3 s.)
        private static void FindPadlocks(Dictionary<IntPtr, WorldInteractiveObject> found)
        {
            var openers = new Dictionary<string, WorldInteractiveObject>();
            var locks = new List<EFT.GameTriggers.TriggerBallistic>();
            Dictionary<string, WorldInteractiveObject> byId = null;
            foreach (var scene in LocationScene.LoadedScenes)
            {
                var all = scene != null ? scene.TriggerEntities : null;
                if (all == null)
                {
                    continue;
                }

                foreach (var thing in all)
                {
                    if (thing == null)
                    {
                        continue;
                    }

                    locks.AddRange(thing.GetComponents<EFT.GameTriggers.TriggerBallistic>());
                    foreach (var opener in thing.GetComponents<EFT.GameTriggers.HandlerInteractable>())
                    {
                        var id = opener._triggerId;
                        if (string.IsNullOrEmpty(id) || openers.ContainsKey(id))
                        {
                            continue;
                        }

                        var holds = opener._interactable;
                        if (holds == null && !string.IsNullOrEmpty(opener._interactableId))
                        {
                            byId ??= InteractivesById();
                            byId.TryGetValue(opener._interactableId, out holds);
                        }

                        if (holds != null)
                        {
                            openers[id] = holds;
                        }
                    }
                }
            }

            foreach (var one in locks)
            {
                var id = one._triggerId;
                if (!string.IsNullOrEmpty(id) && openers.TryGetValue(id, out var holds))
                {
                    found[one.Pointer] = holds;
                }
            }
        }

        private static Dictionary<string, WorldInteractiveObject> InteractivesById()
        {
            var byId = new Dictionary<string, WorldInteractiveObject>();
            foreach (var one in LocationScene.GetAllObjects<WorldInteractiveObject>(true))
            {
                if (one != null && !string.IsNullOrEmpty(one.Id))
                {
                    byId[one.Id] = one;
                }
            }

            return byId;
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
    }
}
