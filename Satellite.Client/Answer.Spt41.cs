using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Satellite.Client
{
    // What the server answers a report with, a small JSON object: read with the game's Newtonsoft, as SPT 4.1's plugins
    // have no System.Text.Json (SPT 5.0: Answer.Spt5.cs, which reads it the same).
    internal sealed class Answer : IDisposable
    {
        private readonly JObject _read;

        internal Answer(string json)
        {
            _read = JObject.Parse(json);
        }

        public void Dispose()
        {
        }

        // a whole number (0: not there)
        internal int Whole(string name)
        {
            return _read.Value<int?>(name) ?? 0;
        }

        // a text (null: not there)
        internal string Text(string name)
        {
            return _read.Value<string>(name);
        }

        // a list of words (null: not there)
        internal HashSet<string> Words(string name)
        {
            if (!(_read[name] is JArray list))
            {
                return null;
            }

            var words = new HashSet<string>();
            foreach (var word in list)
            {
                words.Add(word.ToString());
            }

            return words;
        }
    }
}
