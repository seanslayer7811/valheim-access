using System.Collections.Generic;
using System.Text;
using GUIFramework;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ValheimAccess
{
    /// <summary>Join Game: the server list, the password prompt and the connecting message.</summary>
    internal static class JoinAccess
    {
        private static ServerListGui ListOf(Selectable s)
        {
            var gui = s.GetComponentInParent<ServerListGui>();
            return gui != null && gui.m_serverListRoot != null && s.transform.parent == gui.m_serverListRoot ? gui : null;
        }

        public static bool IsServer(Selectable s) => ListOf(s) != null;

        private static string Text(Transform root, string child)
        {
            var t = root.Find(child);
            var tmp = t != null && t.gameObject.activeInHierarchy ? t.GetComponent<TMP_Text>() : null;
            return tmp != null ? UiText.Clean(tmp.text) : "";
        }

        private static bool Shown(Transform root, string child)
        {
            var t = root.Find(child);
            return t != null && t.gameObject.activeSelf;
        }

        /// <summary>A server entry as a sighted player sees it: name, status icon, players, lock icon, version, modifiers.</summary>
        public static string ServerText(Selectable s)
        {
            var gui = ListOf(s);
            if (gui == null) return null;
            var t = s.transform;
            var sb = new StringBuilder(Text(t, "name"));

            var status = t.Find("status")?.GetComponent<Image>();
            if (status != null && status.sprite != null)
            {
                var icons = Traverse.Create(gui).Field("m_connectIcons").GetValue<ConnectIcons>();
                if (status.sprite == icons.m_success) sb.Append(", online");
                else if (status.sprite == icons.m_failed) sb.Append(", offline");
                else if (status.sprite == icons.m_trying) sb.Append(", checking");
            }
            string players = Text(t, "players");
            if (players.Length > 0) sb.Append(", ").Append(players.Replace(" / ", " of ")).Append(" players");
            if (Shown(t, "Private")) sb.Append(", password");
            if (Shown(t, "PVP")) sb.Append(", player versus player");
            if (Shown(t, "crossplay")) sb.Append(", crossplay");
            string version = Text(t, "version");
            if (version.Length > 0) sb.Append(", version ").Append(version);
            string modifiers = Text(t, "modifiers");
            if (modifiers.Length > 0) sb.Append(", ").Append(modifiers);
            if (Shown(t, "selected")) sb.Append(", selected");
            return sb.ToString();
        }

        /// <summary>Moving onto a server selects it, as the controller does; Connect then joins it.</summary>
        public static void OnFocused(Selectable s)
        {
            if (ListOf(s) != null && !Shown(s.transform, "selected") && s is Button b) b.onClick.Invoke();
        }

        /// <summary>Enter on a server connects to it. Enter on Connect with nothing selected says so.</summary>
        public static bool Activate(Selectable s)
        {
            var listGui = s.GetComponentInParent<ServerListGui>();
            if (listGui != null && s == listGui.m_joinGameButton && !s.interactable)
            {
                Speech.Say("Select a server first");
                return true;
            }
            var gui = ListOf(s);
            if (gui == null) return false;
            if (!Shown(s.transform, "selected")) ((Button)s).onClick.Invoke();
            MenuReader.SayLater(0.1f, () =>
            {
                var join = gui.m_joinGameButton;
                if (join == null || !join.interactable) { Speech.Say("Can't connect to this server"); return; }
                Speech.Say("Connecting to " + Text(s.transform, "name"));
                join.onClick.Invoke();
            });
            return true;
        }

        public static string SpecialLabel(Selectable s)
        {
            var gui = s.GetComponentInParent<ServerListGui>();
            if (gui == null) return null;
            if (s == gui.m_filterInputField) return "Filter servers";
            if (s == gui.m_addServerTextInput) return "Server address";
            if (s == gui.m_serverRefreshButton) return "Refresh";
            return null;
        }

        public static string Describe(Selectable s, int index, int count)
        {
            string text = ServerText(s);
            if (text == null) return null;
            return text + (count > 1 && index >= 0 ? ", " + (index + 1) + " of " + count : "");
        }

        // ------------------------------------------------------------ password and connecting

        private static bool passwordShown, connectingShown;
        private static float passwordLostSince = -1;

        public static bool InPasswordDialog => ZNet.instance != null && ZNet.instance.InPasswordDialog();

        public static GuiInputField PasswordField
            => ZNet.instance != null && ZNet.instance.m_passwordDialog != null ? ZNet.instance.m_passwordDialog.GetComponentInChildren<GuiInputField>() : null;

        /// <summary>Called every frame.</summary>
        public static void Watch(bool keyboard)
        {
            var net = ZNet.instance;
            bool connecting = net != null && net.m_connectingDialog != null && net.m_connectingDialog.gameObject.activeInHierarchy;
            if (connecting && !connectingShown) Speech.Say("Connecting");
            connectingShown = connecting;

            bool pw = InPasswordDialog;
            if (pw && !passwordShown) passwordLostSince = -1;
            passwordShown = pw;
            if (!pw || !keyboard) return;

            // The game puts you in the field to type. If it drops out (a stray key, the controller),
            // put it back, so typing always goes into the password.
            var f = PasswordField;
            if (f == null || f.isFocused) { passwordLostSince = -1; return; }
            if (passwordLostSince < 0) { passwordLostSince = Time.unscaledTime; return; }
            if (Time.unscaledTime - passwordLostSince > 0.3f)
            {
                f.ActivateInputField();
                passwordLostSince = -1;
            }
        }
    }
}
