using BepInEx;
using UnityEngine;

namespace Satellite.Shared
{
    // The keys that open the map, from BepInEx's own reading of Unity's Input (SPT 5.0 reads Windows: Keys.Spt5.cs).
    internal static class Keys
    {
        internal static bool Down(KeyCode key)
        {
            return UnityInput.Current.GetKeyDown(key);
        }

        internal static bool Held(KeyCode key)
        {
            return UnityInput.Current.GetKey(key);
        }
    }
}
