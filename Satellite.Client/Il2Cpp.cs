using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes;

namespace Satellite.Client
{
    // SPT 5.0 runs the game under IL2CPP, and some of its collections come as IL2CPP interfaces (a grid's Items). Their
    // enumerator is the game's own object, which only answers MoveNext as IL2CPP's non-generic IEnumerator: it's
    // asked as that, so C#'s foreach never calls an interface the wrapper may not have. (After Better Flea's.)
    internal static class Il2Cpp
    {
        internal static IEnumerable<T> Items<T>(Il2CppSystem.Collections.Generic.IEnumerable<T> source) where T : Il2CppObjectBase
        {
            if (source == null)
            {
                yield break;
            }

            var enumerator = source.GetEnumerator();
            var plain = enumerator.Cast<Il2CppSystem.Collections.IEnumerator>();
            while (plain.MoveNext())
            {
                yield return enumerator.Current;
            }
        }
    }
}
