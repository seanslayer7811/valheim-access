using HarmonyLib;

namespace ValheimAccess
{
    /// <summary>The hotbar: say the slot the controller moves to, and what using a slot did.</summary>
    [HarmonyPatch]
    internal static class HotbarPatches
    {
        private static readonly System.Reflection.FieldInfo SelectedField = AccessTools.Field(typeof(HotkeyBar), "m_selected");
        private static readonly System.Reflection.FieldInfo ElementsField = AccessTools.Field(typeof(HotkeyBar), "m_elements");

        public static string SlotText(int index)
        {
            var player = Player.m_localPlayer;
            if (player == null) return "";
            // The game's hotbar only reaches to the last slot with something in it; with nothing on
            // the hotbar its selection is -1.
            if (index < 0) return "Hotbar is empty";
            var item = player.GetInventory().GetItemAt(index, 0);
            return "Hotbar " + (index + 1) + ", " + (item == null ? "empty" : InventoryAccess.ItemText(item));
        }

        // Cycling with the controller (the hotbar buttons): say the newly selected slot.
        [HarmonyPatch(typeof(HotkeyBar), "Update")]
        [HarmonyPrefix]
        private static void Before(HotkeyBar __instance, out int __state)
            => __state = SelectedField != null ? (int)SelectedField.GetValue(__instance) : -1;

        [HarmonyPatch(typeof(HotkeyBar), "Update")]
        [HarmonyPostfix]
        private static void After(HotkeyBar __instance, int __state)
        {
            if (SelectedField == null || __state < 0) return;
            // The game ignores the hotbar buttons while a menu is open (the d-pad works the menu then).
            if (InventoryGui.IsVisible() || Menu.IsVisible() || Hud.IsPieceSelectionVisible() || StoreGui.IsVisible() || Minimap.IsOpen()) return;
            int now = (int)SelectedField.GetValue(__instance);
            bool pressed = ZInput.GetButtonDown("JoyHotbarLeft") || ZInput.GetButtonDown("JoyHotbarRight");
            // With nothing on the hotbar the game's selection flips between -1 and 0; it's simply empty.
            if ((ElementsField?.GetValue(__instance) as System.Collections.IList)?.Count == 0)
            {
                if (pressed || now != __state) Speech.Say("Hotbar is empty");
                return;
            }
            if (now != __state) Speech.Say(SlotText(now));
        }

        // Using a slot (1 to 8, or the controller's use button): say what it did once the game has done it.
        [HarmonyPatch(typeof(Player), nameof(Player.UseHotbarItem))]
        [HarmonyPostfix]
        private static void Used(int index)
        {
            var player = Player.m_localPlayer;
            if (player == null) return;
            var item = player.GetInventory().GetItemAt(index - 1, 0);
            if (item == null) { Speech.Say("Hotbar " + index + ", empty"); return; }
            string name = UiText.Clean(item.m_shared.m_name);
            MenuReader.SayLater(0.4f, () =>
            {
                var now = player.GetInventory().GetItemAt(index - 1, 0);
                if (now == null) Speech.Say("Used " + name);
                else Speech.Say(name + (player.IsItemEquiped(now) ? ", equipped" : player.IsEquipActionQueued(now) ? ", equipping" : ", not equipped"));
            });
        }
    }
}
