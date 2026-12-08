using System.Text.RegularExpressions;
using HarmonyLib;
using UnityEngine;

namespace ValheimAccess
{
    /// <summary>
    /// The crosshair text: what the game shows beside the crosshair for the thing you look at
    /// ("Wood", "[E] Pick up"). Only that text is read, so nothing a sighted player can't see.
    /// </summary>
    [HarmonyPatch]
    internal static class HoverPatches
    {
        private static GameObject lastObject;
        private static string lastText = "";
        private static string lastWords = "";
        private static string pendingText;
        private static float pendingSince;
        private static float lastSpoken;

        // "[<color=yellow><b>E</b></color>] Pick up" → "E: Pick up"
        private static readonly Regex KeyHint = new Regex(@"\[\s*<color=[^>]*>\s*<b>(.*?)</b>\s*</color>\s*\]", RegexOptions.Compiled);
        // Controller glyphs: <sprite="Xbox" name="ButtonA"> → "ButtonA"
        private static readonly Regex Sprite = new Regex("<sprite[^>]*?name=\"?([^\">]+)\"?[^>]*>", RegexOptions.Compiled);
        private static readonly Regex Digits = new Regex(@"\d+", RegexOptions.Compiled);

        public static string Readable(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = KeyHint.Replace(raw, "$1:");
            s = Sprite.Replace(s, m => ButtonName(m.Groups[1].Value) + ":");
            s = Regex.Replace(s, @"\[\s*(\w+)\s*\]", "$1:");
            var lines = s.Split('\n');
            var parts = new System.Collections.Generic.List<string>();
            foreach (var line in lines)
            {
                string c = UiText.Clean(line);
                if (c.Length > 0) parts.Add(c);
            }
            return string.Join(". ", parts);
        }

        private static string ButtonName(string glyph)
        {
            string g = glyph.ToLowerInvariant();
            if (g.Contains("buttona") || g.EndsWith("_a") || g == "a") return "A";
            if (g.Contains("buttonb") || g.EndsWith("_b") || g == "b") return "B";
            if (g.Contains("buttonx") || g.EndsWith("_x") || g == "x") return "X";
            if (g.Contains("buttony") || g.EndsWith("_y") || g == "y") return "Y";
            if (g.Contains("lb") || g.Contains("bumperl") || g.Contains("leftshoulder")) return "Left bumper";
            if (g.Contains("rb") || g.Contains("bumperr") || g.Contains("rightshoulder")) return "Right bumper";
            if (g.Contains("lt") || g.Contains("triggerl")) return "Left trigger";
            if (g.Contains("rt") || g.Contains("triggerr")) return "Right trigger";
            return UiText.FromName(glyph);
        }

        [HarmonyPatch(typeof(Hud), "UpdateCrosshair")]
        [HarmonyPostfix]
        private static void Crosshair(Hud __instance, Player player)
        {
            try { Update(__instance, player); }
            catch (System.Exception e) { Log.Write("ERROR hover: " + e.Message); }
        }

        private static void Update(Hud hud, Player player)
        {
            if (player == null || hud.m_hoverName == null) return;
            // Inventory, menus and the map cover the crosshair.
            if (InventoryGui.IsVisible() || Menu.IsVisible() || Minimap.IsOpen() || StoreGui.IsVisible()) return;
            string raw = hud.m_hoverName.gameObject.activeInHierarchy ? hud.m_hoverName.text : "";
            GameObject obj = player.GetHoverObject();
            float now = Time.unscaledTime;

            if (string.IsNullOrEmpty(raw))
            {
                lastObject = null;
                lastText = "";
                lastWords = "";
                pendingText = null;
                return;
            }
            if (raw == lastText && obj == lastObject) return;

            string text = Readable(raw);
            string words = Digits.Replace(text, "#");
            if (obj != lastObject)
            {
                // Something new under the crosshair: say it at once.
                Log.Write("HOVER raw: " + raw.Replace("\n", " | "));
                Say(text, obj, raw, words);
                return;
            }
            // The same thing, its text changed. Counters and timers ("Ready in 5 minutes") tick on
            // their own; only a change in the words is said, once it has settled for a moment.
            lastText = raw;
            if (words == lastWords) return;
            if (pendingText != text) { pendingText = text; pendingSince = now; return; }
            if (now - pendingSince < 0.4f || now - lastSpoken < 1f) return;
            Say(text, obj, raw, words);
        }

        private static void Say(string text, GameObject obj, string raw, string words)
        {
            lastObject = obj;
            lastText = raw;
            lastWords = words;
            pendingText = null;
            lastSpoken = Time.unscaledTime;
            Speech.Say(text);
        }
    }
}
