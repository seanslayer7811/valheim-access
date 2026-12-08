using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimAccess
{
    /// <summary>The build menu (the hammer's piece selection): categories, search, and the pieces.</summary>
    internal static class BuildAccess
    {
        public static BuildUi Ui => Hud.instance != null ? Hud.instance.m_buildUi : null;

        public static bool Open => Ui != null && Hud.IsPieceSelectionVisible();

        public static bool InBuildMenu(Selectable s) => Ui != null && s.transform.IsChildOf(Ui.transform);

        private static string L(string s) => UiText.Clean(s);

        public static string PieceText(Piece piece, bool details)
        {
            var player = Player.m_localPlayer;
            var sb = new StringBuilder(L(piece.m_name));
            if (piece.m_isUpgrade) sb.Append(", upgrade");
            if (Ui != null && Ui.IsFavoritePiece(piece)) sb.Append(", favorite");
            if (player != null)
            {
                var station = piece.m_craftingStation;
                if (station != null && CraftingStation.HaveBuildStationInRange(station.m_name, player.transform.position) == null)
                    sb.Append(", needs a ").Append(L(station.m_name)).Append(" nearby");
                else
                    sb.Append(player.HaveRequirements(piece, Player.RequirementMode.CanBuild) ? ", can build" : ", missing materials");
                sb.Append(". ").Append(Requirements(piece, player));
            }
            if (details && !string.IsNullOrEmpty(piece.m_description)) sb.Append(". ").Append(L(piece.m_description));
            return sb.ToString();
        }

        private static string Requirements(Piece piece, Player player)
        {
            var parts = new List<string>();
            foreach (var req in piece.m_resources)
            {
                if (req.m_resItem == null || req.m_amount <= 0) continue;
                string name = req.m_resItem.m_itemData.m_shared.m_name;
                parts.Add(L(name) + " " + req.m_amount + ", have " + player.GetInventory().CountItems(name));
            }
            return parts.Count == 0 ? "No materials needed" : "Needs " + string.Join("; ", parts);
        }

        /// <summary>"3 of 40" among the pieces (or the categories) alone, not every control in the menu.</summary>
        private static string Position<T>(Selectable s, System.Func<T, bool> counts) where T : Component
        {
            if (Ui == null) return "";
            int i = 0, at = -1;
            foreach (var c in Ui.GetComponentsInChildren<T>(false))
            {
                if (!counts(c)) continue;
                if (c.gameObject == s.gameObject) at = i;
                i++;
            }
            return at >= 0 && i > 1 ? ", " + (at + 1) + " of " + i : "";
        }

        public static string Describe(Selectable s, int index, int count)
        {
            if (!InBuildMenu(s)) return null;
            var pb = s.GetComponent<BuildUiPieceButton>();
            if (pb != null && pb.Piece != null) return PieceText(pb.Piece, false) + Position<BuildUiPieceButton>(s, b => b.Piece != null);
            var tag = s.GetComponent<BuildUiTagButton>();
            string pos = Position<BuildUiTagButton>(s, t => true);
            if (tag != null)
            {
                string name = L(tag.CurrentText);
                if (name.Length == 0) name = L(tag.m_displayName);
                if (tag.m_tagId == BuildUiTagButton.c_FavoriteTagIdTemp && name.Length == 0) name = "New favorites category";
                bool on = UiText.HasActiveChild(tag.transform, "toggled") || UiText.HasActiveChild(tag.transform, "selected")
                          || (ToggledField?.GetValue(tag) is GameObject g && g.activeSelf);
                return name + ", category" + (on ? ", selected" : "") + pos;
            }
            // The search field and anything else: plain description, without the menu-wide count.
            return UiText.Describe(s, -1, 0);
        }

        private static readonly System.Reflection.FieldInfo ToggledField = AccessTools.Field(typeof(BuildUiTagButton), "m_toggledOnObject");
        private static readonly System.Reflection.FieldInfo SearchField = AccessTools.Field(typeof(BuildUi), "m_searchField");

        public static string Details(Selectable s)
        {
            if (!InBuildMenu(s)) return null;
            var pb = s.GetComponent<BuildUiPieceButton>();
            return pb != null && pb.Piece != null ? PieceText(pb.Piece, true) : null;
        }

        public static string SpecialLabel(Selectable s)
        {
            if (!InBuildMenu(s)) return null;
            if (SearchField?.GetValue(Ui) is Selectable f && f == s) return "Search pieces";
            return null;
        }

        /// <summary>Number of pieces in the list right now, for the search.</summary>
        public static string PieceCount()
        {
            if (Ui == null) return "";
            int n = 0;
            foreach (var pb in Ui.GetComponentsInChildren<BuildUiPieceButton>(false)) if (pb.Piece != null) n++;
            return n == 0 ? "No pieces" : n == 1 ? "1 piece" : n + " pieces";
        }

        public static bool IsPieceSearch(Selectable s) => SearchField?.GetValue(Ui) is Selectable f && f == s;

        // ------------------------------------------------------------ placing a piece

        private static readonly System.Reflection.FieldInfo StatusField = AccessTools.Field(typeof(Player), "m_placementStatus");
        private static readonly System.Reflection.FieldInfo GhostField = AccessTools.Field(typeof(Player), "m_placementGhost");
        private static int lastStatus = -1, pendingStatus = -1;
        private static float pendingSince;

        /// <summary>
        /// With a piece chosen, the game colours its preview green or red. Say which, and why not,
        /// whenever it changes and stays that way for a moment.
        /// </summary>
        public static void WatchPlacement()
        {
            var p = Player.m_localPlayer;
            if (p == null || Open || StatusField == null || !p.InPlaceMode() || !(GhostField?.GetValue(p) is GameObject ghost) || !ghost.activeSelf)
            {
                lastStatus = pendingStatus = -1;
                return;
            }
            int st = (int)StatusField.GetValue(p);
            if (st != pendingStatus) { pendingStatus = st; pendingSince = Time.unscaledTime; return; }
            if (st == lastStatus || Time.unscaledTime - pendingSince < 0.4f) return;
            lastStatus = st;
            Speech.Say(StatusText((Player.PlacementStatus)st), interrupt: false);
        }

        private static string StatusText(Player.PlacementStatus s)
        {
            switch (s)
            {
                case Player.PlacementStatus.Valid: return "Can place here";
                case Player.PlacementStatus.BlockedbyPlayer: return "Can't place, blocked";
                case Player.PlacementStatus.NoBuildZone: return "Can't place, no build zone";
                case Player.PlacementStatus.PrivateZone: return "Can't place, private area";
                case Player.PlacementStatus.MoreSpace: return "Can't place, needs more space";
                case Player.PlacementStatus.NoTeleportArea: return "Can't place, too close to a teleport-blocking area";
                case Player.PlacementStatus.ExtensionMissingStation: return "Can't place, needs its crafting station nearby";
                case Player.PlacementStatus.WrongBiome: return "Can't place, wrong biome";
                case Player.PlacementStatus.NeedCultivated: return "Can't place, needs cultivated ground";
                case Player.PlacementStatus.NeedDirt: return "Can't place, needs dirt";
                case Player.PlacementStatus.NotInDungeon: return "Can't place in a dungeon";
                case Player.PlacementStatus.DeepSnow: return "Can't place, snow too deep";
                case Player.PlacementStatus.NoSnow: return "Can't place, needs snow";
                default: return "Can't place here";
            }
        }
    }

    [HarmonyPatch]
    internal static class BuildPatches
    {
        // Choosing a piece closes the menu; say what you'll be placing.
        [HarmonyPatch(typeof(BuildUi), nameof(BuildUi.OnSelectPiece))]
        [HarmonyPostfix]
        private static void Selected(Piece piece)
        {
            if (piece != null) Speech.Say("Selected " + UiText.Clean(piece.m_name));
        }
    }
}
