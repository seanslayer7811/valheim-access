using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

namespace ValheimAccess
{
    /// <summary>
    /// Fixes for a controller stick that doesn't spring back to the centre: the character walks on
    /// after the stick is let go, and the menu selection keeps moving.
    ///
    /// The raw readings of every controller are watched. A stick counts as stuck when
    ///   - it drops sharply (a release) and then stops partway and stays there, or
    ///   - it sits frozen at the same partial position for a second.
    /// While stuck, the game reads it as centred (walking, camera) and menu navigation ignores it,
    /// until the stick moves away from where it stuck. The controller's own state is not touched.
    /// </summary>
    internal static class ControllerFix
    {
        public static ConfigEntry<float> Deadzone;
        public static ConfigEntry<bool> UnstickEnabled;

        private static float nextReport;
        private static string lastDevices = "";
        private static readonly System.Reflection.FieldInfo AutoRunField = AccessTools.Field(typeof(Player), "m_autoRun");
        private static bool lastAutoRun;

        public static void Init(ConfigFile config)
        {
            UnstickEnabled = config.Bind("Controller", "IgnoreStuckStick", true,
                "Treat a stick that stops partway after you let go (or sits frozen) as released. Stops the character walking on when a stick doesn't spring back to the centre.");
            Deadzone = config.Bind("Controller", "ExtraStickDeadzone", 0.15f,
                "Extra dead zone (0 to 0.9) on top of the game's own 20 percent: how much of a stick's travel is ignored. Raise it if your character keeps moving after you let go of the stick; 0 turns it off.");
        }

        public static Vector2 Apply(Vector2 v)
        {
            float dz = Deadzone != null ? Mathf.Clamp(Deadzone.Value, 0f, 0.9f) : 0f;
            if (dz <= 0f) return v;
            float m = v.magnitude;
            if (m < dz) return Vector2.zero;
            // Rescale so the stick still reaches full speed and starts smoothly past the dead zone.
            return v / m * Mathf.Min(1f, (m - dz) / (1f - dz));
        }

        // ------------------------------------------------------------ stuck stick detection

        /// <summary>
        /// A worn stick comes back to the same spot off-centre every time it is let go. Once the mod
        /// has seen it rest there, that spot is the stick's resting point: any reading near it counts
        /// as centred, at once, every time. Real pushes (fully forward, back, to a side) are far from
        /// it and work as before.
        /// </summary>
        private class Watch
        {
            public string name;
            public Vector2 anchor;          // where the stick has been sitting
            public float anchorSince;
            public float peak;              // largest push in the last moment
            public float peakTime;
            public bool releasing;          // dropping back after a push
            public bool hasRest;            // learned resting point
            public Vector2 rest;
            public Vector2 current;
            public float centreSince = -1;
        }

        private const float RestRadius = 0.18f;
        // A worn stick creeps slowly after it is let go (0.1 to 0.5 over a minute); the resting point
        // follows at up to this speed. A real push is many times faster and gets away from it.
        private const float CreepSpeed = 0.12f;

        private static readonly Dictionary<StickControl, Watch> watches = new Dictionary<StickControl, Watch>();

        private static void Update(StickControl stick)
        {
            if (!watches.TryGetValue(stick, out var w))
                watches[stick] = w = new Watch { name = stick.device.displayName + " " + stick.name };
            float now = Time.unscaledTime;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            Vector2 v = stick.ReadUnprocessedValue();
            w.current = v;
            float m = v.magnitude;
            if (m >= w.peak || now - w.peakTime > 0.4f) { w.peak = m; w.peakTime = now; }

            // At the true centre for a while: the stick is fine (again); forget the old spot.
            if (m < 0.1f)
            {
                if (w.centreSince < 0) w.centreSince = now;
                if (w.hasRest && now - w.centreSince > 2f)
                {
                    w.hasRest = false;
                    Log.Write("STICK " + w.name + " rests at the centre again");
                }
                w.releasing = false;
                w.anchor = v;
                w.anchorSince = now;
                return;
            }
            w.centreSince = -1;

            // Let go: a quick drop from a push to partway. Centred from this moment on, wherever
            // the stick ends up, so the character stops at once instead of after it settles.
            if (w.peak - m > 0.25f && m < 0.8f)
            {
                if (!w.releasing) Log.Write("STICK " + w.name + " let go, dropping back at " + Fmt(v) + ": treated as centred");
                w.releasing = true;
                w.hasRest = true;
                w.rest = v;
                w.anchor = v;
                w.anchorSince = now;
                return;
            }
            if (w.releasing)
            {
                w.releasing = false;
                Log.Write("STICK " + w.name + " settled at " + Fmt(w.rest));
            }

            // Creeping slowly while it rests: the resting point goes with it.
            if (w.hasRest && (v - w.rest).magnitude < RestRadius)
                w.rest = Vector2.MoveTowards(w.rest, v, CreepSpeed * dt);

            // Sitting frozen partway without a release seen (stuck from the start, or after a nudge).
            if ((v - w.anchor).magnitude > 0.015f) { w.anchor = v; w.anchorSince = now; }
            else if (m < 0.92f && now - w.anchorSince > 1.2f && (!w.hasRest || (v - w.rest).magnitude >= RestRadius))
            {
                w.hasRest = true;
                w.rest = v;
                Log.Write("STICK " + w.name + " sits still at " + Fmt(v) + ": readings near it count as centred");
            }
        }

        private static string Fmt(Vector2 v) => v.x.ToString("0.00") + "," + v.y.ToString("0.00");

        private static bool On => UnstickEnabled == null || UnstickEnabled.Value;

        private static Watch WatchOf(int stick)
        {
            var pad = Gamepad.current;
            if (pad == null) return null;
            return watches.TryGetValue(stick == 0 ? pad.leftStick : pad.rightStick, out var w) ? w : null;
        }

        /// <summary>Whether the current controller's left (0) or right (1) stick is at its learned resting point.</summary>
        public static bool Stuck(int stick)
        {
            if (!On) return false;
            var w = WatchOf(stick);
            return w != null && w.hasRest && (w.current - w.rest).magnitude < RestRadius;
        }

        /// <summary>
        /// The stick as it should count: centred at its resting point, and measured from there when
        /// pushed, so a stick resting forward pushed right goes right, not forward and right.
        /// Without a resting point, <paramref name="normal"/> is returned unchanged.
        /// </summary>
        public static Vector2 Corrected(int stick, Vector2 normal)
        {
            if (!On) return normal;
            var w = WatchOf(stick);
            if (w == null || !w.hasRest) return normal;
            Vector2 o = w.current - w.rest;
            float len = o.magnitude;
            if (len < RestRadius) return Vector2.zero;
            Vector2 d = o / len;
            // How far the stick can travel from the resting point in this direction.
            float b = Vector2.Dot(w.rest, d);
            float reach = -b + Mathf.Sqrt(Mathf.Max(0f, b * b - w.rest.sqrMagnitude + 1f));
            return d * Mathf.Clamp01((len - RestRadius) / Mathf.Max(0.05f, reach - RestRadius));
        }

        // Menus: Unity's UI navigation reads the stick directly, so its binding is switched off while stuck.
        private static bool menuStickOff;

        private static void UpdateMenuBinding()
        {
            bool off = Stuck(0);
            if (off == menuStickOff) return;
            var es = UnityEngine.EventSystems.EventSystem.current;
            var module = es != null ? es.currentInputModule as UnityEngine.InputSystem.UI.InputSystemUIInputModule : null;
            var action = module != null && module.move != null ? module.move.action : null;
            if (action == null) return;
            menuStickOff = off;
            for (int i = 0; i < action.bindings.Count; i++)
            {
                string path = action.bindings[i].path ?? "";
                if (path.IndexOf("leftStick", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (off) action.ApplyBindingOverride(i, "");
                else action.RemoveBindingOverride(i);
            }
        }

        /// <summary>Called every frame.</summary>
        public static void Tick()
        {
            foreach (var pad in Gamepad.all)
            {
                Update(pad.leftStick);
                Update(pad.rightStick);
            }
            UpdateMenuBinding();
            Diagnose();
            CheckTestTrigger();
        }

        private static void Diagnose()
        {
            string devices = string.Join(", ", InputSystem.devices.Where(d => d is Gamepad || d is Joystick).Select(d => d.displayName + " (" + d.layout + ")"));
            if (devices != lastDevices)
            {
                lastDevices = devices;
                Log.Write("CONTROLLERS " + (devices.Length > 0 ? devices : "none"));
            }
            var player = Player.m_localPlayer;
            if (player != null && AutoRunField != null)
            {
                bool auto = (bool)AutoRunField.GetValue(player);
                if (auto != lastAutoRun) Log.Write("AUTORUN " + (auto ? "on" : "off"));
                lastAutoRun = auto;
            }
            if (Time.unscaledTime < nextReport || player == null) return;
            nextReport = Time.unscaledTime + 5f;
            foreach (var pad in Gamepad.all)
            {
                Vector2 l = pad.leftStick.ReadUnprocessedValue(), r = pad.rightStick.ReadUnprocessedValue();
                if (l.magnitude > 0.05f || r.magnitude > 0.05f)
                    Log.Write($"STICK {pad.displayName}: left {Fmt(l)} right {Fmt(r)}" + (Stuck(0) ? " (left treated as centred)" : ""));
            }
        }

        // ------------------------------------------------------------ test with a virtual controller

        /// <summary>
        /// Creating "stick-test.txt" in the log folder runs a test with a virtual controller inside the
        /// game: the stick is pushed fully forward, then let go but left at 55 percent, like a stick that
        /// doesn't spring back. The log shows what the game reads and how fast the character moves.
        /// </summary>
        private static float nextTriggerCheck;
        private static bool testRunning;

        private static void CheckTestTrigger()
        {
            if (testRunning || Time.unscaledTime < nextTriggerCheck || Log.Dir == null) return;
            nextTriggerCheck = Time.unscaledTime + 1f;
            string file = Path.Combine(Log.Dir, "stick-test.txt");
            if (!File.Exists(file)) return;
            try { File.Delete(file); } catch { }
            if (MenuReader.Instance != null) MenuReader.Instance.StartCoroutine(StickTest());
        }

        private static IEnumerator StickTest()
        {
            testRunning = true;
            var player = Player.m_localPlayer;
            if (player == null) { Log.Write("TEST needs a character in a world"); testRunning = false; yield break; }
            var pad = InputSystem.AddDevice<Gamepad>("Virtual Test Controller");
            Log.Write("TEST start: virtual controller added");
            Vector3 last = player.transform.position;
            float start = Time.unscaledTime;

            IEnumerator Phase(string what, Vector2 stick, float seconds)
            {
                Log.Write("TEST " + what + ", stick " + Fmt(stick));
                float end = Time.unscaledTime + seconds, nextLog = 0;
                while (Time.unscaledTime < end)
                {
                    // Like a real controller, the stick is reported only when it changes; sent once a
                    // frame here so it stays current, with the same value.
                    InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = stick });
                    if (Time.unscaledTime >= nextLog)
                    {
                        nextLog = Time.unscaledTime + 0.25f;
                        var p = player.transform.position;
                        float speed = (new Vector2(p.x - last.x, p.z - last.z)).magnitude / 0.25f;
                        last = p;
                        Log.Write($"TEST t={Time.unscaledTime - start:0.00}s game reads {Fmt(ZInput.GetJoyLeftStick())}, stuck={Stuck(0)}, speed {speed:0.0}");
                    }
                    yield return null;
                }
            }

            yield return Phase("push forward", new Vector2(0, 1), 1.5f);
            yield return Phase("let go, stick stays at 55 percent", new Vector2(0, 0.55f), 3f);
            yield return Phase("stick back to centre", Vector2.zero, 1f);
            InputSystem.RemoveDevice(pad);
            Log.Write("TEST done: virtual controller removed");
            testRunning = false;
        }
    }

    /// <summary>
    /// GetJoyLeftStick and friends are one-liners Mono inlines, so the hook goes on the method they
    /// all call, ZInput.ReadValueDef&lt;Vector2&gt;, after the game's own dead zone.
    /// </summary>
    [HarmonyPatch]
    internal static class StickPatches
    {
        private static System.Reflection.MethodBase TargetMethod()
            => AccessTools.Method(typeof(ZInput), "ReadValueDef").MakeGenericMethod(typeof(Vector2));

        private static bool seen;

        private static void Postfix(string name, ref Vector2 __result)
        {
            if (!seen && name == "StickL") { seen = true; Log.Write("STICK hook active (game reads the left stick through the mod)"); }
            if (name == "StickL") __result = ControllerFix.Corrected(0, ControllerFix.Apply(__result));
            else if (name == "StickR") __result = ControllerFix.Corrected(1, ControllerFix.Apply(__result));
        }
    }

    /// <summary>
    /// The game's menus (inventory grid, recipe list, sliders) read the stick as four buttons,
    /// "JoyLStickUp" and so on, pressed past 40 percent and repeating while held. A stick resting at
    /// 50 percent forward holds "up" for ever: the recipe list scrolls by itself and the inventory
    /// jumps to the next section. Those buttons are answered from the corrected stick instead, with
    /// the game's own press and repeat timing.
    /// </summary>
    [HarmonyPatch]
    internal static class StickButtonPatches
    {
        private static readonly string[] Names =
        {
            "JoyLStickUp", "JoyLStickDown", "JoyLStickLeft", "JoyLStickRight",
            "JoyRStickUp", "JoyRStickDown", "JoyRStickLeft", "JoyRStickRight",
        };
        private const float PressPoint = 0.4f;

        private static readonly Dictionary<string, ZInput.ButtonDef> shadows = new Dictionary<string, ZInput.ButtonDef>();
        private static readonly HashSet<string> held = new HashSet<string>();
        private static readonly System.Reflection.FieldInfo ButtonsField = AccessTools.Field(typeof(ZInput), "m_buttons");
        private static readonly System.Reflection.FieldInfo DelayField = AccessTools.Field(typeof(ZInput.ButtonDef), "m_repeatDelay");
        private static readonly System.Reflection.FieldInfo IntervalField = AccessTools.Field(typeof(ZInput.ButtonDef), "m_repeatInterval");
        private static bool logged;

        private static bool Active => (ControllerFix.UnstickEnabled == null || ControllerFix.UnstickEnabled.Value) && Gamepad.current != null;

        private static ZInput.ButtonDef Shadow(ZInput input, string name)
        {
            if (shadows.TryGetValue(name, out var def)) return def;
            float delay = 0.3f, interval = 0.1f;
            if (ButtonsField?.GetValue(input) is Dictionary<string, ZInput.ButtonDef> buttons && buttons.TryGetValue(name, out var real))
            {
                if (DelayField?.GetValue(real) is float d) delay = d;
                if (IntervalField?.GetValue(real) is float i) interval = i;
            }
            def = new ZInput.ButtonDef(name, "", null, ZInput.InputSource.Gamepad, false, false, delay, interval);
            shadows[name] = def;
            return def;
        }

        private static bool Held(string name)
        {
            var pad = Gamepad.current;
            int stick = name[3] == 'L' ? 0 : 1;
            var control = stick == 0 ? pad.leftStick : pad.rightStick;
            Vector2 v = ControllerFix.Corrected(stick, control.ReadValue());
            switch (name.Substring(9))
            {
                case "Up": return v.y > PressPoint;
                case "Down": return v.y < -PressPoint;
                case "Left": return v.x < -PressPoint;
                default: return v.x > PressPoint;
            }
        }

        [HarmonyPatch(typeof(ZInput), "InternalUpdate")]
        [HarmonyPostfix]
        private static void Tick(ZInput __instance, float dt)
        {
            if (!Active) return;
            if (!logged) { logged = true; Log.Write("STICK buttons hook active (menus read the stick through the mod)"); }
            foreach (var name in Names)
            {
                var def = Shadow(__instance, name);
                bool h = Held(name);
                if (h && held.Add(name)) def.Press();
                else if (!h && held.Remove(name)) def.Release();
                def.Tick(dt);
            }
        }

        [HarmonyPatch(typeof(ZInput), "InternalUpdateFixed")]
        [HarmonyPostfix]
        private static void TickFixed(float dt)
        {
            if (!Active) return;
            foreach (var def in shadows.Values) def.Tick(dt);
        }

        [HarmonyPatch(typeof(ZInput), "TryGetButtonState")]
        [HarmonyPrefix]
        private static bool State(string name, System.Func<ZInput.ButtonDef, bool> stateCheckProperty, ref bool __result)
        {
            if (!Active || name == null || !shadows.TryGetValue(name, out var def)) return true;
            __result = stateCheckProperty(def);
            return false;
        }
    }
}
