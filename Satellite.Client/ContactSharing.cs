using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Satellite.Client
{
    // A bot told by its squad where an enemy is. Looked at where SAIN puts it in the mate's memory: those two methods take
    // the same in SAIN 4.5 and 5.0, seen and heard both go through them, and what SAIN calls before and after them changes.
    internal static class ContactSharing
    {
        private static readonly Dictionary<(string from, string to, string target, bool seen), float> LastReceipt =
            new Dictionary<(string, string, string, bool), float>();

        internal static void Forget() => LastReceipt.Clear();

        internal static void Hook()
        {
            var places = Types.Find("SAIN.SAINComponent.Classes.EnemyClasses.EnemyKnownPlaces");
            if (places == null) return;
            try
            {
                var place = Types.Find("SAIN.SAINComponent.Classes.EnemyClasses.EnemyPlace");
                var seen = AccessTools.Method(places, "UpdateSquadSeenPlace", new[] { place, typeof(float) });
                var heard = AccessTools.Method(places, "UpdateSquadHeardPlace", new[] { place, typeof(float) });
                if (seen == null || heard == null) throw new MissingMethodException("SAIN contact reporting");
                Hooks.Plan(seen, postfix: new HarmonyMethod(typeof(ContactSharing), nameof(Seen)), what: "Squad contact sharing");
                Hooks.Plan(heard, postfix: new HarmonyMethod(typeof(ContactSharing), nameof(Heard)), what: "Squad contact sharing");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Squad contact sharing is unavailable: {e.Message}"); }
        }

        private static void Seen(object __instance, object __0, float __1, bool __runOriginal) => Told(__instance, __0, __1, __runOriginal, true);

        private static void Heard(object __instance, object __0, float __1, bool __runOriginal) => Told(__instance, __0, __1, __runOriginal, false);

        private static void Told(object places, object told, float time, bool ran, bool seen)
        {
            if (!ran || told == null || !World.Watched || World.BrainsOff || Events.Raid.Length == 0) return;
            // (a bot that sees the enemy itself takes no notice of what it's told)
            var kept = Hooks.Get(places, seen ? "LastSquadSeenPlace" : "LastSquadHeardPlace");
            if (kept == null || !ReferenceEquals(kept, Hooks.Get(places, "LastKnownPlace"))
                || !(Hooks.Get(places, "TimeLastKnownUpdated") is float at) || at != time) return;
            var enemy = Hooks.Get(places, "Enemy");
            var target = Hooks.Text(enemy, "EnemyProfileId");
            var from = Hooks.Text(Hooks.Get(told, "PlaceData"), "OwnerID");
            var to = Hooks.Text(Hooks.Get(enemy, "Bot"), "ProfileId");
            if (target.Length == 0 || from.Length == 0 || to.Length == 0 || from == to) return;

            var key = (from, to, target, seen);
            var now = Time.realtimeSinceStartup;
            var ongoing = LastReceipt.TryGetValue(key, out var last) && now - last < 4f;
            LastReceipt[key] = now;
            if (!ongoing) Write(from, to, target, seen, now);
        }

        private static void Write(string from, string to, string target, bool seen, float now)
        {
            Events.Add("bot.share", from, null, now, json =>
            {
                json.Append("{\"to\":");
                World.Text(json, to);
                json.Append(",\"target\":");
                World.Text(json, target);
                json.Append(seen ? ",\"seen\":true}" : ",\"seen\":false}");
            });
        }
    }
}
