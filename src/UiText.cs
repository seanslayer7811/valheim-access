using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using GUIFramework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimAccess
{
    /// <summary>Turns Unity UI controls into spoken text: label, role, value, state.</summary>
    internal static class UiText
    {
        private static readonly Regex Tags = new Regex("<[^>]*>", RegexOptions.Compiled);
        private static readonly Regex Spaces = new Regex(@"\s+", RegexOptions.Compiled);
        private static readonly Regex CamelSplit = new Regex("(?<=[a-z])(?=[A-Z])", RegexOptions.Compiled);

        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Contains("$") && Localization.instance != null) s = Localization.instance.Localize(s);
            s = Tags.Replace(s, " ");
            s = s.Replace('\u00A0', ' ').Replace("\u200B", "");
            return Spaces.Replace(s, " ").Trim();
        }

        private static readonly Dictionary<string, string> KnownNames = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            { "merchstore", "Merch store" },
        };

        /// <summary>"btn_server_options" or "ServerOptions" -> "server options".</summary>
        public static string FromName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "";
            if (KnownNames.TryGetValue(name, out var known)) return known;
            name = name.Replace("(Clone)", "");
            name = CamelSplit.Replace(name, " ");
            name = name.Replace('_', ' ').Replace('-', ' ');
            name = Regex.Replace(name, @"\b(btn|button|Button|Btn)\b", "");
            return Spaces.Replace(name, " ").Trim();
        }

        public static bool Visible(TMP_Text t)
        {
            if (t == null || !t.isActiveAndEnabled) return false;
            if (t.color.a < 0.05f) return false;
            // Gamepad button hints ("MISSING BUTTON DEF" when no gamepad is set up).
            for (Transform p = t.transform; p != null && p.GetComponent<Selectable>() == null; p = p.parent)
            {
                if (p.name.IndexOf("hint", System.StringComparison.OrdinalIgnoreCase) >= 0) return false;
            }
            string raw = t.text;
            if (raw != null && (raw.Contains("MISSING BUTTON DEF") || raw.Contains("MISSING KEY BINDING"))) return false;
            return GroupAlpha(t.transform) > 0.05f;
        }

        public static GuiStepper StepperOf(Selectable s)
        {
            var p = s.transform.parent;
            if (p == null) return null;
            var st = p.GetComponent<GuiStepper>();
            if (st != null) return st;
            // A panel holding just a Left and a Right arrow button around a value (hair, beard):
            // treated like the game's own steppers. Marked with a GuiStepper so the rest is shared.
            if ((s.name == "Left" || s.name == "Right") && p.Find("Left") != null && p.Find("Right") != null
                && p.GetComponentsInChildren<Selectable>(false).Length == 2)
            {
                return p.gameObject.AddComponent<GuiStepper>();
            }
            return null;
        }

        private static readonly string[] LabelNames = { "topic", "label", "title", "name" };

        /// <summary>A stepper's value text: its "Value" child, a "Selected" text, else loose text that isn't the label.</summary>
        public static string StepperValue(GuiStepper st)
        {
            var v = st.transform.Find("Value");
            if (v != null) return Join(v.GetComponentsInChildren<TMP_Text>(false).Where(Visible));
            var texts = LooseTexts(st.transform, null);
            var named = texts.Where(t => t.name == "Selected" || t.name == "Value").ToList();
            if (named.Count > 0) return Join(named);
            return Join(texts.Where(t => !LabelNames.Contains(t.name.ToLowerInvariant())));
        }

        public static string StepperLabel(GuiStepper st)
        {
            // Hair and beard: the "Topic" text inside the panel.
            var own = LooseTexts(st.transform, null).Where(t => LabelNames.Contains(t.name.ToLowerInvariant())).ToList();
            if (own.Count > 0) return Join(own);
            var row = st.transform.parent;
            if (row == null) return "";
            var texts = row.GetComponentsInChildren<TMP_Text>(false)
                .Where(t => Visible(t) && !t.transform.IsChildOf(st.transform) && t.GetComponentInParent<Selectable>() == null && Clean(t.text).Length > 0);
            return Join(texts);
        }

        /// <summary>A slider's own texts: the one named Value (or under Info) is the value, the rest the label.</summary>
        private static void SliderTexts(Slider sl, out string label, out string value)
        {
            var labels = new List<TMP_Text>();
            var values = new List<TMP_Text>();
            foreach (var t in OwnTexts(sl.transform, sl))
            {
                bool isValue = t.name.IndexOf("value", System.StringComparison.OrdinalIgnoreCase) >= 0
                    || (t.transform.parent != null && t.transform.parent != sl.transform && t.transform.parent.name == "Info");
                (isValue ? values : labels).Add(t);
            }
            label = Join(labels);
            value = Join(values).Trim('[', ']');
        }

        /// <summary>Product of CanvasGroup alphas above this object.</summary>
        public static float GroupAlpha(Transform t)
        {
            float a = 1f;
            for (Transform p = t; p != null; p = p.parent)
            {
                var g = p.GetComponent<CanvasGroup>();
                if (g != null && g.enabled)
                {
                    a *= g.alpha;
                    if (g.ignoreParentGroups) break;
                }
            }
            return a;
        }

        /// <summary>Visible texts below root that are not inside another selectable than `owner`.</summary>
        public static List<TMP_Text> OwnTexts(Transform root, Selectable owner)
        {
            var result = new List<TMP_Text>();
            foreach (var t in root.GetComponentsInChildren<TMP_Text>(false))
            {
                if (!Visible(t)) continue;
                var sel = t.GetComponentInParent<Selectable>();
                if (sel != null && sel != owner) continue;
                if (Clean(t.text).Length == 0) continue;
                result.Add(t);
            }
            return result;
        }

        /// <summary>Texts below root that belong to no selectable at all (labels, values, messages).</summary>
        public static List<TMP_Text> LooseTexts(Transform root, Selectable exclude)
        {
            var result = new List<TMP_Text>();
            foreach (var t in root.GetComponentsInChildren<TMP_Text>(false))
            {
                if (!Visible(t)) continue;
                if (exclude != null && t.transform.IsChildOf(exclude.transform)) continue;
                var sel = t.GetComponentInParent<Selectable>();
                if (sel != null && sel != exclude) continue;
                if (Clean(t.text).Length == 0) continue;
                result.Add(t);
            }
            return result;
        }

        private static string Join(IEnumerable<TMP_Text> texts)
        {
            var parts = new List<string>();
            foreach (var t in texts)
            {
                string s = Clean(t.text);
                if (s.Length > 0 && !parts.Contains(s)) parts.Add(s);
            }
            return string.Join(", ", parts);
        }

        /// <summary>The text that names a control.</summary>
        public static string Label(Selectable s)
        {
            string special = SpecialLabel(s);
            if (special != null) return special;
            if (StepperOf(s) is GuiStepper st)
            {
                string l = StepperLabel(st);
                return l.Length > 0 ? l : FromName(st.transform.parent != null ? st.transform.parent.name : st.name);
            }
            if (s is Slider slider)
            {
                SliderTexts(slider, out string sliderLabel, out _);
                if (sliderLabel.Length > 0) return sliderLabel;
            }
            if (s is TMP_InputField || s is TMP_Dropdown || s is Slider || s is Scrollbar)
            {
                string near = NearbyLabel(s);
                if (near.Length > 0) return near;
                if (s is TMP_InputField f && f.placeholder is TMP_Text ph && Clean(ph.text).Length > 0) return Clean(ph.text);
                return FromName(s.gameObject.name);
            }

            string own = Join(OwnTexts(s.transform, s));
            if (own.Length > 0)
            {
                // A button alone in its row with a caption beside it, like a key binding: "Attack, Mouse-1".
                // Only for rows inside a list or grid, not a dialog's lone OK button beside its message.
                var row = s.transform.parent;
                if (s is Button && row != null && row.GetComponent<LayoutGroup>() == null
                    && row.parent != null && row.parent.GetComponent<LayoutGroup>() != null)
                {
                    int sels = row.GetComponentsInChildren<Selectable>(false).Count(o => !(o is Scrollbar));
                    if (sels == 1)
                    {
                        string caption = Join(LooseTexts(row, s).Where(t => Clean(t.text).Length <= 40));
                        if (caption.Length > 0 && caption != own) return caption + ", " + own;
                    }
                }
                return own;
            }
            // An icon button: its own tooltip names it better than text that happens to be beside it.
            var tip = s.GetComponent<UITooltip>();
            if (tip != null)
            {
                string t = Clean(tip.m_topic);
                if (t.Length == 0) t = Clean(tip.m_text);
                if (t.Length > 0 && t.Length <= 40) return t;
            }
            string label = NearbyLabel(s);
            if (label.Length > 0) return label;
            return FromName(s.gameObject.name);
        }

        /// <summary>
        /// Looks up the hierarchy for loose text next to the control. A row that holds only this control
        /// gives all its texts; a shared parent gives the text nearest to the left or above.
        /// </summary>
        public static string NearbyLabel(Selectable s)
        {
            Transform p = s.transform.parent;
            for (int level = 0; level < 3 && p != null; level++, p = p.parent)
            {
                var texts = LooseTexts(p, s);
                if (texts.Count == 0) continue;
                int others = 0;
                foreach (var o in p.GetComponentsInChildren<Selectable>(false))
                {
                    if (o != s && !o.transform.IsChildOf(s.transform) && !(o is Scrollbar)) others++;
                }
                if (others == 0) return Join(texts);
                var best = Nearest(s, texts);
                if (best != null) return Clean(best.text);
            }
            return "";
        }

        private static TMP_Text Nearest(Selectable s, List<TMP_Text> texts)
        {
            Rect r = Geometry.ScreenRect((RectTransform)s.transform);
            TMP_Text best = null;
            float bestD = float.MaxValue;
            foreach (var t in texts)
            {
                Rect tr = Geometry.ScreenRect(t.rectTransform);
                bool sameRow = tr.center.y <= r.yMax + 4 && tr.center.y >= r.yMin - 4 && tr.center.x < r.center.x;
                bool above = tr.yMin >= r.center.y && tr.yMin - r.yMax < r.height * 2.5f && tr.xMin < r.xMax && tr.xMax > r.xMin;
                if (!sameRow && !above) continue;
                float d = Vector2.Distance(tr.center, new Vector2(r.xMin, r.center.y)) * (sameRow ? 1f : 1.5f);
                if (d < bestD) { bestD = d; best = t; }
            }
            return best;
        }

        public static TabHandler TabOwner(Selectable s, out int index)
        {
            index = -1;
            var b = s as Button;
            if (b == null) return null;
            var h = s.GetComponentInParent<TabHandler>();
            for (int up = 0; up < 2 && h != null; up++)
            {
                for (int i = 0; i < h.m_tabs.Count; i++)
                {
                    if (h.m_tabs[i].m_button == b) { index = i; return h; }
                }
                h = h.transform.parent != null ? h.transform.parent.GetComponentInParent<TabHandler>() : null;
            }
            foreach (var any in Object.FindObjectsByType<TabHandler>(FindObjectsSortMode.None))
            {
                for (int i = 0; i < any.m_tabs.Count; i++)
                {
                    if (any.m_tabs[i].m_button == b) { index = i; return any; }
                }
            }
            return null;
        }

        /// <summary>Labels the generic rules get wrong.</summary>
        private static string SpecialLabel(Selectable s)
        {
            var f = FejdStartup.instance;
            if (f != null)
            {
                if (s == f.m_csLeftButton) return "Previous character";
                if (s == f.m_csRightButton) return "Next character";
            }
            var inv = InventoryGui.instance;
            if (inv != null)
            {
                if (s == inv.m_dropButton) return "Drop held item";
                if (inv.m_info != null && s.transform.parent == inv.m_info)
                {
                    switch (s.name)
                    {
                        case "Texts": return "Compendium";
                        case "Skills": return "Skills";
                        case "Trophies": return "Trophies";
                        case "Achievements": return "Achievements";
                        case "PVP": return "Player versus player";
                    }
                }
            }
            if (Console.instance != null && s.transform.IsChildOf(Console.instance.transform) && s is TMP_InputField) return "Console";
            string build = BuildAccess.SpecialLabel(s);
            if (build != null) return build;
            string join = JoinAccess.SpecialLabel(s);
            if (join != null) return join;

            // CraftSearch mod: search bar, category filters, quantity row.
            string parent = s.transform.parent != null ? s.transform.parent.name : "";
            if (s.name == "SearchBarPlus") return "Search recipes";
            if (parent == "SearchBarPlus" && s.name == "Clear") return "Clear search";
            if (parent == "QuantityRow")
            {
                if (s.name == "Minus") return "Less";
                if (s.name == "Plus") return "More";
                if (s.name == "Quantity") return "Quantity";
            }
            int cat = s.name.IndexOf("category:", System.StringComparison.Ordinal);
            if (cat >= 0)
            {
                string own = Join(OwnTexts(s.transform, s));
                if (own.Any(char.IsLetter)) return own;
                string word = s.name.Substring(cat + 9);
                return word.Length > 0 ? char.ToUpper(word[0]) + word.Substring(1) : own;
            }
            return null;
        }

        public static bool IsSelectedTab(Selectable s)
        {
            if (TabOwner(s, out int idx) is TabHandler h) return h.GetActiveTab() == idx;
            return s is Toggle t && t.group != null && t.isOn;
        }

        /// <summary>Role and value, for example "checkbox, checked" or "slider, 75".</summary>
        public static string RoleAndValue(Selectable s)
        {
            if (StepperOf(s) is GuiStepper st) return StepperValue(st) + ", choice";
            switch (s)
            {
                case TMP_Dropdown d:
                    return "dropdown, " + DropdownValue(d);
                case TMP_InputField f:
                    if (f.contentType == TMP_InputField.ContentType.Password)
                        return "password edit, " + (f.text.Length == 0 ? "blank" : f.text.Length + " characters");
                    return "edit, " + (f.text.Length == 0 ? "blank" : f.text);
                case Slider sl:
                    return "slider, " + SliderValue(sl);
                case Scrollbar sb:
                    return "scroll bar, " + Mathf.RoundToInt(sb.value * 100) + " percent";
                case Toggle t:
                    if (t.GetComponentInParent<TMP_Dropdown>() != null) return "option" + (t.isOn ? ", selected" : "");
                    if (t.group != null) return "radio button" + (t.isOn ? ", selected" : "");
                    return "checkbox, " + (t.isOn ? "checked" : "not checked");
                case Button _:
                    if (TabOwner(s, out int idx) is TabHandler h)
                        return "tab" + (h.GetActiveTab() == idx ? ", selected" : "");
                    return "button" + (HasActiveChild(s.transform, "selected") ? ", selected" : "");
            }
            return "";
        }

        /// <summary>The changeable value of a control, as spoken when it changes; null for controls without one.</summary>
        public static string CurrentValue(Selectable s)
        {
            if (StepperOf(s) is GuiStepper st) return StepperValue(st);
            switch (s)
            {
                case Slider sl: return SliderValue(sl);
                case TMP_Dropdown d: return DropdownValue(d);
                case Toggle _: return RoleAndValue(s);
            }
            return null;
        }

        public static string DropdownValue(TMP_Dropdown d)
        {
            if (d.captionText != null && Clean(d.captionText.text).Length > 0) return Clean(d.captionText.text);
            if (d.options != null && d.value >= 0 && d.value < d.options.Count) return Clean(d.options[d.value].text);
            return "";
        }

        public static string SliderValue(Slider sl)
        {
            // Settings sliders show their value in a "Value" text of their own.
            SliderTexts(sl, out _, out string own);
            if (own.Length > 0) return own;
            if (sl.wholeNumbers) return Mathf.RoundToInt(sl.value).ToString();
            float range = sl.maxValue - sl.minValue;
            if (range <= 0) return sl.value.ToString("0.##");
            return Mathf.RoundToInt((sl.value - sl.minValue) / range * 100f) + " percent";
        }

        public static bool HasActiveChild(Transform t, string name)
        {
            foreach (Transform c in t)
            {
                if (c.gameObject.activeSelf && string.Equals(c.name, name, System.StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static readonly System.Reflection.FieldInfo SettingsTipText = HarmonyLib.AccessTools.Field(typeof(Valheim.SettingsGui.SettingsTooltip), "m_textId");
        private static readonly System.Reflection.FieldInfo SettingsTipTopic = HarmonyLib.AccessTools.Field(typeof(Valheim.SettingsGui.SettingsTooltip), "m_topicId");

        /// <summary>The description the game shows on mouse hover.</summary>
        public static string Tooltip(Selectable s)
        {
            for (Transform p = s.transform; p != null && p != s.transform.parent?.parent; p = p.parent)
            {
                var st = p.GetComponent<Valheim.SettingsGui.SettingsTooltip>();
                if (st != null)
                {
                    string topic = Clean(SettingsTipTopic?.GetValue(st) as string);
                    string text = Clean(SettingsTipText?.GetValue(st) as string);
                    string r = topic.Length > 0 && text.Length > 0 ? topic + ". " + text : topic + text;
                    if (r.Length > 0) return r;
                }
                var tip = p.GetComponent<UITooltip>();
                if (tip != null)
                {
                    string topic = Clean(tip.m_topic), text = Clean(tip.m_text);
                    string r = topic.Length > 0 && text.Length > 0 ? topic + ". " + text : topic + text;
                    if (r.Length > 0) return r;
                }
            }
            // List entries (skills) keep their tooltip on a child.
            var childTip = s.GetComponentInChildren<UITooltip>();
            if (childTip != null)
            {
                string topic = Clean(childTip.m_topic), text = Clean(childTip.m_text);
                return topic.Length > 0 && text.Length > 0 ? topic + ". " + text : topic + text;
            }
            return "";
        }

        /// <summary>Full announcement for a control.</summary>
        public static string Describe(Selectable s, int index, int count)
        {
            var sb = new StringBuilder();
            string label = Label(s);
            string role = RoleAndValue(s);
            sb.Append(label);
            if (role.Length > 0) { if (sb.Length > 0) sb.Append(", "); sb.Append(role); }
            // The game greys out the tab that is already open; that is not worth saying.
            if (!s.interactable && !IsSelectedTab(s)) sb.Append(", unavailable");
            if (count > 1 && index >= 0) sb.Append(", ").Append(index + 1).Append(" of ").Append(count);
            return sb.ToString();
        }

        public static string Path(Transform t)
        {
            var parts = new List<string>();
            for (; t != null; t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }
    }

    internal static class Geometry
    {
        private static readonly Vector3[] corners = new Vector3[4];

        public static Rect ScreenRect(RectTransform rt)
        {
            rt.GetWorldCorners(corners);
            var canvas = rt.GetComponentInParent<Canvas>();
            Camera cam = null;
            if (canvas != null)
            {
                canvas = canvas.rootCanvas;
                if (canvas.renderMode != RenderMode.ScreenSpaceOverlay) cam = canvas.worldCamera;
            }
            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }
    }
}
