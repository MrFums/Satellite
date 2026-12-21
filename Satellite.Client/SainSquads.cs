using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Satellite.Client
{
    internal static class SainSquads
    {
        internal delegate string ReadRole(string id, out string contact, out string mate, out Vector3? destination);
        internal static ReadRole Read;
        internal static System.Func<string,string> ReadAssaultReason;
        private static readonly Dictionary<string, Role> Active = new Dictionary<string, Role>();
        internal static void Clear() => Active.Clear();

        internal readonly struct Role
        {
            internal readonly string Feature, State, Position;
            internal readonly string Mate, Contact, Action, Reason;
            internal readonly Vector3? Destination;
            internal Role(string action,string feature,string state,string position,string mate,string contact,Vector3? destination,string reason = null)
            {
                Reason=reason; Action=action; Feature=feature; State=state; Position=position; Mate=mate; Contact=contact; Destination=destination;
            }
            internal void Write(StringBuilder to, bool ended = false)
            {
                to.Append("{\"f\":"); World.Text(to, Feature);
                to.Append(",\"s\":"); World.Text(to, ended ? "ended" : State);
                if (!ended) to.Append(",\"a\":1");
                if (Position != null) { to.Append(",\"r\":"); World.Text(to, Position); }
                if (!ended && Reason != null) { to.Append(",\"why\":"); World.Text(to, Reason); }
                if (Mate != null) { to.Append(",\"m\":"); World.Text(to, Mate); }
                if (Contact != null) { to.Append(",\"c\":"); World.Text(to, Contact); }
                if (Destination is Vector3 v)
                {
                    to.Append(",\"g\":["); World.Number(to,v.x); to.Append(',');
                    World.Number(to,v.z); to.Append(','); World.Number(to,v.y); to.Append(']');
                }
                to.Append('}');
            }
        }

        internal static Role? Sample(string id, string name, bool ghost)
        {
            string contact=null, mate=null;
            Vector3? destination=null;
            var action = ghost || Read == null ? null : Read(id,out contact,out mate,out destination);
            var (feature,state,position) = action switch
            {
                "SAIN:Action:Crossfire:In position" => ("S01","holding","support"),
                "SAIN:Action:Crossfire:Moving" => ("S01","moving","support"),
                "SAIN:Action:Secondary entrance:Approaching" => ("S02","moving","flank"),
                "SAIN:Action:Secondary entrance:Watching" => ("S02","holding","flank"),
                "SAIN:Action:Secondary entrance:Entering" => ("S02","entering","flank"),
                "SAIN:Action:Squad maneuver:Moving" => ("S03","moving","flank"),
                "SAIN:Action:Squad maneuver:In position" => ("S03","holding","flank"),
                "SAIN:Action:Squad maneuver:Supporting" => ("S03","holding","support"),
                "SAIN:Action:Squad maneuver:Watching rear" => ("S03","holding","rear"),
                "SAIN:Action:Squad support:Covering teammate" => ("S04","holding","support"),
                "SAIN:Action:Squadmate down:Attacker identified" => ("S05","engaged","trade"),
                "SAIN:Action:Squadmate down:Watching the sector" => ("S05","holding","hold"),
                "SAIN:Action:Squad assault:Advancing" => ("S06","moving","assault"),
                "SAIN:Action:Squad rearguard:Holding position" => ("S06","holding","rear"),
                "SAIN:Action:Squad throw:Holding angle" => ("S10","holding","cover"),
                "SAIN:Action:Squad throw:Throwing" => ("S10","throwing","throw"),
                "SAIN:Action:Squad siege:Watching exit" => ("S11","holding","watch"),
                _ => ((string)null,null,null)
            };
            bool had = Active.TryGetValue(id,out var previous);
            if (had && (feature != previous.Feature || previous.Contact != contact))
            {
                Active.Remove(id);
                Events.Add("sain.squad",id,name,Time.realtimeSinceStartup,b => previous.Write(b,true));
                had=false;
            }
            if (feature == null) return null;
            var role = new Role(action,feature,state,position,mate,contact,destination,feature == "S06" ? ReadAssaultReason?.Invoke(id) : null);
            if (!had || previous.Action != action || previous.Reason != role.Reason || previous.Mate != mate || previous.Destination != destination)
            {
                Active[id] = role;
                Events.Add("sain.squad",id,name,Time.realtimeSinceStartup,b => role.Write(b));
            }
            return role;
        }
    }
}
