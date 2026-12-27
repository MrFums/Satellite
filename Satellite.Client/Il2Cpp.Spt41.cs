using System.Collections.Generic;

namespace Satellite.Client
{
    // SPT 4.1's game is ordinary .NET: its collections are read as they are (see Il2Cpp.Spt5.cs).
    internal static class Il2Cpp
    {
        internal static IEnumerable<T> Items<T>(IEnumerable<T> source)
        {
            return source;
        }
    }
}
