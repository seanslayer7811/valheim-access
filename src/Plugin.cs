using System.IO;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace ValheimAccess
{
    [BepInPlugin(Guid, "Valheim Access", Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "valheimaccess.screenreader";
        public const string Version = "0.2.0";

        private void Awake()
        {
            Log.Bep = Logger;
            Log.Init();
            Log.Write("Valheim Access " + Version + " starting, game " + Application.version);
            Speech.Init(Path.GetDirectoryName(Info.Location));
            ControllerFix.Init(Config);
            // One class at a time, so a hook the game no longer matches doesn't stop the others.
            var harmony = new Harmony(Guid);
            foreach (var type in typeof(Plugin).Assembly.GetTypes())
            {
                if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0) continue;
                try { harmony.CreateClassProcessor(type).Patch(); }
                catch (System.Exception e) { Log.Write("ERROR patching " + type.Name + ": " + e.Message); }
            }

            var go = new GameObject("ValheimAccess");
            DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<MenuReader>();
            Speech.Say("Valheim Access loaded");
        }
    }
}
