using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using GUIFramework;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ValheimAccess
{
    /// <summary>
    /// Keyboard navigation and speech for every menu built from Unity UI controls.
    /// The list of controls is whatever the game currently lets you interact with: the game's
    /// UIGroupHandler switches the CanvasGroup of covered panels to non-interactable, which
    /// is what keeps the list on the panel in front.
    /// </summary>
    internal class MenuReader : MonoBehaviour
    {
        private static MenuReader instance;
        public static MenuReader Instance => instance;

        private readonly List<Selectable> items = new List<Selectable>();
        private Selectable focus;
        private object screenKey;
        private float nextScan;
        private GameObject lastSelected;
        private string pendingPrefix = "";

        // Text editing
        private TMP_InputField editing;
        private string editText = "";
        private int editEndFrame = -10;

        // Delayed re-read after pressing something
        private Selectable recheck;
        private string recheckBefore;
        private float recheckAt;
        private bool recheckValueOnly;

        private bool navigationDisabledByUs;
        private float lastMouseTime = -10f;
        private bool rebinding;
        private static bool blocking;
        private static bool dropdownOpen;
        private float dropdownClosedAt = -1;
        private static bool blockingAll; // false while typing in a text field

        private static readonly HashSet<KeyCode> ModKeys = new HashSet<KeyCode>
        {
            KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow,
            KeyCode.Home, KeyCode.End, KeyCode.PageUp, KeyCode.PageDown,
            KeyCode.Tab, KeyCode.Return, KeyCode.KeypadEnter, KeyCode.Space,
            KeyCode.F1, KeyCode.F2, KeyCode.F3, KeyCode.Delete,
        };
        private static readonly HashSet<KeyCode> EditKeys = new HashSet<KeyCode>
        {
            KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.Tab,
        };

        public static bool IsBlocked(KeyCode key)
        {
            if (!blocking) return false;
            // Escape closes an open dropdown list, or puts back a held item, not the screen behind it.
            if (key == KeyCode.Escape) return dropdownOpen || holdingItem;
            // Tab opens and closes the inventory; leave it to the game there.
            if (key == KeyCode.Tab && inventoryOpen) return false;
            return blockingAll ? ModKeys.Contains(key) : EditKeys.Contains(key);
        }

        private static bool holdingItem;
        private static bool inventoryOpen;

        private void Awake() { instance = this; }

        /// <summary>True while a menu is open: the start screen, the in-game menu, settings, popups, inventory, trader.</summary>
        private static bool MenuOpen()
        {
            if (Player.m_localPlayer == null) return true;
            return Menu.IsVisible() || Settings.instance != null || UnifiedPopup.IsVisible() || TextInput.IsVisible()
                || InventoryGui.IsVisible() || StoreGui.IsVisible() || Hud.IsPieceSelectionVisible();
        }

        // ---------------------------------------------------------------- watchers (also outside menus)

        private ItemDrop.ItemData lastDrag;
        private string lastViewerText = "";
        private float delayedAt = -1;
        private Action delayed;

        public static void SayLater(float seconds, Action a) => instance?.After(seconds, a);

        /// <summary>
        /// Text to say before the next item, for a change the game made itself (a controller bumper
        /// switching tabs). Said alone if no item follows within half a second.
        /// </summary>
        public static void PrefixNext(string text)
        {
            if (instance == null || string.IsNullOrEmpty(text)) return;
            instance.pendingPrefix = text;
            instance.After(0.5f, () =>
            {
                if (instance.pendingPrefix == text) { instance.pendingPrefix = ""; Speech.Say(text); }
            });
        }

        private Selectable valueOwner;
        private string valueText;

        /// <summary>
        /// A value that changes on the focused control (slider, checkbox, dropdown, choice) is said,
        /// whether the keyboard, the gamepad or the game itself changed it. Identical text said by
        /// a key handler a moment before is dropped by Speech.
        /// </summary>
        private void WatchValue()
        {
            if (focus == null || editing != null) { valueOwner = null; return; }
            string v = UiText.CurrentValue(focus);
            if (focus == valueOwner && v != null && v != valueText) Speech.Say(v);
            valueOwner = focus;
            valueText = v;
        }

        private void After(float seconds, Action a)
        {
            delayed = a;
            delayedAt = Time.unscaledTime + seconds;
        }

        private void Watch()
        {
            inventoryOpen = InventoryAccess.Open;
            var drag = inventoryOpen ? InventoryAccess.DragItem : null;
            holdingItem = drag != null;
            if (drag != lastDrag)
            {
                lastDrag = drag;
                if (drag != null) Speech.Say(InventoryAccess.HoldingText());
            }

            // Runestones, signs, the raven's hints, the intro text.
            var tv = TextViewer.instance;
            string viewer = "";
            if (tv != null && tv.IsVisible())
            {
                var parts = new List<string>();
                foreach (var root in new[] { tv.m_root, tv.m_introRoot, tv.m_ravenRoot })
                {
                    if (root == null || !root.activeInHierarchy) continue;
                    foreach (var t in root.GetComponentsInChildren<TMP_Text>(false))
                    {
                        string s = UiText.Clean(t.text);
                        if (s.Length > 0 && UiText.Visible(t) && !parts.Contains(s)) parts.Add(s);
                    }
                }
                viewer = string.Join(". ", parts);
            }
            if (viewer != lastViewerText)
            {
                lastViewerText = viewer;
                if (viewer.Length > 0) Speech.Say(viewer);
            }

            if (delayed != null && Time.unscaledTime >= delayedAt)
            {
                var a = delayed;
                delayed = null;
                a();
            }
        }

        /// <summary>
        /// Whether the last thing pressed was on a gamepad. Decided here from the devices themselves:
        /// the game's own idea of the input source can stay on "gamepad" while you type.
        /// </summary>
        public static bool GamepadInUse() => lastGamepadInput > lastKeyboardInput;

        private static float lastKeyboardInput, lastGamepadInput = -1f;

        private static void TrackDevices()
        {
            var kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame)
            {
                if (lastGamepadInput > lastKeyboardInput) Log.Write("KEYBOARD now in use");
                lastKeyboardInput = Time.unscaledTime;
            }
            var pad = Gamepad.current;
            if (pad == null) return;
            string what = null;
            // A stick counts when it is pushed past halfway from near the centre, so a drifting
            // stick that rests off-centre doesn't keep claiming the gamepad is in use.
            float l = pad.leftStick.ReadValue().magnitude, r = pad.rightStick.ReadValue().magnitude;
            if ((l > 0.6f && lastLeftStick < 0.3f) || (r > 0.6f && lastRightStick < 0.3f)) what = "stick";
            lastLeftStick = l;
            lastRightStick = r;
            if (what == null)
            {
                // Real buttons only: the d-pad, face buttons, bumpers, start/select, stick clicks.
                // Triggers and anything analog are left out; they are the usual source of noise.
                foreach (var b in new[] { pad.dpad.up, pad.dpad.down, pad.dpad.left, pad.dpad.right, pad.buttonSouth, pad.buttonEast,
                    pad.buttonWest, pad.buttonNorth, pad.leftShoulder, pad.rightShoulder, pad.startButton, pad.selectButton,
                    pad.leftStickButton, pad.rightStickButton })
                {
                    if (b.wasPressedThisFrame) { what = b.name; break; }
                }
            }
            if (what != null)
            {
                if (lastGamepadInput <= lastKeyboardInput) Log.Write("GAMEPAD now in use (" + what + " on " + pad.displayName + ")");
                lastGamepadInput = Time.unscaledTime;
            }
        }

        private static float lastLeftStick, lastRightStick;

        private void Update()
        {
            try { Tick(); }
            catch (Exception e) { Log.Write("ERROR " + e); }
        }

        private void Tick()
        {
            TrackDevices();
            ControllerFix.Tick();
            Watch();
            JoinAccess.Watch(!GamepadInUse());
            BuildAccess.WatchPlacement();
            var es = EventSystem.current;
            bool open = MenuOpen() && es != null;
            if (!open)
            {
                if (focus != null || items.Count > 0) { items.Clear(); focus = null; screenKey = null; }
                blocking = false;
                RestoreNavigation();
                return;
            }

            if (Time.unscaledTime >= nextScan) Scan();

            var kb = Keyboard.current;
            bool keyboardMode = !GamepadInUse();

            // Follow the game's own selection when the player moved it (mouse, gamepad). A mouse
            // pointer resting on a button must not pull the focus away from the keyboard.
            // Only a click counts: the game moves and unlocks the pointer by itself in a world, and
            // whatever it rests on must not take the focus.
            var mouse = Mouse.current;
            if (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
                lastMouseTime = Time.unscaledTime;
            bool playerMoved = !keyboardMode || Time.unscaledTime - lastMouseTime < 0.5f;
            GameObject sel = es.currentSelectedGameObject;
            if (sel != lastSelected)
            {
                Log.Write("GAMESEL " + (sel != null ? UiText.Path(sel.transform) : "none") + " follow=" + playerMoved + " frame=" + Time.frameCount);
                lastSelected = sel;
                var s = sel != null ? sel.GetComponent<Selectable>() : null;
                if (playerMoved && s != null && s != focus && Usable(s))
                {
                    if (!items.Contains(s)) Scan();
                    // The scan may already have moved the focus there (and said it).
                    if (items.Contains(s) && s != focus) SetFocus(s, select: false);
                }
            }

            UpdateEditing();

            blocking = keyboardMode && items.Count > 0;
            blockingAll = editing == null;
            if (OpenDropdown() != null) { dropdownOpen = true; dropdownClosedAt = -1; }
            else if (dropdownOpen)
            {
                // Keep Escape away from the game for a moment after the list closes.
                if (dropdownClosedAt < 0) dropdownClosedAt = Time.unscaledTime;
                else if (Time.unscaledTime - dropdownClosedAt > 0.2f) dropdownOpen = false;
            }
            if (blocking)
            {
                if (es.sendNavigationEvents) { es.sendNavigationEvents = false; navigationDisabledByUs = true; }
            }
            else RestoreNavigation();

            // Key binding in Settings: the game reads the next key straight from the device.
            if (ZInput.s_IsRebindActive)
            {
                if (!rebinding) Speech.Say("Press the new key");
                rebinding = true;
                blocking = false;
                return;
            }
            if (rebinding)
            {
                rebinding = false;
                recheck = null;
                if (focus != null) Speech.Say(UiText.Label(focus));
                return; // the key that was just bound must not also move the focus
            }

            if (keyboardMode && kb != null) HandleKeys(kb);
            WatchValue();

            if (recheck != null && Time.unscaledTime >= recheckAt)
            {
                var r = recheck;
                recheck = null;
                if (r != null && r == focus && items.Contains(r))
                {
                    string now = UiText.RoleAndValue(r);
                    if (now != recheckBefore) Speech.Say(recheckValueOnly ? now : UiText.Label(r) + ", " + now);
                }
            }
        }

        private void RestoreNavigation()
        {
            if (navigationDisabledByUs && EventSystem.current != null)
            {
                EventSystem.current.sendNavigationEvents = true;
            }
            navigationDisabledByUs = false;
        }

        // ---------------------------------------------------------------- scanning

        private static bool GroupsAllow(Transform t)
        {
            for (Transform p = t; p != null; p = p.parent)
            {
                var g = p.GetComponent<CanvasGroup>();
                if (g != null && g.enabled)
                {
                    if (!g.interactable || g.alpha < 0.05f) return false;
                    if (g.ignoreParentGroups) break;
                }
            }
            return true;
        }

        private static bool Usable(Selectable s)
        {
            if (s == null || !s.isActiveAndEnabled) return false;
            if (s is Scrollbar) return false;
            if (!GroupsAllow(s.transform)) return false;
            if (UiText.GroupAlpha(s.transform) < 0.05f) return false;
            var canvas = s.GetComponentInParent<Canvas>();
            if (canvas == null || !canvas.isActiveAndEnabled) return false;
            var rt = s.transform as RectTransform;
            if (rt == null) return false;
            Rect r = Geometry.ScreenRect(rt);
            if (r.width < 2 || r.height < 2) return false;
            if (s.GetComponentInParent<ScrollRect>() == null)
            {
                Vector2 c = r.center;
                if (c.x < 0 || c.y < 0 || c.x > Screen.width || c.y > Screen.height) return false;
            }
            return true;
        }

        /// <summary>Controls that are on screen but not part of a menu.</summary>
        private static bool Excluded(Selectable s)
        {
            // The HUD (the minimap's click area) sits under every in-game menu.
            if (Hud.instance != null && s.transform.IsChildOf(Hud.instance.transform) && !(BuildAccess.Open && BuildAccess.InBuildMenu(s))) return true;
            // The inventory's drop area only matters while holding an item.
            var inv = InventoryGui.instance;
            if (inv != null && s == inv.m_dropButton && !holdingItem) return true;
            // While a world loads the inventory is there but hidden; it isn't a menu then.
            if (inv != null && !InventoryGui.IsVisible() && inv.m_inventoryRoot != null && s.transform.IsChildOf(inv.m_inventoryRoot)) return true;
            return false;
        }

        private struct SortKey
        {
            public float gy, gx, y, x;
        }

        private static SortKey KeyOf(Selectable s)
        {
            Rect r = Geometry.ScreenRect((RectTransform)s.transform);
            var k = new SortKey { y = r.yMax, x = r.xMin, gy = r.yMax, gx = r.xMin };
            var sr = s.GetComponentInParent<ScrollRect>();
            if (sr != null)
            {
                var vp = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
                Rect v = Geometry.ScreenRect(vp);
                k.gy = v.yMax;
                k.gx = v.xMin;
            }
            return k;
        }

        private static int Compare(SortKey a, SortKey b)
        {
            int c = Row(b.gy).CompareTo(Row(a.gy)); // top first
            if (c != 0) return c;
            c = a.gx.CompareTo(b.gx);
            if (c != 0) return c;
            c = Row(b.y).CompareTo(Row(a.y));
            if (c != 0) return c;
            return a.x.CompareTo(b.x);
        }

        private static int Row(float y) => Mathf.RoundToInt(y / 12f);

        /// <summary>The layout group or scroll list a control sits in, if any.</summary>
        private static Transform LayoutParent(Selectable s)
        {
            var gridRoot = InventoryAccess.GridRoot(s);
            if (gridRoot != null) return gridRoot;
            int depth = 0;
            for (Transform p = s.transform.parent; p != null && depth < 4; p = p.parent, depth++)
            {
                if (p.GetComponent<LayoutGroup>() != null || p.GetComponent<ScrollRect>() != null) return p;
            }
            return null;
        }

        /// <summary>
        /// Top to bottom, left to right, but controls that share a layout group (a column of menu
        /// entries, a row of buttons) stay together, placed where the group's first control is.
        /// </summary>
        private static void SortReadingOrder(List<Selectable> list)
        {
            var keys = list.ToDictionary(s => s, KeyOf);
            var layout = list.ToDictionary(s => s, LayoutParent);
            var counts = new Dictionary<Transform, int>();
            foreach (var l in layout.Values) if (l != null) counts[l] = counts.TryGetValue(l, out int c) ? c + 1 : 1;
            var group = new Dictionary<Selectable, Transform>();
            var lead = new Dictionary<Transform, SortKey>();
            foreach (var s in list)
            {
                var l = layout[s];
                Transform g = l != null && counts[l] >= 2 ? l : s.transform;
                group[s] = g;
                if (!lead.TryGetValue(g, out var k) || Compare(keys[s], k) < 0) lead[g] = keys[s];
            }
            list.Sort((a, b) =>
            {
                Transform ga = group[a], gb = group[b];
                if (ga != gb)
                {
                    int c = Compare(lead[ga], lead[gb]);
                    return c != 0 ? c : ga.GetInstanceID().CompareTo(gb.GetInstanceID());
                }
                return Compare(keys[a], keys[b]);
            });
        }

        private void Scan()
        {
            nextScan = Time.unscaledTime + 0.15f;
            var found = new List<Selectable>();

            // An open dropdown list takes over.
            TMP_Dropdown openDropdown = null;
            foreach (var s in Selectable.allSelectablesArray)
            {
                if (s is TMP_Dropdown d && d.IsExpanded) { openDropdown = d; break; }
            }
            var steppers = new HashSet<GuiStepper>();
            foreach (var s in Selectable.allSelectablesArray)
            {
                if (openDropdown != null)
                {
                    if (s == openDropdown || !s.transform.IsChildOf(openDropdown.transform) || !(s is Toggle)) continue;
                }
                if (!Usable(s)) continue;
                if (Excluded(s)) continue;
                // A stepper's two arrow buttons are one item; Left and Right press them.
                if (UiText.StepperOf(s) is GuiStepper st && !steppers.Add(st)) continue;
                found.Add(s);
            }

            // The inventory screen is split into sections (container, inventory, character, crafting)
            // like the gamepad's; only the active one is listed. Page Up / Page Down switch.
            if (openDropdown == null && InventoryAccess.Open && !InventoryAccess.DialogOpen())
            {
                int active = InventoryAccess.Gui.ActiveGroup;
                found.RemoveAll(s => { int sec = InventoryAccess.SectionOf(s.transform); return sec >= 0 && sec != active; });
            }

            SortReadingOrder(found);

            var oldKeys = new HashSet<object>(items.Select(ScreenKeyOf));
            items.Clear();
            items.AddRange(found);
            if (items.Count == 0)
            {
                focus = null;
                return;
            }

            // After Page Up / Page Down: the first control on the new page.
            if (tabSwitch != null && Time.unscaledTime >= tabSwitchAt)
            {
                var h = tabSwitch;
                tabSwitch = null;
                var page = h.m_tabs[h.GetActiveTab()].m_page;
                var first = items.FirstOrDefault(i => page != null && i.transform.IsChildOf(page))
                    ?? items.FirstOrDefault(i => UiText.TabOwner(i, out _) != h)
                    ?? items[0];
                SetFocus(first, select: true);
                return;
            }
            if (tabSwitch != null) return;

            // Focus lost (screen changed, popup covers it, page switched): pick a new one.
            if (focus == null || !items.Contains(focus))
            {
                Selectable next = null;
                if (openDropdown != null)
                    next = items.OfType<Toggle>().FirstOrDefault(t => t.isOn);
                // The list was rebuilt (crafting refreshes its recipes): stay on the same entry, quietly.
                if (next == null && lastFocusScreen != null && Time.unscaledTime - lastFocusTime < 5f)
                {
                    var same = items.Where(i => i != null && ScreenMemoryKey(i) == lastFocusScreen).ToList();
                    var match = same.FirstOrDefault(i => UiText.Label(i) == lastFocusLabel);
                    if (match != null)
                    {
                        SetFocus(match, select: !GamepadInUse(), speak: false);
                        return;
                    }
                }
                var sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                var gameChoice = sel != null ? sel.GetComponent<Selectable>() : null;
                if (gameChoice != null && !items.Contains(gameChoice)) gameChoice = null;

                // With a controller the game picks where a screen starts (Start on character selection,
                // the first entry of a menu). The mod only fills in when the game picked nothing,
                // and then only after giving it a moment.
                bool pad = GamepadInUse();
                if (next == null && pad)
                {
                    if (gameChoice != null) { SetFocus(gameChoice, select: false); return; }
                    if (waitForGameSince < 0) { waitForGameSince = Time.unscaledTime; return; }
                    if (Time.unscaledTime - waitForGameSince < 0.3f) return;
                    // Crafting with a controller works through the recipe list, which selects nothing;
                    // the crafting patches say the recipe. Selecting a button here would let A press it.
                    if (InventoryAccess.Open && InventoryAccess.CraftingActive()) return;
                }
                waitForGameSince = -1;

                // Each screen remembers where you were.
                if (next == null)
                {
                    foreach (var i in items)
                    {
                        if (remembered.TryGetValue(ScreenMemoryKey(i), out var r) && r != null && items.Contains(r)) { next = r; break; }
                    }
                }
                // The game's own choice, unless it is just some tab button (the mouse resting on it).
                if (next == null && gameChoice != null && !(UiText.TabOwner(gameChoice, out _) != null && !UiText.IsSelectedTab(gameChoice)))
                    next = gameChoice;
                if (next == null)
                {
                    // A tabbed screen starts on the open page.
                    foreach (var h in items.Select(i => UiText.TabOwner(i, out _)).Where(h => h != null).Distinct())
                    {
                        int a = h.GetActiveTab();
                        var page = a >= 0 && a < h.m_tabs.Count ? h.m_tabs[a].m_page : null;
                        next = page != null ? items.FirstOrDefault(i => i.interactable && i.transform.IsChildOf(page)) : null;
                        if (next != null) break;
                    }
                }
                if (next == null) next = items.FirstOrDefault(i => i.interactable && !Destructive(i)) ?? items.FirstOrDefault(i => !Destructive(i)) ?? items[0];
                // With a controller only say it: the game's selection stays the game's.
                SetFocus(next, select: !pad);
                return;
            }

            // A new panel appeared beside the current one (no group handler covered it): move there.
            var newKeys = items.Select(ScreenKeyOf).Distinct().Where(k => k != null && !oldKeys.Contains(k)).ToList();
            object currentKey = ScreenKeyOf(focus);
            if (oldKeys.Count > 0 && newKeys.Count > 0 && !newKeys.Contains(currentKey))
            {
                var target = items.FirstOrDefault(i => i.interactable && newKeys.Contains(ScreenKeyOf(i)));
                if (target != null) SetFocus(target, select: !GamepadInUse());
            }
        }

        // ---------------------------------------------------------------- screens

        private struct ScreenInfo
        {
            public Transform root;
            public string name;
            public bool dialog;
        }

        private static readonly FieldInfo PopupParent = AccessTools.Field(typeof(UnifiedPopup), "popupUIParent");
        private static readonly FieldInfo PopupHeader = AccessTools.Field(typeof(UnifiedPopup), "headerText");
        private static readonly FieldInfo PopupBody = AccessTools.Field(typeof(UnifiedPopup), "bodyText");

        private static Dictionary<Transform, ScreenInfo> KnownScreens()
        {
            var map = new Dictionary<Transform, ScreenInfo>();
            void Add(Component c, string name, bool dialog = false)
            {
                if (c != null) map[c.transform] = new ScreenInfo { root = c.transform, name = name, dialog = dialog };
            }
            void AddGo(GameObject g, string name, bool dialog = false)
            {
                if (g != null) Add(g.transform, name, dialog);
            }

            var f = FejdStartup.instance;
            if (f != null)
            {
                AddGo(f.m_mainMenu, "Main menu");
                AddGo(f.m_characterSelectScreen, "Character selection");
                AddGo(f.m_selectCharacterPanel, "Character selection");
                AddGo(f.m_newCharacterPanel, "New character");
                AddGo(f.m_startGamePanel, "Start game");
                AddGo(f.m_createWorldPanel, "New world");
                AddGo(f.m_creditsPanel, "Credits");
                AddGo(f.m_changeLog, "Changelog");
                AddGo(f.m_cinematicsMenuList, "Cinematics");
                AddGo(f.m_removeWorldDialog, "", true);
                AddGo(f.m_removeCharacterDialog, "", true);
                AddGo(f.m_connectionFailedPanel, "", true);
                AddGo(f.m_worldVersionPanel, "", true);
                AddGo(f.m_playerVersionPanel, "", true);
                AddGo(f.m_newGameVersionPanel, "", true);
                AddGo(f.m_ndaPanel, "", true);
            }
            if (ZNet.instance != null && ZNet.instance.m_passwordDialog != null)
            {
                Add(ZNet.instance.m_passwordDialog, "Server password");
            }
            var m = Menu.instance;
            if (m != null)
            {
                Add(m.m_menuDialog, "Menu");
                Add(m.m_quitDialog, "", true);
                Add(m.m_logoutDialog, "", true);
            }
            if (Settings.instance != null) Add(Settings.instance, "Settings");
            if (TextInput.instance != null) AddGo(TextInput.instance.m_panel, "", true);
            var popup = UnityEngine.Object.FindFirstObjectByType<UnifiedPopup>();
            if (popup != null && PopupParent?.GetValue(popup) is GameObject pp) AddGo(pp, "", true);

            var inv = InventoryGui.instance;
            if (inv != null && InventoryGui.IsVisible())
            {
                for (int i = 0; i < inv.m_uiGroups.Length; i++)
                    if (inv.m_uiGroups[i] != null) Add(inv.m_uiGroups[i], InventoryAccess.SectionName(i));
                Add(inv.m_skillsDialog, "Skills");
                Add(inv.m_textsDialog, "Compendium");
                AddGo(inv.m_trophiesPanel, "Trophies");
                Add(inv.m_achievementsPanel, "Achievements");
                Add(inv.m_splitDialog, "Split stack");
                Add(inv.m_variantDialog, "Choose style");
            }
            if (StoreGui.instance != null && StoreGui.IsVisible()) AddGo(StoreGui.instance.m_rootPanel, "Trader");
            if (BuildAccess.Open) Add(BuildAccess.Ui, "Build menu");
            return map;
        }

        private static Dictionary<Transform, ScreenInfo> screensCache;
        private static int screensFrame = -1;

        private static ScreenInfo ScreenOf(Transform t, bool named = true)
        {
            if (screensFrame != Time.frameCount)
            {
                screensCache = KnownScreens();
                screensFrame = Time.frameCount;
            }
            Transform group = null;
            for (Transform p = t; p != null; p = p.parent)
            {
                if (screensCache.TryGetValue(p, out var info)) return info;
                if (group == null && p.GetComponent<UIGroupHandler>() != null) group = p;
            }
            if (group != null) return new ScreenInfo { root = group, name = named ? GroupName(group) : "" };
            var canvas = t.GetComponentInParent<Canvas>();
            Transform root = canvas != null ? canvas.rootCanvas.transform : t.root;
            return new ScreenInfo { root = root, name = "" };
        }

        private static readonly HashSet<string> GenericNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "panel", "root", "dialog", "bkg", "content", "main", "window", "frame", "menu", "menuroot", "list", "canvas", "gui",
        };

        /// <summary>
        /// A name for a panel the mod doesn't know: its title text if it has one ("topic", "title",
        /// "header"), else the first object name up the tree that isn't a generic one like "Panel".
        /// </summary>
        private static string GroupName(Transform group)
        {
            foreach (var tmp in group.GetComponentsInChildren<TMP_Text>(false))
            {
                if (tmp.transform.GetComponentInParent<Selectable>() != null) continue;
                string n = tmp.name.ToLowerInvariant();
                if ((n == "topic" || n == "title" || n == "header" || n == "headertext" || n == "topictext") && UiText.Visible(tmp))
                {
                    string s = UiText.Clean(tmp.text);
                    if (s.Length > 0 && s.Length < 60) return s;
                }
            }
            for (Transform p = group; p != null; p = p.parent)
            {
                string raw = p.name.Replace("(Clone)", "").Trim();
                if (GenericNames.Contains(raw)) continue;
                string name = UiText.FromName(raw);
                if (name.EndsWith(" Menu")) name = name.Substring(0, name.Length - 5);
                if (name.StartsWith("Start Gui ")) name = name.Substring(10);
                if (name.Length == 0) continue;
                return char.ToUpper(name[0]) + name.Substring(1).ToLowerInvariant();
            }
            return "";
        }

        private static object ScreenKeyOf(Selectable s) => s == null ? null : (object)ScreenOf(s.transform, false).root;

        private static string DialogText(ScreenInfo info)
        {
            var popup = UnityEngine.Object.FindFirstObjectByType<UnifiedPopup>();
            if (popup != null && PopupParent?.GetValue(popup) is GameObject pp && pp.transform == info.root)
            {
                string h = (PopupHeader?.GetValue(popup) as TMP_Text)?.text;
                string b = (PopupBody?.GetValue(popup) as TMP_Text)?.text;
                return Join(UiText.Clean(h), UiText.Clean(b));
            }
            if (TextInput.instance != null && TextInput.instance.m_panel != null && TextInput.instance.m_panel.transform == info.root)
                return UiText.Clean(TextInput.instance.m_topic != null ? TextInput.instance.m_topic.text : "");
            var parts = new List<string>();
            foreach (var t in UiText.LooseTexts(info.root, null))
            {
                string s = UiText.Clean(t.text);
                if (!parts.Contains(s)) parts.Add(s);
            }
            return string.Join(". ", parts);
        }

        private static string ScreenExtra(ScreenInfo info)
        {
            var f = FejdStartup.instance;
            if (f != null && f.m_csName != null && (info.root == f.m_selectCharacterPanel?.transform || info.root == f.m_characterSelectScreen?.transform))
                return UiText.Clean(f.m_csName.text);
            var inv = InventoryGui.instance;
            if (inv != null && InventoryGui.IsVisible())
            {
                int sec = InventoryAccess.SectionOf(info.root);
                if (sec >= 0 && inv.m_uiGroups[sec].transform == info.root && info.name == "Inventory") return InventoryAccess.Summary();
                if (info.root == inv.m_skillsDialog?.transform && inv.m_skillsDialog.m_totalSkillText != null)
                    return "Total " + UiText.Clean(inv.m_skillsDialog.m_totalSkillText.text);
            }
            if (StoreGui.instance != null && info.root == StoreGui.instance.m_rootPanel?.transform)
                return InventoryAccess.Coins() + " coins";
            return "";
        }

        private static string DescribeItem(Selectable s, int index, int count)
            => InventoryAccess.Describe(s, index, count) ?? JoinAccess.Describe(s, index, count) ?? BuildAccess.Describe(s, index, count) ?? PasswordDescribe(s) ?? UiText.Describe(s, index, count);

        /// <summary>The server password field: what to do, rather than "edit, blank".</summary>
        private static string PasswordDescribe(Selectable s)
        {
            if (s != JoinAccess.PasswordField) return null;
            var f = (TMP_InputField)s;
            return f.text.Length == 0 ? "Type the password, then press Enter" : f.text.Length + " characters typed. Press Enter to join";
        }

        private readonly Dictionary<Transform, Selectable> remembered = new Dictionary<Transform, Selectable>();
        private float waitForGameSince = -1;

        private static readonly string[] DestructiveWords = { "remove", "delete", "quit", "exit", "logout", "log out", "reset", "drop" };

        /// <summary>A button that removes, quits or resets something: never a place a screen starts on.</summary>
        private static bool Destructive(Selectable s)
        {
            if (!(s is Button)) return false;
            string text = (s.name + " " + UiText.Label(s)).ToLowerInvariant();
            return DestructiveWords.Any(w => text.Contains(w));
        }
        private Transform lastFocusScreen;
        private string lastFocusLabel;
        private float lastFocusTime;

        private static Transform ScreenMemoryKey(Selectable s) => ScreenOf(s.transform, false).root;

        private static string Join(params string[] parts) => string.Join(". ", parts.Where(p => !string.IsNullOrEmpty(p)));

        // ---------------------------------------------------------------- focus

        private void SetFocus(Selectable s, bool select, bool speak = true)
        {
            focus = s;
            if (s == null) return;
            // Remembered for when the screen comes back, except buttons that remove or quit.
            if (Destructive(s)) remembered.Remove(ScreenMemoryKey(s));
            else remembered[ScreenMemoryKey(s)] = s;
            lastFocusScreen = ScreenMemoryKey(s);
            lastFocusLabel = UiText.Label(s);
            lastFocusTime = Time.unscaledTime;
            if (select && EventSystem.current != null && !(s is TMP_InputField))
            {
                lastSelected = s.gameObject;
                EventSystem.current.SetSelectedGameObject(s.gameObject);
            }
            ScrollIntoView(s);
            if (select) { InventoryAccess.OnFocused(s); JoinAccess.OnFocused(s); }
            if (!speak) return;

            var info = ScreenOf(s.transform);
            string prefix = pendingPrefix;
            pendingPrefix = "";
            // Panels with the same name are one screen; unnamed ones (dialogs) go by their object.
            object key = string.IsNullOrEmpty(info.name) ? (object)info.root : info.name;
            if (!Equals(key, screenKey))
            {
                screenKey = key;
                string head = info.dialog ? DialogText(info) : Join(info.name, ScreenExtra(info));
                prefix = Join(prefix, head);
                Log.Write("SCREEN " + UiText.Path(info.root) + " (" + items.Count + " items)");
            }
            // "3 of 10" counts the screen's own items; for a moment after a screen change the list
            // can still hold the one behind it.
            var screenRoot = ScreenMemoryKey(s);
            var same = items.Where(i => i != null && ScreenMemoryKey(i) == screenRoot).ToList();
            Speech.Say(Join(prefix, DescribeItem(s, same.IndexOf(s), same.Count)));
        }

        private static void ScrollIntoView(Selectable s)
        {
            var sr = s.GetComponentInParent<ScrollRect>();
            if (sr == null || sr.content == null || !sr.vertical) return;
            var vp = sr.viewport != null ? sr.viewport : (RectTransform)sr.transform;
            Rect item = Geometry.ScreenRect((RectTransform)s.transform);
            Rect view = Geometry.ScreenRect(vp);
            float delta = 0;
            if (item.yMax > view.yMax) delta = item.yMax - view.yMax;
            else if (item.yMin < view.yMin) delta = item.yMin - view.yMin;
            if (Mathf.Abs(delta) < 0.5f) return;
            // Valheim's menus are screen-space overlay canvases, so screen pixels are world units.
            sr.velocity = Vector2.zero;
            sr.content.position -= new Vector3(0, delta, 0);
        }

        private void Move(int delta, bool wrap = true)
        {
            // A list the game rebuilt (crafting after each craft) leaves destroyed entries: rescan first.
            if (items.Any(x => x == null))
            {
                int at = focus != null ? items.IndexOf(focus) : -1;
                Scan();
                if (focus == null && at >= 0 && items.Count > 0) focus = items[Mathf.Clamp(at, 0, items.Count - 1)];
            }
            if (items.Count == 0) return;
            int i = focus != null ? items.IndexOf(focus) : -1;
            int n = items.Count;
            int next = i < 0 ? (delta > 0 ? 0 : n - 1) : i + delta;
            if (wrap) next = ((next % n) + n) % n;
            else next = Mathf.Clamp(next, 0, n - 1);
            SetFocus(items[next], select: true);
        }

        // ---------------------------------------------------------------- keys

        private static bool Down(Keyboard kb, Key k) => kb[k].wasPressedThisFrame;

        private void HandleKeys(Keyboard kb)
        {
            bool shift = kb.shiftKey.isPressed;
            bool ctrl = kb.ctrlKey.isPressed;

            if (ctrl && Down(kb, Key.F12)) { Dump(); return; }
            foreach (var k in new[] { Key.UpArrow, Key.DownArrow, Key.LeftArrow, Key.RightArrow, Key.Enter, Key.Space, Key.Tab, Key.Escape, Key.PageUp, Key.PageDown, Key.Home, Key.End })
                if (Down(kb, k)) Log.Write("KEY " + k + " frame=" + Time.frameCount + " focus=" + (focus != null ? focus.name : "none"));

            if (editing != null)
            {
                if (Down(kb, Key.UpArrow) || Down(kb, Key.DownArrow) || Down(kb, Key.Tab))
                {
                    int dir = Down(kb, Key.UpArrow) || (Down(kb, Key.Tab) && shift) ? -1 : 1;
                    StopEditing();
                    Scan();
                    Move(dir);
                }
                return;
            }
            // The Enter or Escape that just ended typing in a field belongs to the field.
            if (Time.frameCount - editEndFrame <= 1 && (Down(kb, Key.Enter) || Down(kb, Key.NumpadEnter) || Down(kb, Key.Escape))) return;
            if (items.Count == 0) return;
            if (focus == null) { Move(1); return; }

            // An open dropdown: Escape closes it unchanged.
            var dd = OpenDropdown();
            if (dd != null && Down(kb, Key.Escape))
            {
                dd.Hide();
                Speech.Say("Closed");
                RefocusAfter(dd);
                return;
            }

            if (inventoryOpen && dd == null)
            {
                if (holdingItem && Down(kb, Key.Escape)) { InventoryAccess.CancelDrag(); Speech.Say("Put back"); return; }
                if (Down(kb, Key.Tab)) return; // the game closes the inventory
                if (!InventoryAccess.DialogOpen())
                {
                    if (Down(kb, Key.F2)) { Speech.Say(InventoryAccess.Summary()); return; }
                    if (Down(kb, Key.PageUp) || Down(kb, Key.PageDown))
                    {
                        InventoryAccess.CycleSection(Down(kb, Key.PageUp) ? -1 : 1);
                        // The section's controls become usable on the next frames; the scan then
                        // says the section name and the remembered (or first) item.
                        focus = null;
                        screenKey = null;
                        nextScan = Time.unscaledTime + 0.1f;
                        return;
                    }
                }
                if (InventoryAccess.IsCell(focus, out var grid, out var pos) && HandleCellKeys(kb, grid, pos, shift, ctrl)) return;
            }

            if (Down(kb, Key.DownArrow)) Move(1);
            else if (Down(kb, Key.UpArrow)) Move(-1);
            else if (Down(kb, Key.Tab)) Move(shift ? -1 : 1);
            else if (Down(kb, Key.Home)) SetFocus(items[0], true);
            else if (Down(kb, Key.End)) SetFocus(items[items.Count - 1], true);
            else if (Down(kb, Key.Enter) || Down(kb, Key.NumpadEnter) || Down(kb, Key.Space)) Activate(focus, dd);
            else if (Down(kb, Key.LeftArrow)) Adjust(focus, -1, shift);
            else if (Down(kb, Key.RightArrow)) Adjust(focus, 1, shift);
            else if (Down(kb, Key.PageUp)) SwitchTab(-1);
            else if (Down(kb, Key.PageDown)) SwitchTab(1);
            else if (Down(kb, Key.F1)) { string tip = InventoryAccess.Details(focus) ?? BuildAccess.Details(focus) ?? UiText.Tooltip(focus); Speech.Say(tip.Length > 0 ? tip : "No description"); }
            else if (Down(kb, Key.F2)) ReadScreen();
            else if (Down(kb, Key.F3)) { screenKey = null; SetFocus(focus, false); }
        }

        /// <summary>Keys on an inventory or container slot. Returns true when the key was used.</summary>
        private bool HandleCellKeys(Keyboard kb, InventoryGrid grid, Vector2i pos, bool shift, bool ctrl)
        {
            if (Down(kb, Key.UpArrow)) { GridMove(grid, pos, 0, -1); return true; }
            if (Down(kb, Key.DownArrow)) { GridMove(grid, pos, 0, 1); return true; }
            if (Down(kb, Key.LeftArrow)) { GridMove(grid, pos, -1, 0); return true; }
            if (Down(kb, Key.RightArrow)) { GridMove(grid, pos, 1, 0); return true; }
            if (Down(kb, Key.Home)) { GridMove(grid, new Vector2i(0, pos.y), 0, 0); return true; }
            if (Down(kb, Key.End)) { GridMove(grid, new Vector2i(grid.GetInventory().GetWidth() - 1, pos.y), 0, 0); return true; }
            if (Down(kb, Key.Enter) || Down(kb, Key.NumpadEnter))
            {
                Log.Write("CELL " + (shift ? "split " : ctrl ? "move " : "select ") + pos.x + "," + pos.y);
                if (shift) InventoryAccess.CellSplit(grid, pos);
                else if (ctrl) InventoryAccess.CellMove(grid, pos);
                else InventoryAccess.CellSelect(grid, pos);
                return true;
            }
            if (Down(kb, Key.Space))
            {
                Log.Write("CELL use " + pos.x + "," + pos.y);
                InventoryAccess.CellUse(grid, pos);
                return true;
            }
            if (Down(kb, Key.Delete))
            {
                Log.Write("CELL drop " + pos.x + "," + pos.y);
                InventoryAccess.CellDrop(grid, pos);
                return true;
            }
            return false;
        }

        private void GridMove(InventoryGrid grid, Vector2i pos, int dx, int dy)
        {
            int w = grid.GetInventory().GetWidth(), h = grid.GetInventory().GetHeight();
            int x = pos.x + dx, y = pos.y + dy;
            if (x < 0) { Speech.Say("Start of row"); return; }
            if (x >= w) { Speech.Say("End of row"); return; }
            var cells = items.Where(i => InventoryAccess.IsCell(i, out var g, out _) && g == grid).ToList();
            if (y < 0 || y >= h)
            {
                // Leave the grid for whatever is above or below it in the list.
                int edge = y < 0 ? items.IndexOf(cells.FirstOrDefault()) - 1 : items.IndexOf(cells.LastOrDefault()) + 1;
                if (cells.Count > 0 && edge >= 0 && edge < items.Count) SetFocus(items[edge], true);
                else Speech.Say(y < 0 ? "Top" : "Bottom");
                return;
            }
            foreach (var c in cells)
            {
                InventoryAccess.IsCell(c, out _, out var p);
                if (p.x == x && p.y == y) { SetFocus(c, true); return; }
            }
            Speech.Say("Edge");
        }

        private static TMP_Dropdown OpenDropdown()
        {
            foreach (var s in Selectable.allSelectablesArray)
                if (s is TMP_Dropdown d && d.IsExpanded) return d;
            return null;
        }

        private void RefocusAfter(Selectable s)
        {
            pendingPrefix = "";
            Scan();
            if (items.Contains(s)) SetFocus(s, true);
        }

        private void Activate(Selectable s, TMP_Dropdown openDropdown)
        {
            Log.Write("ACTIVATE " + UiText.Path(s.transform));
            if (JoinAccess.Activate(s)) return;
            if (!s.interactable) { Speech.Say("Unavailable"); return; }
            if (InventoryAccess.Activate(s)) return;

            if (s is TMP_InputField f)
            {
                StartEditing(f);
                return;
            }
            if (UiText.StepperOf(s) != null)
            {
                Speech.Say("Use Left and Right arrows to change");
                return;
            }

            string before = UiText.RoleAndValue(s);
            var es = EventSystem.current;
            ExecuteEvents.Execute(s.gameObject, new BaseEventData(es), ExecuteEvents.submitHandler);

            if (openDropdown != null && s is Toggle)
            {
                // Picking an entry closes the list: return to the dropdown and say its new value.
                StartCoroutine(AfterDropdownPick(openDropdown));
                return;
            }
            if (s is TMP_Dropdown)
            {
                pendingPrefix = "";
                Scan(); // the list is open now; focus moves to the current entry
                return;
            }
            if (s is Toggle)
            {
                Speech.Say(UiText.RoleAndValue(s));
                return;
            }
            // CraftSearch's quantity buttons: say the new amount.
            if (s.transform.parent != null && s.transform.parent.name == "QuantityRow" && (s.name == "Plus" || s.name == "Minus"))
            {
                var q = s.transform.parent.Find("Quantity")?.GetComponent<TMP_InputField>();
                if (q != null) { After(0.1f, () => Speech.Say("Quantity " + q.text)); return; }
            }
            recheck = s;
            recheckBefore = before;
            recheckAt = Time.unscaledTime + 0.3f;
            recheckValueOnly = false;
        }

        private System.Collections.IEnumerator AfterDropdownPick(TMP_Dropdown d)
        {
            // TMP closes the list with a short fade.
            for (int i = 0; i < 30 && d != null && d.IsExpanded; i++) yield return null;
            if (d == null) yield break;
            bool spoken = focus == d; // the scan already moved back to the dropdown and read it
            Scan();
            if (!spoken && items.Contains(d)) SetFocus(d, select: true);
        }

        private void Adjust(Selectable s, int dir, bool big)
        {
            if (!s.interactable) return;
            switch (s)
            {
                case Slider sl:
                {
                    float step = sl.wholeNumbers ? 1f : (sl.maxValue - sl.minValue) / 20f;
                    if (s is GuiSlider gs && gs.NormalStepSize > 0) step = gs.NormalStepSize;
                    if (big) step *= 5;
                    sl.value = Mathf.Clamp(sl.value + dir * step, sl.minValue, sl.maxValue);
                    Speech.Say(UiText.SliderValue(sl));
                    break;
                }
                case TMP_Dropdown d:
                {
                    if (d.options == null || d.options.Count == 0) return;
                    int v = Mathf.Clamp(d.value + dir, 0, d.options.Count - 1);
                    if (v == d.value) { Speech.Say(UiText.DropdownValue(d)); return; }
                    d.value = v;
                    Speech.Say(UiText.DropdownValue(d));
                    break;
                }
                default:
                {
                    if (UiText.StepperOf(s) is GuiStepper st)
                    {
                        var b = st.transform.Find(dir < 0 ? "Left" : "Right");
                        var arrowButton = b != null ? b.GetComponent<Selectable>() : null;
                        if (arrowButton == null || !arrowButton.interactable) { Speech.Say(UiText.StepperValue(st)); return; }
                        // The value watcher says the new choice.
                        ExecuteEvents.Execute(arrowButton.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
                        return;
                    }
                    // Arrow buttons beside a value (character selection).
                    var arrow = FindArrow(s, dir);
                    if (arrow != null)
                    {
                        if (!arrow.interactable) { Speech.Say("No more characters"); return; }
                        ExecuteEvents.Execute(arrow.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
                    }
                    break;
                }
            }
        }

        private void Recheck(Selectable s, float delay, bool valueOnly, bool alwaysSpeak = false)
        {
            recheck = s;
            recheckBefore = alwaysSpeak ? null : UiText.RoleAndValue(s);
            recheckAt = Time.unscaledTime + delay;
            recheckValueOnly = valueOnly;
        }

        private Selectable FindArrow(Selectable s, int dir)
        {
            var f = FejdStartup.instance;
            if (f != null && f.m_characterSelectScreen != null && f.m_characterSelectScreen.activeInHierarchy
                && f.m_newCharacterPanel != null && !f.m_newCharacterPanel.activeInHierarchy)
            {
                return dir < 0 ? f.m_csLeftButton : f.m_csRightButton;
            }
            return null;
        }

        private void SwitchTab(int dir)
        {
            // The innermost tab set around the focus (the server list's tabs inside Join Game),
            // else the first tab set on screen.
            TabHandler handler = null;
            for (Transform p = focus.transform; p != null && handler == null; p = p.parent)
            {
                var h = p.GetComponent<TabHandler>();
                if (h != null && h.m_tabs.Count(t => t.m_button != null && items.Contains(t.m_button)) >= 2) handler = h;
            }
            if (handler == null && UiText.TabOwner(focus, out _) is TabHandler own) handler = own;
            if (handler == null)
            {
                foreach (var s in items)
                {
                    if (UiText.TabOwner(s, out _) is TabHandler h) { handler = h; break; }
                }
            }
            if (handler == null || handler.m_tabs.Count < 2) { Speech.Say("No tabs"); return; }
            int n = handler.m_tabs.Count;
            int cur = handler.GetActiveTab();
            int next = cur;
            for (int i = 0; i < n; i++)
            {
                next = ((next + dir) % n + n) % n;
                var b = handler.m_tabs[next].m_button;
                if (b != null && b.gameObject.activeInHierarchy && b.interactable) break;
            }
            handler.SetActiveTab(next);
            var btn = handler.m_tabs[next].m_button;
            pendingPrefix = btn != null ? UiText.Label(btn) + " tab" : "";
            // The page's controls appear over the next frames; the scan then moves focus to the first one.
            tabSwitch = handler;
            tabSwitchAt = Time.unscaledTime + 0.12f;
            nextScan = tabSwitchAt;
        }

        private TabHandler tabSwitch;
        private float tabSwitchAt;

        private void ReadScreen()
        {
            if (focus == null) return;
            var info = ScreenOf(focus.transform);
            var texts = info.root.GetComponentsInChildren<TMP_Text>(false)
                .Where(UiText.Visible)
                .Select(t => new { t, r = Geometry.ScreenRect(t.rectTransform) })
                .OrderByDescending(x => Row(x.r.yMax)).ThenBy(x => x.r.xMin)
                .Select(x => UiText.Clean(x.t.text))
                .Where(s => s.Length > 0)
                .Distinct();
            Speech.Say(string.Join(". ", texts));
        }

        // ---------------------------------------------------------------- text fields

        private void StartEditing(TMP_InputField f)
        {
            EventSystem.current?.SetSelectedGameObject(f.gameObject);
            lastSelected = f.gameObject;
            f.ActivateInputField();
            editing = f;
            editText = f.text;
            Speech.Say("Editing " + UiText.Label(f) + (f.text.Length > 0 ? ", " + Spoken(f, f.text) : ", blank"));
        }

        private void StopEditing()
        {
            if (editing != null && editing.isFocused) editing.DeactivateInputField();
            editing = null;
        }

        private static string Spoken(TMP_InputField f, string s)
            => f.contentType == TMP_InputField.ContentType.Password ? new string('*', s.Length).Replace("*", "star ").Trim() : s;

        private void UpdateEditing()
        {
            // Also catches a field the game focuses by itself (the new character name), or that a
            // controller button puts you in (X for CraftSearch's recipe search).
            if (editing == null && focus is TMP_InputField ff && ff.isFocused)
            {
                editing = ff;
                editText = ff.text;
            }
            if (editing == null)
            {
                var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
                var other = selected != null ? selected.GetComponent<TMP_InputField>() : null;
                if (other != null && other.isFocused && other.isActiveAndEnabled && Time.frameCount - editEndFrame > 1)
                {
                    editing = other;
                    editText = other.text;
                    focus = other;
                    if (other != JoinAccess.PasswordField)
                        Speech.Say("Editing " + UiText.Label(other) + (other.text.Length > 0 ? ", " + Spoken(other, other.text) : ", blank"));
                }
            }
            if (editing == null) return;
            if (editing == null || !editing.isActiveAndEnabled || !editing.isFocused)
            {
                var f = editing;
                editing = null;
                editEndFrame = Time.frameCount;
                if (f != null && f.isActiveAndEnabled && f != JoinAccess.PasswordField) Speech.Say("Done, " + UiText.RoleAndValue(f));
                return;
            }
            string now = editing.text;
            if (now == editText) return;
            string said;
            if (now.StartsWith(editText)) said = Spoken(editing, now.Substring(editText.Length));
            else if (editText.StartsWith(now)) said = Spoken(editing, editText.Substring(now.Length)) + " deleted";
            else said = Spoken(editing, now);
            if (said == " ") said = "space";
            editText = now;
            Speech.Say(said);
            // A search box filters a list as you type: say how many are left once you pause.
            if (BuildAccess.IsPieceSearch(editing))
            {
                var bf = editing;
                After(0.8f, () => { if (editing == bf && bf.text == now) Speech.Say(BuildAccess.PieceCount(), interrupt: false); });
            }
            if (InventoryAccess.IsRecipeSearch(editing))
            {
                var field = editing;
                After(0.8f, () =>
                {
                    if (editing == field && field.text == now) Speech.Say(InventoryAccess.RecipeCount(), interrupt: false);
                });
            }
        }

        // ---------------------------------------------------------------- diagnostics

        private void Dump()
        {
            var sb = new StringBuilder();
            sb.AppendLine("DUMP items=" + items.Count + " focus=" + (focus != null ? UiText.Path(focus.transform) : "none"));
            for (int i = 0; i < items.Count; i++)
            {
                var s = items[i];
                sb.AppendLine($"  [{i}] {s.GetType().Name} {UiText.Path(s.transform)} :: {DescribeItem(s, i, items.Count)}");
            }
            Transform root = focus != null ? ScreenOf(focus.transform).root : null;
            if (root != null)
            {
                sb.AppendLine("TREE " + UiText.Path(root));
                DumpTree(root, 1, sb);
            }
            Log.Write(sb.ToString());
            Speech.Say("Dumped to log");
        }

        private static void DumpTree(Transform t, int depth, StringBuilder sb)
        {
            if (depth > 14) return;
            var comps = t.GetComponents<Component>()
                .Where(c => c != null && !(c is Transform) && !(c is CanvasRenderer))
                .Select(c => c.GetType().Name);
            string text = "";
            var tmp = t.GetComponent<TMP_Text>();
            if (tmp != null) text = " \"" + UiText.Clean(tmp.text) + "\"";
            sb.Append(' ', depth * 2).Append(t.gameObject.activeSelf ? "" : "(off) ").Append(t.name)
              .Append(" [").Append(string.Join(",", comps)).Append("]").AppendLine(text);
            if (!t.gameObject.activeInHierarchy) return;
            foreach (Transform c in t) DumpTree(c, depth + 1, sb);
        }
    }
}
