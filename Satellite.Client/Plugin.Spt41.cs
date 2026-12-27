using BepInEx;
using BepInEx.Logging;
using UnityEngine;

namespace Satellite.Client
{
    // SPT 4.1: a BepInEx 5 plugin, itself the MonoBehaviour its work runs on.
    [BepInPlugin(Guid, Name, Version)]
    public partial class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            Begin();
        }

        private void Update()
        {
            Tick();
        }

        private static bool Installed(string guid)
        {
            return BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey(guid);
        }

        private static void OpenLink(string url)
        {
            Application.OpenURL(url);
        }
    }
}
