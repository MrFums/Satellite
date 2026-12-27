using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using UnityEngine;

namespace Satellite.Client
{
    // What a bot is like and what it's up to, asked of the mods that decide it: SAIN (its personality), ORBIT (whether
    // it's parked as a "ghost" far from every player, and what it's heading for) and the game's own brain (the layer
    // deciding for it right now, which BigBrain lets SAIN and ORBIT add theirs to). COMET's part (the move it has the bot
    // making in a fight), where it's a mod of its own, is in Brains.Comet.cs. None of the mods is needed: each is found by name once, and what isn't there is left out.
    internal static partial class Brains
    {
        private static bool _looked;
        private static MethodInfo _personality;
#if SAIN_TACTICS
        // a SAIN with the tactics in it: the action it has the bot doing, and how it takes a door
        private static Func<string, string> _activeDoor, _activeAction;
#endif
        private static MethodInfo _dormant;
        private static MethodInfo _objective;
        private static FieldInfo _category;
        private static FieldInfo _status;
        // why ORBIT has the bot (or its squad) leaving the raid: "loot ≥ 400k₽", "raid time low (300s left)" (a newer ORBIT)
        private static FieldInfo _extractReason;
        // where ORBIT has the bot heading
        private static FieldInfo _headingX;
        private static FieldInfo _headingY;
        private static FieldInfo _headingZ;
        // Pit FireTeam: whether a bot is one of the player's own team
        private static Func<string, bool> _teammate;
        // the same three, to call without the wrapping a call by name needs (it's asked of every bot, every second)
        private static Func<BotOwner, string> _personalityOf;
        private static Func<string, bool> _dormantIs;
        private static Func<string, object> _objectiveOf;
        private static string[] _mods = new string[0];

        private static T Direct<T>(MethodInfo method) where T : class
        {
            try
            {
                return method != null ? Delegate.CreateDelegate(typeof(T), method, false) as T : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static void Look()
        {
            if (_looked)
            {
                return;
            }

            _looked = true;
            try
            {
                foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var name = assembly.GetName().Name;
                    if (string.Equals(name, "SAIN", StringComparison.OrdinalIgnoreCase))
                    {
                        var external = assembly.GetType("SAIN.Interop.SAINExternal");
                        _personality = external
                            ?.GetMethod("GetPersonality", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(BotOwner) }, null);
#if SAIN_TACTICS
                        _activeDoor = Direct<Func<string, string>>(Said(external, "GetActiveDoorTactic"));
                        SainSquads.ReadAssaultReason = Direct<Func<string, string>>(Said(external, "GetActiveAssaultReason"));
                        SainSquads.Read = Direct<SainSquads.ReadRole>(external?.GetMethod("GetActiveSquadRole", BindingFlags.Public | BindingFlags.Static));
                        _activeAction = Direct<Func<string, string>>(Said(external, "GetActiveTacticalAction"));
#endif
                    }
                    else if (string.Equals(name, "ORBIT", StringComparison.OrdinalIgnoreCase))
                    {
                        var telemetry = assembly.GetType("Orbit.Api.OrbitTelemetry");
                        _dormant = telemetry?.GetMethod("IsBotDormant", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
                        _objective = telemetry?.GetMethod("GetBotObjective", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
                        var objective = assembly.GetType("Orbit.Api.OrbitBotObjective");
                        _category = objective?.GetField("Category");
                        _status = objective?.GetField("Status");
                        _extractReason = objective?.GetField("ExtractReason");
                        _headingX = objective?.GetField("ObjectiveX");
                        _headingY = objective?.GetField("ObjectiveY");
                        _headingZ = objective?.GetField("ObjectiveZ");
                    }
                    else if (string.Equals(name, "pitFireTeam", StringComparison.OrdinalIgnoreCase))
                    {
                        _teammate = Direct<Func<string, bool>>(assembly.GetType("pitTeam.Modules.BossPlayers")
                            ?.GetMethod("IsFollowerProfileId", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null));
                    }
#if COMET
                    else if (string.Equals(name, "COMET", StringComparison.OrdinalIgnoreCase))
                    {
                        LookAtComet(assembly);
                    }
#endif
                }
            }
            catch (Exception)
            {
                // neither, then
            }

            _personalityOf = Direct<Func<BotOwner, string>>(_personality);
            _dormantIs = Direct<Func<string, bool>>(_dormant);
            _objectiveOf = Direct<Func<string, object>>(_objective);
            var mods = new System.Collections.Generic.List<string>();
            if (_personality != null)
            {
                mods.Add("SAIN");
            }

            if (_dormant != null)
            {
                mods.Add("ORBIT");
            }

#if COMET
            if (_tactic != null)
            {
                mods.Add("COMET");
            }
#endif

            if (Objectives.Questing)
            {
                mods.Add("QuestingBots");
            }

            if (Objectives.Phobos)
            {
                mods.Add("Phobos");
            }

            _mods = mods.ToArray();
            Plugin.Log.LogInfo("Bot details: SAIN " + (_personality != null ? "found" : "not found")
                + ", ORBIT " + (_dormant != null ? "found" : "not found")
#if COMET
                + CometFound()
#endif
                );
        }

        private static MethodInfo Said(Type decisions, string name)
        {
            return decisions?.GetMethod(name, BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(string) }, null);
        }

        // the mods found here that say something about a bot ("SAIN", "ORBIT", "COMET"): the page names only these
        internal static string[] Mods()
        {
            Look();
            return _mods;
        }

        internal static string Personality(BotOwner bot)
        {
            Look();
            if (_personality == null || bot == null)
            {
                return null;
            }

            try
            {
                var said = _personalityOf != null ? _personalityOf(bot) : _personality.Invoke(null, new object[] { bot }) as string;
                return string.IsNullOrEmpty(said) ? null : said;
            }
            catch (Exception)
            {
                return null;
            }
        }

        // parked by ORBIT: far from every player, its body and brain switched off, moved along its way as a "ghost"
        internal static bool Ghost(string profileId)
        {
            Look();
            if (_dormant == null || string.IsNullOrEmpty(profileId))
            {
                return false;
            }

            try
            {
                return _dormantIs != null ? _dormantIs(profileId) : (bool)_dormant.Invoke(null, new object[] { profileId });
            }
            catch (Exception)
            {
                return false;
            }
        }

        // what ORBIT has it heading for ("Loot", "AirdropLoot", a rush plan's step), and how far along it is
        // why ORBIT has it leaving the raid, when it does: "" or null otherwise (and with an ORBIT that doesn't say)
        internal static string Leaving(string profileId)
        {
            Look();
            if (_objective == null || _extractReason == null || string.IsNullOrEmpty(profileId))
            {
                return null;
            }

            try
            {
                var objective = _objectiveOf != null ? _objectiveOf(profileId) : _objective.Invoke(null, new object[] { profileId });
                return objective != null ? _extractReason.GetValue(objective) as string : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        internal static string Objective(string profileId)
        {
            Look();
            if (_objective == null || _category == null || string.IsNullOrEmpty(profileId))
            {
                return null;
            }

            try
            {
                var objective = _objectiveOf != null ? _objectiveOf(profileId) : _objective.Invoke(null, new object[] { profileId });
                if (objective == null)
                {
                    return null;
                }

                var category = _category.GetValue(objective) as string;
                var status = _status != null ? _status.GetValue(objective) as string : null;
                if (string.IsNullOrEmpty(category))
                {
                    return null;
                }

                return string.IsNullOrEmpty(status) ? category : category + " (" + status + ")";
            }
            catch (Exception)
            {
                return null;
            }
        }

        // where ORBIT has the bot heading (the place its objective is at): false when it has none, or without ORBIT
        internal static bool Heading(string profileId, out float x, out float y, out float z)
        {
            x = y = z = 0f;
            Look();
            if (_objective == null || _headingX == null || _headingY == null || _headingZ == null || string.IsNullOrEmpty(profileId))
            {
                return false;
            }

            try
            {
                var objective = _objectiveOf != null ? _objectiveOf(profileId) : _objective.Invoke(null, new object[] { profileId });
                if (objective == null)
                {
                    return false;
                }

                x = Convert.ToSingle(_headingX.GetValue(objective));
                y = Convert.ToSingle(_headingY.GetValue(objective));
                z = Convert.ToSingle(_headingZ.GetValue(objective));
                return (x != 0f || y != 0f || z != 0f) && !float.IsNaN(x) && !float.IsNaN(y) && !float.IsNaN(z);
            }
            catch (Exception)
            {
                return false;
            }
        }

        // one of the player's own team of bots (Pit FireTeam): always false without that mod
        internal static bool Teammate(string profileId)
        {
            Look();
            if (_teammate == null || string.IsNullOrEmpty(profileId))
            {
                return false;
            }

            try
            {
                return _teammate(profileId);
            }
            catch (Exception)
            {
                return false;
            }
        }

        // What the bot has decided to do this moment, finer than its layer: SAIN's own decision when SAIN has one
        // ("SAIN:Search", "SAIN:ThrowGrenade", "SAIN:FirstAid"), else the game's ("simplePatrol", "heal",
        // "throwGrenadeFromPlace"). A raid's behaviour chart is drawn from these.
        private static bool _sainLooked;
        private static Type _sainBot;
        private static readonly Dictionary<string, Component> SainBots = new Dictionary<string, Component>();
        private static readonly string[] SainDecisions = { "CurrentSelfDecision", "CurrentCombatDecision", "CurrentSquadDecision" };

        internal static void ForgetDecisions()
        {
            SainBots.Clear();
        }

#if SAIN_TACTICS
        // first aid, surgery or a stim it is using on itself now, whatever else it is up to (null: none)
        internal static string CurrentTreatment(BotOwner bot)
        {
            var meds = bot?.Medecine;
            if (meds?.SurgicalKit?.Using == true) return "PerformingSurgery";
            if (meds?.FirstAid?.Using == true) return "UsingFirstAid";
            if (meds?.Stimulators?.Using == true) return "UsingStim";
            return null;
        }
#endif

        internal static string Decision(Player player, BotOwner bot)
        {
            Look();
#if SAIN_TACTICS
            return SampleDecision(player, bot, (_activeAction != null || _activeDoor != null) ? Layer(bot) : null,
                (_activeAction != null || _activeDoor != null) && player != null && Ghost(player.ProfileId));
#else
            return SampleDecision(player, bot, null, false);
#endif
        }

        internal static string SampleDecision(Player player, BotOwner bot, string layer, bool ghost)
        {
            try
            {
                if (!_sainLooked)
                {
                    _sainLooked = true;
                    _sainBot = Types.Find("SAIN.Components.BotComponent");
                }

                if (_sainBot != null && player != null && !string.IsNullOrEmpty(player.ProfileId))
                {
#if SAIN_TACTICS
                    if (_activeAction != null && !ghost &&
                        (layer == "Recover magazine" || layer?.StartsWith("SAIN", StringComparison.OrdinalIgnoreCase) == true))
                    {
                        try
                        {
                            var action = _activeAction(player.ProfileId);
                            if (action != null && (action.StartsWith("SAIN:Action:", StringComparison.Ordinal) ||
                                action.StartsWith("SAIN:Door:", StringComparison.Ordinal))) return action;
                        }
                        catch (Exception) { /* Continue with the ordinary decision when the optional reader fails. */ }
                    }
#endif

                    if (!SainBots.TryGetValue(player.ProfileId, out var sain) || sain == null)
                    {
                        sain = player.gameObject.GetComponent(_sainBot);
                        SainBots[player.ProfileId] = sain;
                    }

                    var decision = sain != null ? Hooks.Get(sain, "Decision") : null;
                    if (decision != null)
                    {
                        foreach (var name in SainDecisions)
                        {
                            var said = Convert.ToString(Hooks.Get(decision, name));
                            if (!string.IsNullOrEmpty(said) && said != "None" && said != "0")
                            {
#if SAIN_TACTICS
                                // Personal actions were checked first. SAIN can own a door crossing during a
                                // normal movement decision as well as a DoorTactic action.
                                if (name == "CurrentCombatDecision" && said != "Peace" && _activeAction == null && _activeDoor != null &&
                                    !ghost && layer != null && layer.StartsWith("SAIN", StringComparison.OrdinalIgnoreCase))
                                {
                                    try
                                    {
                                        var door = _activeDoor(player.ProfileId);
                                        if (door != null && door.StartsWith("SAIN:Door:", StringComparison.Ordinal))
                                            return door;
                                    }
                                    catch (Exception) { /* An optional provider must not hide the ordinary decision. */ }
                                }
#endif
                                return "SAIN:" + said;
                            }
                        }
                    }
                }

#if SPT5
                // (an IL2CPP Nullable, which is always there: whether it holds a decision is HasValue)
                var last = bot != null && bot.Brain != null ? bot.Brain.LastDecision : null;
                return last != null && last.HasValue ? last.Value.ToString() : null;
#else
                var last = bot != null && bot.Brain != null ? Hooks.Get(bot.Brain, "LastDecision") : null;
                return last != null ? last.ToString() : null;
#endif
            }
            catch (Exception)
            {
                return null;
            }
        }

        // the brain layer deciding for the bot now: "SAIN : Combat Layer", "OrbitBrainLayer", or one of the game's own
        internal static string Layer(BotOwner bot)
        {
            try
            {
                return bot != null && bot.Brain != null ? bot.Brain.ActiveLayerName() : null;
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
