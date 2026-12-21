using System;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;

namespace Satellite.Client
{
    internal static class SainReplay
    {
        private static readonly Action<string, string, string, string, string, float> Listener = OnAction;
        private static EventInfo source, magazines;
        private static readonly Action<string,string,string,string,bool,float,float,float,float> MagazineListener = OnMagazine;
        private static readonly Dictionary<string,(string owner, Vector3 at)> Dropped = new Dictionary<string,(string,Vector3)>();
        private static readonly Dictionary<(string Id, string Action), string> Outstanding = new Dictionary<(string, string), string>();
        internal static bool Connected => source != null;

        internal static void Start()
        {
            if (Connected) return;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
                if (assembly.GetName().Name == "SAIN")
                {
                    Attach(assembly.GetType("SAIN.Interop.SAINExternal"));
                    return;
                }
        }

        internal static void Attach(Type api)
        {
            if (Connected) return;
            var feed = api?.GetEvent("TacticalReplayEvent", BindingFlags.Public | BindingFlags.Static);
            if (feed?.EventHandlerType != Listener.GetType()) return;
            feed.AddEventHandler(null, Listener);
            source = feed;
            var mag = api.GetEvent("TacticalMagazineEvent", BindingFlags.Public | BindingFlags.Static);
            if (mag?.EventHandlerType == MagazineListener.GetType())
            {
                mag.AddEventHandler(null, MagazineListener);
                magazines = mag;
            }
        }

        internal static void Stop()
        {
            source?.RemoveEventHandler(null, Listener);
            source = null;
            magazines?.RemoveEventHandler(null, MagazineListener);
            magazines = null;
            Dropped.Clear();
            // A world may disappear before SAIN disposes its final bots.
            if (!World.BrainsOff)
                foreach (var active in Outstanding)
                    Write(active.Key.Id, active.Value, "end", active.Key.Action, null, Time.realtimeSinceStartup);
            Outstanding.Clear();
        }

        private static void OnAction(string id, string name, string kind, string action, string detail, float time)
        {
            if (World.BrainsOff || string.IsNullOrEmpty(id) || string.IsNullOrEmpty(action)) return;
            if (kind == "magazine" && magazines != null) return;
            if (kind == "start")
            {
                if (Outstanding.ContainsKey((id,action))) return;
                Outstanding.Add((id,action),name);
            }
            else if (kind == "end" && !Outstanding.Remove((id,action))) return;
            Write(id,name,kind,action,detail,time);
        }

        internal static bool TrackingMagazines => Dropped.Count != 0;

        internal static void InventoryAdded(string actor, string name, string item, float time)
        {
            if (World.BrainsOff || !Dropped.TryGetValue(item, out var previous) || actor == previous.owner) return;
            Dropped.Remove(item);
            WriteMagazine(actor,name,item,"completed",previous.at,time);
        }

        private static void OnMagazine(string id, string name, string item, string stage,
            bool hasPosition, float x, float y, float z, float time)
        {
            if (World.BrainsOff || string.IsNullOrEmpty(id) || string.IsNullOrEmpty(item)) return;
            var position = new Vector3(x,y,z);
            if (stage == "queued")
            {
                if (!hasPosition || Dropped.ContainsKey(item)) return;
                Dropped.Add(item,(id,position));
            }
            else
            {
                if (!Dropped.TryGetValue(item, out var previous) || id != previous.owner) return;
                if (stage != "completed" && stage != "failed" && stage != "unavailable") return;
                if (!hasPosition) position = previous.at;
                if (stage == "failed") Dropped[item] = (id,position);
                else Dropped.Remove(item);
            }
            WriteMagazine(id,name,item,stage,position,time);
        }

        private static void WriteMagazine(string id, string name, string item, string stage, Vector3 position, float time)
        {
            string action = stage == "completed" ? "RecoveredMagazine" : "DroppedMagazine";
            Events.Add("sain.mag",id,name,time,to =>
            {
                to.Append("{\"action\":");
                World.Text(to,action);
                to.Append(",\"id\":");
                World.Text(to,item);
                to.Append(",\"st\":");
                World.Text(to,stage);
                World.Spot(to,"at",position);
                to.Append('}');
            });
        }

        private static void Write(string id, string name, string kind, string action, string detail, float time)
        {
            string channel;
            switch (kind)
            {
                case "gesture": channel = "sain.gesture"; break;
                case "decision": channel = "sain.decision"; break;
                case "start": case "end": channel = "sain.activity"; break;
                case "magazine": channel = "sain.mag"; break;
                default: return;
            }
            Events.Add(channel, id, name, time, to =>
            {
                to.Append("{\"action\":");
                World.Text(to, action);
                if (kind == "start" || kind == "end")
                    to.Append(kind == "start" ? ",\"active\":true" : ",\"active\":false");
                if (kind == "magazine")
                {
                    to.Append(action == "DroppedMagazine" ? ",\"st\":\"queued\",\"id\":" : ",\"st\":\"completed\",\"id\":");
                    World.Text(to, detail);
                }
                else if (kind == "decision" && detail != null)
                {
                    var fields = detail.Split('|');
                    if (fields.Length == 3)
                    {
                        to.Append(",\"contact\":");
                        World.Text(to, fields[0]);
                        to.Append(",\"score\":");
                        World.Text(to, fields[1]);
                        to.Append(",\"result\":");
                        World.Text(to, fields[2]);
                    }
                }
                else if (!string.IsNullOrEmpty(detail))
                {
                    to.Append(",\"reason\":");
                    World.Text(to, detail);
                }
                to.Append('}');
            });
        }
    }
}
