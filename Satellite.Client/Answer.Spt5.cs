using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Satellite.Client
{
    // What the server answers a report with, a small JSON object: read with .NET's own reader, as the 5.0 game's
    // Newtonsoft is IL2CPP code (SPT 4.1: Answer.Spt41.cs, which reads it the same).
    internal sealed class Answer : IDisposable
    {
        private readonly JsonDocument _read;

        internal Answer(string json)
        {
            _read = JsonDocument.Parse(json);
        }

        public void Dispose()
        {
            _read.Dispose();
        }

        // a whole number (0: not there, or not a number)
        internal int Whole(string name)
        {
            return _read.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var n) ? n : 0;
        }

        // a text (null: not there)
        internal string Text(string name)
        {
            return _read.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }

        // a list of words (null: not there)
        internal HashSet<string> Words(string name)
        {
            if (!_read.RootElement.TryGetProperty(name, out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var words = new HashSet<string>();
            foreach (var word in list.EnumerateArray())
            {
                words.Add(word.ValueKind == JsonValueKind.String ? word.GetString() : word.GetRawText());
            }

            return words;
        }
    }
}
