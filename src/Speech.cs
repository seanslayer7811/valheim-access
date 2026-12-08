using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ValheimAccess
{
    /// <summary>Speaks through NVDA's controller client. Everything spoken also goes to the log.</summary>
    internal static class Speech
    {
        [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryW(string path);

        [DllImport("nvdaControllerClient", CharSet = CharSet.Unicode)]
        private static extern int nvdaController_speakText(string text);

        [DllImport("nvdaControllerClient")]
        private static extern int nvdaController_cancelSpeech();

        [DllImport("nvdaControllerClient")]
        private static extern int nvdaController_testIfRunning();

        private static bool loaded;
        private static string lastText = "";
        private static float lastTime;

        public static void Init(string pluginDir)
        {
            string path = Path.Combine(pluginDir, "nvdaControllerClient.dll");
            if (!File.Exists(path))
            {
                Log.Write("ERROR nvdaControllerClient.dll not found at " + path);
                return;
            }
            loaded = LoadLibraryW(path) != IntPtr.Zero;
            Log.Write(loaded ? "NVDA client loaded" : "ERROR could not load " + path + " error " + Marshal.GetLastWin32Error());
            if (loaded)
            {
                try { Log.Write("NVDA running: " + (nvdaController_testIfRunning() == 0)); }
                catch (Exception e) { Log.Write("ERROR NVDA test: " + e.Message); }
            }
        }

        /// <summary>Speak text. interrupt=true stops what is being said first.</summary>
        public static void Say(string text, bool interrupt = true)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            text = text.Trim();
            float now = UnityEngine.Time.realtimeSinceStartup;
            // The same text twice within a short time is almost always a double event.
            if (text == lastText && now - lastTime < 0.15f) return;
            lastText = text;
            lastTime = now;
            Log.Write("SPOKEN " + text);
            if (!loaded) return;
            try
            {
                if (interrupt) nvdaController_cancelSpeech();
                nvdaController_speakText(text);
            }
            catch (Exception e)
            {
                Log.Write("ERROR speak: " + e.Message);
            }
        }

        public static void Stop()
        {
            if (!loaded) return;
            try { nvdaController_cancelSpeech(); } catch { }
        }
    }
}
