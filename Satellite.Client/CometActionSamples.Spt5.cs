using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Satellite.Client
{
    // The normal recorder only needs the evidence that can change an action label. Full recording keeps the original.
    // This runs on CometLog's single send worker. Reset samples separate two actions at the same door or in the same fight.
    internal sealed class CometActionSamples
    {
        private readonly Dictionary<string, JsonObject> _last = new Dictionary<string, JsonObject>();
        private string _raid;

        internal static string Trace(string feature)
        {
            switch (feature)
            {
                case "M03": return "cornerPeek";
                case "M06": return "cornerPrefire";
                case "M11": return "retreatWeave";
                case "M12": return "tacticalJump";
                case "M14": return "coverFeint";
                case "D02": return "doorJumpPeek";
                case "D04": return "doorStepPeek";
                case "D05": return "doorFakeGrenade";
                case "D06": return "doorFakeMedical";
                case "D07": case "D08": return "doorRoomClear";
                default: return null;
            }
        }

        // COMET publishes minified JSON. Skip negative observations before parsing the accompanying settings.
        // When the previous sample was positive, read the next one so the replay also gets the end of that run.
        internal bool NeedsSample(string raid, string pid, string feature, string json)
        {
            if (_raid != raid) { _last.Clear(); _raid = raid; }
            if (_last.Count != 0 && _last.ContainsKey(pid + "|" + feature)) return true;
            string mark;
            switch (feature)
            {
                case "M03": mark = "\"openObserved\":true"; break;
                case "M11": mark = "\"moveRequested\":true"; break;
                case "M12": case "D02": mark = "\"takeoffObserved\":true"; break;
                case "M14": return json.Contains("\"animationObserved\":true") || json.Contains("\"exposedObserved\":true");
                case "D04": mark = "\"looking\":true"; break;
                case "D05": case "D06": mark = "\"handsObserved\":true"; break;
                case "D07": case "D08": mark = "\"thresholdCrossed\":true"; break;
                default: return true;
            }
            return json.IndexOf(mark, StringComparison.Ordinal) >= 0;
        }

        private static void Copy(JsonObject dest, JsonObject src, params string[] names)
        {
            foreach (var name in names)
            {
                // (a node has one parent: the copy is a clone of it)
                if (src[name] is JsonValue v && v.GetValueKind() != JsonValueKind.Null) dest[name] = v.DeepClone();
            }
        }

        // what Newtonsoft's (bool?), (int?), (double?) and (string) casts gave: null when it isn't there or isn't that
        private static bool? B(JsonNode n) => n is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? v.GetValue<bool>() : (bool?)null;
        private static double? D(JsonNode n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? v.GetValue<double>() : (double?)null;
        private static int? I(JsonNode n) => D(n) is double d ? (int)d : (int?)null;
        private static string S(JsonNode n) => n is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;

        // Only the direction of lateral travel matters. Keep speed and yaw noise out of the recording.
        private static int Turn(double angle) => Math.Abs(angle) >= 5 && Math.Abs(angle) <= 85 ? Math.Sign(angle) * 45 : 0;

        internal JsonObject Changed(string pid, string feature, string key, JsonObject data)
        {
            if (pid.Length == 0 || !(data[key] is JsonObject src)) return null;
            var s = new JsonObject();
            switch (feature)
            {
                case "M03":
                    if (B(src["openObserved"]) == true && I(src["peeks"]) > 0)
                        Copy(s, src, "episode", "peeks", "openObserved");
                    break;
                case "M06":
                    if (I(src["actualShots"]) > 0) Copy(s, src, "episode", "actualShots");
                    break;
                case "M11":
                    if (B(src["moveRequested"]) == true && S(src["state"]) == "evading" && D(src["speed"]) > 0)
                    {
                        var yaw = Turn(D(src["yaw"]) ?? 0);
                        if (yaw != 0 && Turn(D(src["observedYaw"]) ?? 0) == yaw)
                        {
                            Copy(s, src, "context", "state", "moveRequested");
                            s["yaw"] = yaw;
                            s["observedYaw"] = yaw;
                            s["speed"] = 1;
                        }
                    }
                    break;
                case "M12":
                    if (B(src["takeoffObserved"]) == true) Copy(s, src, "attempt", "sourceFeature", "takeoffObserved");
                    break;
                case "M14":
                    if (B(src["animationObserved"]) == true || B(src["exposedObserved"]) == true)
                        Copy(s, src, "episode", "animationObserved", "magazineAccepted", "movementObserved", "exposedObserved");
                    break;
                case "D02":
                    if (B(src["takeoffObserved"]) == true) Copy(s, src, "door", "target", "takeoffObserved");
                    break;
                case "D04":
                    if (B(src["arrived"]) == true && B(src["looking"]) == true) Copy(s, src, "door", "target", "peek", "arrived", "looking");
                    break;
                case "D05": case "D06":
                    if (S(src["state"]) == "completed" && B(src["handsObserved"]) == true)
                    {
                        Copy(s, src, "opportunity", "state", "handsObserved");
                        if (src["medical"] is JsonObject med)
                        {
                            var result = new JsonObject();
                            Copy(result, med, "consumptionObserved", "medicalHandoff");
                            s["medical"] = result;
                        }
                    }
                    break;
                case "D07": case "D08":
                    if (B(src["movementObserved"]) == true && B(src["thresholdCrossed"]) == true)
                        Copy(s, src, "door", "target", "movementObserved", "thresholdCrossed");
                    break;
            }

            var who = pid + "|" + feature;
            _last.TryGetValue(who, out var before);
            if (s.Count == 0)
            {
                if (before == null) return null;
                _last.Remove(who);
            }
            else
            {
                if (JsonNode.DeepEquals(before, s)) return null;
                _last[who] = s;
            }
            return new JsonObject { ["feature"] = feature, ["stage"] = "evaluated", [key] = s.DeepClone() };
        }
    }
}
