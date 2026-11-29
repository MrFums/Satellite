using System;
using System.Globalization;
using System.Text;

namespace Satellite.Shared
{
    // JSON written by hand into a StringBuilder: the reports are made several times a second, so no objects in between.
    // Shared by the web map plugin and the map scanner (each compiles this file in).
    internal static class Json
    {
        internal static void Number(StringBuilder to, float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
            {
                to.Append('0');
                return;
            }

            to.Append(Math.Round(value, 2).ToString(CultureInfo.InvariantCulture));
        }

        // a JSON string, quotes and all (SPT 5.0: written here, since the game's Newtonsoft is IL2CPP code now)
        internal static void Text(StringBuilder to, string value)
        {
            to.Append('"');
            if (value != null)
            {
                foreach (var c in value)
                {
                    switch (c)
                    {
                        case '"': to.Append('\\').Append('"'); break;
                        case '\\': to.Append('\\').Append('\\'); break;
                        case '\n': to.Append('\\').Append('n'); break;
                        case '\r': to.Append('\\').Append('r'); break;
                        case '\t': to.Append('\\').Append('t'); break;
                        case '\b': to.Append('\\').Append('b'); break;
                        case '\f': to.Append('\\').Append('f'); break;
                        default:
                            // (and the two line separators JavaScript won't take in a string)
                            if (c < ' ' || c == (char)0x2028 || c == (char)0x2029)
                            {
                                const string hex = "0123456789abcdef";
                                to.Append('\\').Append('u').Append(hex[(c >> 12) & 15]).Append(hex[(c >> 8) & 15]).Append(hex[(c >> 4) & 15]).Append(hex[c & 15]);
                            }
                            else
                            {
                                to.Append(c);
                            }

                            break;
                    }
                }
            }

            to.Append('"');
        }

        // the same, as a string of its own
        internal static string Quote(string value)
        {
            var to = new StringBuilder((value?.Length ?? 0) + 8);
            Text(to, value);
            return to.ToString();
        }
    }
}
