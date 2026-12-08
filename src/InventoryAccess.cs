using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimAccess
{
    /// <summary>
    /// Reading and driving the in-game menus that the generic reader can't make sense of by itself:
    /// inventory and container grids, crafting, the trader, skills, the compendium.
    /// </summary>
    internal static class InventoryAccess
    {
        private static readonly FieldInfo DragItemField = AccessTools.Field(typeof(InventoryGui), "m_dragItem");
        private static readonly FieldInfo DragAmountField = AccessTools.Field(typeof(InventoryGui), "m_dragAmount");
        private static readonly FieldInfo ContainerField = AccessTools.Field(typeof(InventoryGui), "m_currentContainer");
        private static readonly FieldInfo RecipesField = AccessTools.Field(typeof(InventoryGui), "m_availableRecipes");
        private static readonly FieldInfo CraftTimerField = AccessTools.Field(typeof(InventoryGui), "m_craftTimer");
        private static readonly MethodInfo SetupDragItemMethod = AccessTools.Method(typeof(InventoryGui), "SetupDragItem");
        private static readonly MethodInfo SetActiveGroupMethod = AccessTools.Method(typeof(InventoryGui), "SetActiveGroup", new[] { typeof(int), typeof(bool) });
        private static readonly MethodInfo CraftPressedMethod = AccessTools.Method(typeof(InventoryGui), "OnCraftPressed");
        private static readonly FieldInfo SkillElementsField = AccessTools.Field(typeof(SkillsDialog), "m_elements");
        private static readonly FieldInfo StoreItemsField = AccessTools.Field(typeof(StoreGui), "m_itemList");
        private static readonly FieldInfo StoreTraderField = AccessTools.Field(typeof(StoreGui), "m_trader");
        private static readonly MethodInfo StoreBuyMethod = AccessTools.Method(typeof(StoreGui), "BuySelectedItem");
        private static readonly FieldInfo SplitAmountField = AccessTools.Field(typeof(SplitDialog), "m_splitAmount");

        public static InventoryGui Gui => InventoryGui.instance;
        public static bool Open => InventoryGui.IsVisible() && Gui != null;

        public static string L(string s) => UiText.Clean(s);

        // ------------------------------------------------------------ grids

        public static bool IsCell(Selectable s, out InventoryGrid grid, out Vector2i pos)
        {
            grid = null;
            pos = default;
            if (s == null) return false;
            var el = s.GetComponent<InventoryElement>() ?? s.GetComponentInParent<InventoryElement>();
            if (el == null) return false;
            grid = el.GetComponentInParent<InventoryGrid>();
            if (grid == null || grid.GetInventory() == null) return false;
            pos = el.Position;
            return true;
        }

        public static Transform GridRoot(Selectable s)
        {
            var g = s.GetComponentInParent<InventoryGrid>();
            if (g != null && g.m_gridRoot != null && s.transform.IsChildOf(g.m_gridRoot)) return g.m_gridRoot;
            return null;
        }

        public static bool IsPlayerGrid(InventoryGrid grid) => Gui != null && grid == Gui.m_playerGrid;

        public static string PositionText(InventoryGrid grid, Vector2i pos)
        {
            if (IsPlayerGrid(grid) && pos.y == 0) return "hotbar " + (pos.x + 1);
            return "row " + (pos.y + 1) + ", column " + (pos.x + 1);
        }

        public static string ItemText(ItemDrop.ItemData item, bool withStack = true)
        {
            if (item == null) return "Empty";
            var sb = new StringBuilder(L(item.m_shared.m_name));
            if (withStack && item.m_shared.m_maxStackSize > 1) sb.Append(", ").Append(item.m_stack);
            if (item.m_shared.m_maxQuality > 1) sb.Append(", quality ").Append(item.m_quality);
            if (item.m_shared.m_useDurability)
                sb.Append(", durability ").Append(Mathf.RoundToInt(item.GetDurabilityPercentage() * 100f)).Append(" percent");
            var p = Player.m_localPlayer;
            if (p != null && p.IsItemEquiped(item)) sb.Append(", equipped");
            if (!item.m_shared.m_teleportable) sb.Append(", can't teleport");
            return sb.ToString();
        }

        public static string CellText(InventoryGrid grid, Vector2i pos)
        {
            var item = grid.GetInventory().GetItemAt(pos.x, pos.y);
            return ItemText(item) + ", " + PositionText(grid, pos);
        }

        public static ItemDrop.ItemData DragItem => Gui != null ? DragItemField?.GetValue(Gui) as ItemDrop.ItemData : null;
        public static int DragAmount => Gui != null && DragAmountField != null ? (int)DragAmountField.GetValue(Gui) : 0;
        public static Container CurrentContainer => Gui != null ? ContainerField?.GetValue(Gui) as Container : null;

        public static void CancelDrag()
        {
            SetupDragItemMethod?.Invoke(Gui, new object[] { null, null, 1 });
        }

        public static string HoldingText()
        {
            var d = DragItem;
            if (d == null) return "";
            string s = "Holding " + L(d.m_shared.m_name);
            if (DragAmount > 1) s += ", " + DragAmount;
            return s;
        }

        // The keyboard actions only check and call the game's own handlers; what happened is said by
        // ItemActionPatches, the same way for keyboard, mouse and gamepad.

        /// <summary>Enter on a cell: pick up, or put down what is held.</summary>
        public static void CellSelect(InventoryGrid grid, Vector2i pos)
        {
            var target = grid.GetInventory().GetItemAt(pos.x, pos.y);
            if (DragItem == null && target == null) { Speech.Say("Empty"); return; }
            grid.m_onSelected?.Invoke(grid, target, pos, InventoryGrid.Modifier.Select);
        }

        public static void CellUse(InventoryGrid grid, Vector2i pos)
        {
            var item = grid.GetInventory().GetItemAt(pos.x, pos.y);
            if (item == null) { Speech.Say("Empty"); return; }
            grid.m_onRightClick?.Invoke(grid, item, pos);
        }

        public static void CellDrop(InventoryGrid grid, Vector2i pos)
        {
            var item = grid.GetInventory().GetItemAt(pos.x, pos.y);
            if (item == null) { Speech.Say("Empty"); return; }
            grid.m_onSelected?.Invoke(grid, item, pos, InventoryGrid.Modifier.Drop);
        }

        public static void CellMove(InventoryGrid grid, Vector2i pos)
        {
            var item = grid.GetInventory().GetItemAt(pos.x, pos.y);
            if (item == null) { Speech.Say("Empty"); return; }
            if (CurrentContainer == null) { Speech.Say("No container open"); return; }
            grid.m_onSelected?.Invoke(grid, item, pos, InventoryGrid.Modifier.Move);
        }

        /// <summary>What the game did with an item, from its state before and after.</summary>
        public class ActionState
        {
            public ItemDrop.ItemData held, target;
            public int heldAmount, targetStack;
            public string targetText;
        }

        public static ActionState BeforeAction(ItemDrop.ItemData item)
        {
            return new ActionState
            {
                held = DragItem,
                heldAmount = DragAmount,
                target = item,
                targetStack = item != null ? item.m_stack : 0,
                targetText = item != null ? ItemText(item) : "",
            };
        }

        public static void AfterAction(ActionState st, InventoryGrid grid, Vector2i pos, InventoryGrid.Modifier mod)
        {
            var inv = grid.GetInventory();
            var now = inv.GetItemAt(pos.x, pos.y);
            switch (mod)
            {
                case InventoryGrid.Modifier.Select:
                {
                    if (st.held == null) return; // picked up: the drag watcher says "Holding ..."
                    var after = DragItem;
                    string name = L(st.held.m_shared.m_name);
                    if (after == null)
                    {
                        if (st.target == null || st.target == st.held) Speech.Say("Placed " + name);
                        else if (st.target.m_shared.m_name == st.held.m_shared.m_name) Speech.Say("Stacked, " + ItemText(now));
                        else Speech.Say("Placed " + name + ", swapped with " + L(st.target.m_shared.m_name));
                    }
                    else if (after == st.held && DragAmount == st.heldAmount) Speech.Say("Can't place here. " + HoldingText());
                    else Speech.Say("Stacked some. " + HoldingText());
                    return;
                }
                case InventoryGrid.Modifier.Drop:
                    if (st.target != null && (now != st.target || now.m_stack != st.targetStack)) Speech.Say("Dropped " + st.targetText);
                    return;
                case InventoryGrid.Modifier.Move:
                    if (st.target == null) return;
                    bool toContainer = IsPlayerGrid(grid);
                    if (CurrentContainer == null)
                    {
                        if (now != st.target) Speech.Say("Dropped " + st.targetText);
                    }
                    else if (now == null || now != st.target) Speech.Say("Moved " + st.targetText + (toContainer ? " to the container" : " to your inventory"));
                    else if (now.m_stack == st.targetStack) Speech.Say("No room");
                    else Speech.Say("Moved some. " + ItemText(now) + " left");
                    return;
            }
        }

        public static void CellSplit(InventoryGrid grid, Vector2i pos)
        {
            var item = grid.GetInventory().GetItemAt(pos.x, pos.y);
            if (item == null) { Speech.Say("Empty"); return; }
            if (item.m_stack < 2) { Speech.Say("Only one, nothing to split"); return; }
            grid.m_onSelected?.Invoke(grid, item, pos, InventoryGrid.Modifier.Split);
        }

        public static string CellDetails(InventoryGrid grid, Vector2i pos)
        {
            var item = grid.GetInventory().GetItemAt(pos.x, pos.y);
            if (item == null) return "Empty";
            return L(item.m_shared.m_name) + ". " + L(item.GetTooltip());
        }

        public static string Summary()
        {
            var p = Player.m_localPlayer;
            if (p == null) return "";
            var sb = new StringBuilder();
            sb.Append("Armor ").Append(Mathf.RoundToInt(p.GetBodyArmor()));
            sb.Append(". Weight ").Append(Mathf.CeilToInt(p.GetInventory().GetTotalWeight()))
              .Append(" of ").Append(Mathf.CeilToInt(p.GetMaxCarryWeight()));
            var c = CurrentContainer;
            if (c != null)
                sb.Append(". ").Append(L(c.GetInventory().GetName())).Append(", weight ").Append(Mathf.CeilToInt(c.GetInventory().GetTotalWeight()));
            string held = HoldingText();
            if (held.Length > 0) sb.Append(". ").Append(held);
            return sb.ToString();
        }

        // ------------------------------------------------------------ sections

        /// <summary>The section (UI group) of the inventory screen a transform belongs to, or -1.</summary>
        public static int SectionOf(Transform t)
        {
            if (Gui == null) return -1;
            for (int i = 0; i < Gui.m_uiGroups.Length; i++)
            {
                var g = Gui.m_uiGroups[i];
                if (g != null && t.IsChildOf(g.transform)) return i;
            }
            return -1;
        }

        public static bool DialogOpen()
        {
            var g = Gui;
            if (g == null) return false;
            return g.IsSkillsPanelOpen || g.IsTextPanelOpen || g.IsTrophisPanelOpen || g.IsAchievementsPanelOpen
                || (g.m_splitDialog != null && g.m_splitDialog.IsActive)
                || (g.m_variantDialog != null && g.m_variantDialog.gameObject.activeSelf);
        }

        public static string SectionName(int i)
        {
            var g = Gui;
            if (g == null || i < 0 || i >= g.m_uiGroups.Length) return "";
            var t = g.m_uiGroups[i].transform;
            if (g.m_playerGrid != null && g.m_playerGrid.transform.IsChildOf(t)) return "Inventory";
            if (g.ContainerGrid != null && g.ContainerGrid.transform.IsChildOf(t))
            {
                var c = CurrentContainer;
                return c != null ? L(c.GetInventory().GetName()) : "Container";
            }
            if (g.m_crafting != null && (t == g.m_crafting || g.m_crafting.IsChildOf(t) || t.IsChildOf(g.m_crafting)))
            {
                var st = Player.m_localPlayer != null ? Player.m_localPlayer.GetCurrentCraftingStation() : null;
                return st != null ? L(st.m_name) + ", level " + st.GetLevel() : "Crafting";
            }
            if (g.m_info != null && (t == g.m_info || g.m_info.IsChildOf(t) || t.IsChildOf(g.m_info))) return "Character";
            return UiText.FromName(t.name);
        }

        public static bool CraftingActive()
        {
            var g = Gui;
            if (g == null || g.m_crafting == null) return false;
            int a = g.ActiveGroup;
            return a >= 0 && a < g.m_uiGroups.Length && g.m_uiGroups[a].transform == g.m_crafting.transform;
        }

        public static void CycleSection(int dir)
        {
            var g = Gui;
            int n = g.m_uiGroups.Length;
            int cur = g.ActiveGroup;
            int next = cur;
            for (int k = 1; k <= n; k++)
            {
                int idx = ((cur + dir * k) % n + n) % n;
                if (idx == 0 && !g.IsContainerOpen()) continue;
                if (!g.m_uiGroups[idx].gameObject.activeInHierarchy) continue;
                next = idx;
                break;
            }
            SetActiveGroupMethod?.Invoke(g, new object[] { next, true });
        }

        public static void SetSection(int index)
        {
            if (Gui != null && Gui.ActiveGroup != index) SetActiveGroupMethod?.Invoke(Gui, new object[] { index, false });
        }

        // ------------------------------------------------------------ crafting

        private static object RecipePairFor(GameObject element)
        {
            if (!(RecipesField?.GetValue(Gui) is IList list)) return null;
            foreach (var pair in list)
            {
                if (Traverse.Create(pair).Property("InterfaceElement").GetValue<GameObject>() == element) return pair;
            }
            return null;
        }

        public static bool IsRecipe(Selectable s) => Open && Gui.m_recipeListRoot != null && s.transform.parent == Gui.m_recipeListRoot;

        public static bool IsCrafting => Gui != null && CraftTimerField != null && (float)CraftTimerField.GetValue(Gui) >= 0f;

        public static string RecipeText(Selectable s, bool details)
        {
            var pair = RecipePairFor(s.gameObject);
            if (pair == null) return null;
            var t = Traverse.Create(pair);
            var recipe = t.Property("Recipe").GetValue<Recipe>();
            var upgrade = t.Property("ItemData").GetValue<ItemDrop.ItemData>();
            var player = Player.m_localPlayer;
            if (recipe == null || player == null) return null;
            int quality = upgrade != null ? upgrade.m_quality + 1 : 1;

            var sb = new StringBuilder(L(recipe.m_item.m_itemData.m_shared.m_name));
            if (recipe.m_amount > 1) sb.Append(" x").Append(recipe.m_amount);
            if (upgrade != null) sb.Append(", upgrade to quality ").Append(quality);
            bool have = player.HaveRequirements(recipe, false, quality) || player.NoCostCheat()
                || (ZoneSystem.instance != null && ZoneSystem.instance.GetGlobalKey(GlobalKeys.NoCraftCost));
            sb.Append(have ? ", can craft" : ", missing materials");

            var station = recipe.GetRequiredStation(quality);
            if (station != null)
            {
                int level = recipe.GetRequiredStationLevel(quality);
                var cur = player.GetCurrentCraftingStation();
                if (cur == null || cur.GetLevel() < level) sb.Append(", needs ").Append(L(station.m_name)).Append(" level ").Append(level);
            }
            sb.Append(". ").Append(Requirements(recipe, quality, player));
            if (details && Gui.m_recipeDecription != null) sb.Append(". ").Append(L(Gui.m_recipeDecription.text));
            return sb.ToString();
        }

        private static string Requirements(Recipe recipe, int quality, Player player)
        {
            var parts = new List<string>();
            foreach (var req in recipe.m_resources)
            {
                if (req.m_resItem == null) continue;
                int need = req.GetAmount(quality);
                if (need <= 0) continue;
                string name = req.m_resItem.m_itemData.m_shared.m_name;
                int got = player.GetInventory().CountItems(name);
                parts.Add(L(name) + " " + need + ", have " + got);
            }
            if (parts.Count == 0) return "No materials needed";
            return (recipe.m_requireOnlyOneIngredient ? "One of: " : "Needs ") + string.Join("; ", parts);
        }

        /// <summary>CraftSearch's recipe search box.</summary>
        public static bool IsRecipeSearch(Selectable s)
            => s != null && s.name == "SearchBarPlus" && Gui != null && s.transform.IsChildOf(Gui.m_crafting);

        /// <summary>"12 recipes" in the crafting list right now.</summary>
        public static string RecipeCount()
        {
            int n = RecipesField?.GetValue(Gui) is IList list ? list.Count : 0;
            return n == 0 ? "No recipes" : n == 1 ? "1 recipe" : n + " recipes";
        }

        /// <summary>The recipe the game has selected, as text, or null.</summary>
        public static string SelectedRecipeText()
        {
            var pair = AccessTools.Field(typeof(InventoryGui), "m_selectedRecipe")?.GetValue(Gui);
            var el = pair != null ? Traverse.Create(pair).Property("InterfaceElement").GetValue<GameObject>() : null;
            var s = el != null ? el.GetComponent<Selectable>() : null;
            return s != null ? RecipeText(s, false) : null;
        }

        public static void Craft()
        {
            if (Gui.m_craftButton == null || !Gui.m_craftButton.gameObject.activeInHierarchy) { Speech.Say("Already crafting"); return; }
            if (!Gui.m_craftButton.interactable)
            {
                var tip = Gui.m_craftButton.GetComponent<UITooltip>();
                string why = tip != null ? L(tip.m_text) : "";
                Speech.Say(why.Length > 0 ? why : "Can't craft");
                return;
            }
            // "Crafting ..." is said by the patch on the game's craft button, for every device.
            CraftPressedMethod?.Invoke(Gui, null);
        }

        // ------------------------------------------------------------ trader

        public static StoreGui Store => StoreGui.instance;

        public static bool IsStoreItem(Selectable s)
            => StoreGui.IsVisible() && Store != null && Store.m_listRoot != null && s.transform.parent == Store.m_listRoot;

        public static string StoreItemText(Selectable s)
        {
            var name = s.transform.Find("name")?.GetComponent<TMP_Text>();
            var price = UiFind(s.transform, "price");
            int coins = Coins();
            int cost = 0;
            int.TryParse(price != null ? price.text : "", out cost);
            string r = (name != null ? L(name.text) : UiText.Label(s)) + ", " + cost + " coins";
            if (cost > coins) r += ", can't afford";
            return r;
        }

        public static int Coins()
        {
            var t = Store != null ? Store.m_coinText : null;
            int.TryParse(t != null ? t.text : "", out int c);
            return c;
        }

        public static void Buy()
        {
            if (Store.m_buyButton == null || !Store.m_buyButton.interactable)
            {
                var tip = Store.m_buyButton != null ? Store.m_buyButton.GetComponent<UITooltip>() : null;
                string why = tip != null ? L(tip.m_text) : "";
                Speech.Say(why.Length > 0 ? why : "Can't buy");
                return;
            }
            int before = Coins();
            StoreBuyMethod?.Invoke(Store, null);
            Speech.Say("Bought. " + (before - CoinsNow()) + " coins spent");
        }

        private static int CoinsNow()
        {
            var p = Player.m_localPlayer;
            if (p == null || Store == null || Store.m_coinPrefab == null) return Coins();
            return p.GetInventory().CountItems(Store.m_coinPrefab.m_itemData.m_shared.m_name);
        }

        private static TMP_Text UiFind(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<TMP_Text>(true))
                if (t.name == name) return t;
            return null;
        }

        // ------------------------------------------------------------ skills, compendium

        public static string SkillText(Selectable s)
        {
            var dlg = Gui != null ? Gui.m_skillsDialog : null;
            if (dlg == null || !dlg.gameObject.activeInHierarchy || !s.transform.IsChildOf(dlg.transform)) return null;
            var elements = SkillElementsField?.GetValue(dlg) as List<GameObject>;
            GameObject el = null;
            for (Transform p = s.transform; p != null && p != dlg.transform; p = p.parent)
                if (elements != null && elements.Contains(p.gameObject)) { el = p.gameObject; break; }
            if (el == null) return null;
            string name = L(UiFind(el.transform, "name")?.text);
            string level = L(UiFind(el.transform, "leveltext")?.text);
            var bonus = UiFind(el.transform, "bonustext");
            var sb = new StringBuilder(name).Append(", level ").Append(level);
            if (bonus != null && bonus.gameObject.activeInHierarchy && L(bonus.text).Length > 0) sb.Append(" ").Append(L(bonus.text));
            var player = Player.m_localPlayer;
            int index = elements.IndexOf(el);
            if (player != null)
            {
                var list = player.GetSkills().GetSkillList();
                if (index >= 0 && index < list.Count)
                    sb.Append(", ").Append(Mathf.RoundToInt(list[index].GetLevelPercentage() * 100f)).Append(" percent to next level");
            }
            return sb.ToString();
        }

        public static bool IsTextsEntry(Selectable s)
        {
            var dlg = Gui != null ? Gui.m_textsDialog : null;
            return dlg != null && dlg.gameObject.activeInHierarchy && dlg.m_listRoot != null && s.transform.parent == dlg.m_listRoot;
        }

        public static string ShownText()
        {
            var dlg = Gui.m_textsDialog;
            return L(dlg.m_textAreaTopic != null ? dlg.m_textAreaTopic.text : "") + ". " + L(dlg.m_textArea != null ? dlg.m_textArea.text : "");
        }

        public static string SplitValue(Slider sl)
        {
            var dlg = Gui != null ? Gui.m_splitDialog : null;
            if (dlg == null || dlg.m_splitSlider != sl) return null;
            var t = SplitAmountField?.GetValue(dlg) as TMP_Text;
            return t != null ? L(t.text) : Mathf.RoundToInt(sl.value).ToString();
        }

        // ------------------------------------------------------------ hooks into the generic reader

        /// <summary>Whole announcement for controls these menus explain better than the generic rules.</summary>
        public static string Describe(Selectable s, int index, int count)
        {
            string pos = count > 1 && index >= 0 ? ", " + (index + 1) + " of " + count : "";
            if (IsCell(s, out var grid, out var p)) return CellText(grid, p);
            if (IsRecipe(s)) { string r = RecipeText(s, false); if (r != null) return r + pos; }
            if (IsStoreItem(s)) return StoreItemText(s) + pos;
            string skill = SkillText(s);
            if (skill != null) return skill + pos;
            if (s is Slider sl && SplitValue(sl) is string v) return "Split amount, slider, " + v;
            if (Gui != null && (s == Gui.m_tabCraft || s == Gui.m_tabUpgrade))
                return UiText.Label(s) + ", tab" + (s.interactable ? "" : ", selected") + pos;
            return null;
        }

        /// <summary>F1 text for these controls, or null.</summary>
        public static string Details(Selectable s)
        {
            if (IsCell(s, out var grid, out var p)) return CellDetails(grid, p);
            if (IsRecipe(s)) return RecipeText(s, true);
            if (IsTextsEntry(s)) return ShownText();
            return null;
        }

        /// <summary>
        /// Focusing an entry of a list whose click only selects it (recipes, trader items, compendium topics)
        /// selects it, the way the gamepad does, so the details beside the list match.
        /// </summary>
        public static void OnFocused(Selectable s)
        {
            if (IsRecipe(s) || IsStoreItem(s) || IsTextsEntry(s))
            {
                if (s is Button b && b.interactable) b.onClick.Invoke();
            }
        }

        /// <summary>Enter on one of these controls. Returns false to let the generic reader press it.</summary>
        public static bool Activate(Selectable s)
        {
            if (IsCell(s, out var grid, out var p)) { CellSelect(grid, p); return true; }
            if (IsRecipe(s)) { OnFocused(s); Craft(); return true; }
            if (IsStoreItem(s)) { OnFocused(s); Buy(); return true; }
            if (IsTextsEntry(s)) { OnFocused(s); Speech.Say(ShownText()); return true; }
            return false;
        }
    }
}
