using HarmonyLib;
using UnityEngine;

namespace ValheimAccess
{
    /// <summary>
    /// Keys the mod uses in a menu never reach the game: ZInput reports them as not pressed.
    /// </summary>
    [HarmonyPatch]
    internal static class ZInputPatches
    {
        [HarmonyPatch(typeof(ZInput), nameof(ZInput.GetKeyDown))]
        [HarmonyPrefix]
        private static bool GetKeyDown(KeyCode key, ref bool __result) => Pass(key, ref __result);

        [HarmonyPatch(typeof(ZInput), nameof(ZInput.GetKey))]
        [HarmonyPrefix]
        private static bool GetKey(KeyCode key, ref bool __result) => Pass(key, ref __result);

        [HarmonyPatch(typeof(ZInput), nameof(ZInput.GetKeyUp))]
        [HarmonyPrefix]
        private static bool GetKeyUp(KeyCode key, ref bool __result) => Pass(key, ref __result);

        // GetKeyDown and friends are small enough for Mono to inline into their callers, which
        // skips the prefixes above. This is the method they all call, too big to be inlined.
        [HarmonyPatch(typeof(ZInput), "TryGetKeyStateLowLevel")]
        [HarmonyPrefix]
        private static bool LowLevel(KeyCode keyCode, ref bool __result) => Pass(keyCode, ref __result);

        private static bool Pass(KeyCode key, ref bool result)
        {
            if (MenuReader.IsBlocked(key))
            {
                result = false;
                return false;
            }
            return true;
        }
    }

    /// <summary>Things the generic reader can't see by itself.</summary>
    [HarmonyPatch]
    internal static class GamePatches
    {
        // Character selection: the left and right arrows change the shown character.
        [HarmonyPatch(typeof(FejdStartup), nameof(FejdStartup.OnCharacterLeft))]
        [HarmonyPostfix]
        private static void CharacterLeft(FejdStartup __instance) => SayCharacter(__instance);

        [HarmonyPatch(typeof(FejdStartup), nameof(FejdStartup.OnCharacterRight))]
        [HarmonyPostfix]
        private static void CharacterRight(FejdStartup __instance) => SayCharacter(__instance);

        private static void SayCharacter(FejdStartup f)
        {
            if (f.m_csName != null) Speech.Say(UiText.Clean(f.m_csName.text));
        }
    }

    [HarmonyPatch]
    internal static class CraftingPatches
    {
        // The craft button, pressed by Enter, A on a controller, or a click: say what started.
        [HarmonyPatch(typeof(InventoryGui), "OnCraftPressed")]
        [HarmonyPostfix]
        private static void CraftPressed(InventoryGui __instance)
        {
            if (!InventoryAccess.IsCrafting) return;
            var recipe = Traverse.Create(__instance).Field("m_craftRecipe").GetValue<Recipe>();
            var upgrade = Traverse.Create(__instance).Field("m_craftUpgradeItem").GetValue<ItemDrop.ItemData>();
            string name = recipe != null ? UiText.Clean(recipe.m_item.m_itemData.m_shared.m_name) : "";
            Speech.Say((upgrade != null ? "Upgrading " : "Crafting ") + name);
        }

        // Crafting finishes a couple of seconds after the button press.
        [HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
        [HarmonyPrefix]
        private static void CraftingStart(InventoryGui __instance, out string __state)
        {
            __state = null;
            var recipe = Traverse.Create(__instance).Field("m_craftRecipe").GetValue<Recipe>();
            var upgrade = Traverse.Create(__instance).Field("m_craftUpgradeItem").GetValue<ItemDrop.ItemData>();
            if (recipe == null) return;
            string name = UiText.Clean(recipe.m_item.m_itemData.m_shared.m_name);
            __state = upgrade != null ? "Upgraded " + name + " to quality " + (upgrade.m_quality + 1) : "Crafted " + name;
        }

        [HarmonyPatch(typeof(InventoryGui), "DoCrafting")]
        [HarmonyPostfix]
        private static void CraftingDone(string __state)
        {
            if (__state != null) Speech.Say(__state, interrupt: false);
        }
    }

    /// <summary>
    /// With a gamepad the game moves through these lists itself, without selecting anything,
    /// so the generic reader hears nothing. Speak the entry when the gamepad changes it.
    /// </summary>
    [HarmonyPatch]
    internal static class GamepadListPatches
    {
        private static object lastRecipe, lastStore;
        private static int lastText = -1;

        private static int lastOpenFrame = -10;

        [HarmonyPatch(typeof(InventoryGui), nameof(InventoryGui.Show))]
        [HarmonyPrefix]
        private static void Opening() => lastOpenFrame = Time.frameCount;

        [HarmonyPatch(typeof(InventoryGui), "SetRecipe")]
        [HarmonyPostfix]
        private static void Recipe(InventoryGui __instance, int index)
        {
            // Only while you are in the crafting section: the game also sets a recipe when the inventory opens.
            if (!MenuReader.GamepadInUse() || index < 0 || !InventoryAccess.CraftingActive()) return;
            var list = Traverse.Create(__instance).Field("m_availableRecipes").GetValue<System.Collections.IList>();
            if (list == null || index >= list.Count) return;
            var el = Traverse.Create(list[index]).Property("InterfaceElement").GetValue<UnityEngine.GameObject>();
            if (el == null || el == lastRecipe as UnityEngine.GameObject) return;
            lastRecipe = el;
            var s = el.GetComponent<UnityEngine.UI.Selectable>();
            string text = s != null ? InventoryAccess.RecipeText(s, false) : null;
            if (text != null) Speech.Say(text + ", " + (index + 1) + " of " + list.Count);
        }

        // Bumpers switching tabs (Start Game / Join Game, the server list, Settings): say the tab.
        [HarmonyPatch(typeof(TabHandler), nameof(TabHandler.SetActiveTab), new[] { typeof(int), typeof(bool), typeof(bool) })]
        [HarmonyPostfix]
        private static void Tab(TabHandler __instance, int index)
        {
            if (!MenuReader.GamepadInUse() || index < 0 || index >= __instance.m_tabs.Count) return;
            // Hidden menus set up their tabs too (the build menu as you enter a world): only say visible ones.
            if (!__instance.isActiveAndEnabled) return;
            if (Hud.instance != null && __instance.transform.IsChildOf(Hud.instance.transform) && !Hud.IsPieceSelectionVisible()) return;
            if (__instance.GetComponentInParent<BuildUi>(true) != null && !BuildAccess.Open) return;
            var b = __instance.m_tabs[index].m_button;
            if (b != null) MenuReader.PrefixNext(UiText.Label(b) + " tab");
        }

        // Bumpers into the crafting section: nothing gets selected there, so say where you are.
        [HarmonyPatch(typeof(InventoryGui), "SetActiveGroup", new[] { typeof(int), typeof(bool) })]
        [HarmonyPostfix]
        private static void Section(InventoryGui __instance, int index)
        {
            if (!MenuReader.GamepadInUse() || !InventoryGui.IsVisible() || __instance.m_crafting == null) return;
            if (index < 0 || index >= __instance.m_uiGroups.Length || __instance.m_uiGroups[index].transform != __instance.m_crafting.transform) return;
            // Opening the inventory also sets the group; only a switch while it is open is said.
            if (Time.frameCount - lastOpenFrame <= 2) return;
            // The Craft and Upgrade tabs switch here before the game refills the list: count it a moment later.
            MenuReader.SayLater(0.1f, () =>
            {
                if (!InventoryGui.IsVisible() || !InventoryAccess.CraftingActive()) return;
                var pair = Traverse.Create(__instance).Field("m_selectedRecipe").GetValue();
                var el = pair != null ? Traverse.Create(pair).Property("InterfaceElement").GetValue<UnityEngine.GameObject>() : null;
                lastRecipe = el;
                // The list, then the recipe the game has picked (if any); up and down move through it.
                string recipe = InventoryAccess.SelectedRecipeText();
                Speech.Say(InventoryAccess.SectionName(index) + ", " + InventoryAccess.RecipeCount() + (recipe != null ? ". " + recipe : ""));
            });
        }

        [HarmonyPatch(typeof(StoreGui), "SelectItem")]
        [HarmonyPostfix]
        private static void StoreItem(StoreGui __instance, int index)
        {
            if (!MenuReader.GamepadInUse() || index < 0) return;
            var list = Traverse.Create(__instance).Field("m_itemList").GetValue<System.Collections.Generic.List<UnityEngine.GameObject>>();
            if (list == null || index >= list.Count || list[index] == lastStore as UnityEngine.GameObject) return;
            lastStore = list[index];
            var s = list[index].GetComponent<UnityEngine.UI.Selectable>();
            if (s != null) Speech.Say(InventoryAccess.StoreItemText(s) + ", " + (index + 1) + " of " + list.Count);
        }

        [HarmonyPatch(typeof(TextsDialog), "ShowText", new[] { typeof(int) })]
        [HarmonyPostfix]
        private static void Text(TextsDialog __instance, int i)
        {
            if (!MenuReader.GamepadInUse() || i == lastText) return;
            lastText = i;
            Speech.Say(InventoryAccess.ShownText());
        }
    }

    /// <summary>Says what happened to an item, whichever device did it.</summary>
    [HarmonyPatch]
    internal static class ItemActionPatches
    {
        [HarmonyPatch(typeof(InventoryGui), "OnSelectedItem")]
        [HarmonyPrefix]
        private static void SelectedBefore(ItemDrop.ItemData item, out InventoryAccess.ActionState __state)
            => __state = InventoryAccess.BeforeAction(item);

        [HarmonyPatch(typeof(InventoryGui), "OnSelectedItem")]
        [HarmonyPostfix]
        private static void SelectedAfter(InventoryGrid grid, Vector2i pos, InventoryGrid.Modifier mod, InventoryAccess.ActionState __state)
        {
            try { InventoryAccess.AfterAction(__state, grid, pos, mod); }
            catch (System.Exception e) { Log.Write("ERROR item action: " + e.Message); }
        }

        // Using an item (eat, equip, unequip): read the slot again once the game has done it.
        [HarmonyPatch(typeof(InventoryGui), "OnRightClickItem")]
        [HarmonyPostfix]
        private static void Used(InventoryGrid grid, ItemDrop.ItemData item, Vector2i pos)
        {
            if (item == null) return;
            MenuReader.SayLater(0.3f, () =>
            {
                var now = grid.GetInventory().GetItemAt(pos.x, pos.y);
                Speech.Say(now == null ? "Used " + UiText.Clean(item.m_shared.m_name) : InventoryAccess.ItemText(now));
            });
        }
    }

    [HarmonyPatch]
    internal static class MessagePatches
    {
        // The game's messages: centre of the screen ("Inventory full"), top left (pickups), unlocks, biomes.
        [HarmonyPatch(typeof(MessageHud), nameof(MessageHud.ShowMessage))]
        [HarmonyPostfix]
        private static void Message(string text, int amount)
        {
            string s = UiText.Clean(text);
            if (s.Length == 0) return;
            if (amount > 1) s += " x" + amount;
            Speech.Say(s, interrupt: false);
        }

        [HarmonyPatch(typeof(MessageHud), nameof(MessageHud.QueueUnlockMsg))]
        [HarmonyPostfix]
        private static void Unlock(string topic, string description)
        {
            Speech.Say(UiText.Clean(topic) + ": " + UiText.Clean(description), interrupt: false);
        }

        [HarmonyPatch(typeof(MessageHud), nameof(MessageHud.ShowBiomeFoundMsg))]
        [HarmonyPostfix]
        private static void Biome(string text)
        {
            Speech.Say(UiText.Clean(text), interrupt: false);
        }
    }
}
