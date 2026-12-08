using System;
using System.IO;

namespace ValheimAccess
{
    /// <summary>
    /// Log at %LOCALAPPDATA%\Valheim Access\valheimaccess.log, with the previous two sessions kept.
    /// If that file can't be opened (another program holds it), a file named after the session is
    /// used instead, and the problem goes to BepInEx's own log.
    /// </summary>
    internal static class Log
    {
        private static StreamWriter writer;
        public static string Dir { get; private set; }
        public static string FilePath { get; private set; }
        public static BepInEx.Logging.ManualLogSource Bep;

        public static void Init()
        {
            try
            {
                Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Valheim Access");
                Directory.CreateDirectory(Dir);
            }
            catch (Exception e)
            {
                Bep?.LogError("Valheim Access: no log folder: " + e.Message);
                return;
            }
            string file = Path.Combine(Dir, "valheimaccess.log");
            Try(() => File.Copy(Path.Combine(Dir, "valheimaccess-previous.log"), Path.Combine(Dir, "valheimaccess-previous2.log"), true), "keep previous2");
            Try(() => File.Copy(file, Path.Combine(Dir, "valheimaccess-previous.log"), true), "keep previous");
            writer = Open(file) ?? Open(Path.Combine(Dir, "valheimaccess-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log"));
            if (writer == null) Bep?.LogError("Valheim Access: could not open any log file in " + Dir);
            else Bep?.LogInfo("Valheim Access log: " + FilePath);
        }

        private static void Try(Action a, string what)
        {
            try { a(); }
            catch (FileNotFoundException) { }
            catch (Exception e) { Bep?.LogWarning("Valheim Access log (" + what + "): " + e.Message); }
        }

        private static StreamWriter Open(string path)
        {
            try
            {
                var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                FilePath = path;
                return new StreamWriter(fs) { AutoFlush = true };
            }
            catch (Exception e)
            {
                Bep?.LogWarning("Valheim Access log: can't open " + path + ": " + e.Message);
                return null;
            }
        }

        public static void Write(string line)
        {
            try { writer?.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + line); }
            catch { }
        }
    }
}
