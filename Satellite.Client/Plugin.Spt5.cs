using System;
using System.Collections;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnityEngine;

namespace Satellite.Client
{
    // SPT 5.0: the game is IL2CPP, so this is a BepInEx 6 plugin. It isn't a MonoBehaviour itself: its per-frame work
    // (4.1's Update) and its coroutines run on Runner, a MonoBehaviour of its own put into the game.
    [BepInPlugin(Guid, Name, Version)]
    // (it reads SPTushonka's connection to the server, so after it when both load)
    [BepInDependency("com.sptushonka.core", BepInDependency.DependencyFlags.SoftDependency)]
    // (and after SAIN when it's here: its squads' shared contacts and voice lines are looked in on as the plugin loads,
    // so SAIN has to be loaded by then)
    [BepInDependency("me.sol.sain", BepInDependency.DependencyFlags.SoftDependency)]
    public partial class Plugin : BasePlugin
    {
        internal static new ManualLogSource Log;

        // the MonoBehaviour the plugin's work runs on
        private Runner _runner;

        public override void Load()
        {
            Log = base.Log;
            Begin();
            // (BasePlugin.AddComponent puts the type into the game first, then adds it to an object of BepInEx's own
            // that's never unloaded)
            _runner = AddComponent<Runner>();
            _runner.Plugin = this;
            Log.LogInfo($"{Name} {Version} loaded.");
        }

        private static bool Installed(string guid)
        {
            return IL2CPPChainloader.Instance.Plugins.ContainsKey(guid);
        }

        // opened by Windows, as a link is: Unity's Application.OpenURL may not be there in the 5.0 game
        private static void OpenLink(string url)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true })?.Dispose();
        }

        // runs a coroutine on the plugin's MonoBehaviour (a C# iterator: the interop wraps it for the game)
        internal Coroutine StartCoroutine(IEnumerator work)
        {
            return _runner.StartCoroutine(work);
        }
    }

    // The plugin's MonoBehaviour, put into the game when the plugin loads (a BasePlugin has no Update of its own). Its
    // frames are the plugin's; its coroutines are the loot report's (see Things).
    internal sealed class Runner : MonoBehaviour
    {
        // (set right after it's added; a managed field, kept by the interop for as long as the object lives)
        internal Plugin Plugin;

        public Runner(IntPtr pointer) : base(pointer)
        {
        }

        private void Update()
        {
            Plugin?.Tick();
        }
    }
}
