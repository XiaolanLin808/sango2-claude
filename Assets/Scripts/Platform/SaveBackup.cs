using System.IO;
using UnityEngine;

namespace Sango2.Platform
{
    /// <summary>
    /// Backup copy of the saves in a folder the player picks in the Files app (iOS), so the saves survive deleting
    /// the app. Native side: Assets/Plugins/iOS/Sango2Backup.mm. Elsewhere (Editor, Windows) every call does nothing.
    /// The game never reads from the folder while playing: saves are written to the app folder as always and copied
    /// over in the background; at launch the files missing from the app folder are copied back.
    /// </summary>
    public static class SaveBackup
    {
        /// <summary>0 no folder chosen, 1 backing up, 2 chosen folder unreachable.</summary>
        public static int Status { get; private set; }

#if UNITY_IOS && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int Sango2_BackupStatus();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void Sango2_BackupPick();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int Sango2_BackupPickResult();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void Sango2_BackupWrite(string name, byte[] data, int len);
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void Sango2_BackupRestore(string destDir);
        public static bool Available => true;
        static int NativeStatus() => Sango2_BackupStatus();
        public static void Pick() => Sango2_BackupPick();
        static int PickResult() => Sango2_BackupPickResult();
        static void Write(string name, byte[] data) => Sango2_BackupWrite(name, data, data.Length);
        static void Restore(string dir) => Sango2_BackupRestore(dir);
#else
        public static bool Available => false;
        static int NativeStatus() => 0;
        public static void Pick() { }
        static int PickResult() => 0;
        static void Write(string name, byte[] data) { }
        static void Restore(string dir) { }
#endif

        public static void Refresh() => Status = Available ? NativeStatus() : 0;

        /// <summary>At launch: the saves in the backup folder that the app folder lacks are copied back.</summary>
        public static void RestoreMissing(string dir)
        {
            Refresh();
            if (Status == 1) Restore(dir);
        }

        /// <summary>Polls the folder picker. True once when a folder was just chosen (current saves are copied into it).</summary>
        public static bool PollPicked(string dir)
        {
            if (!Available) return false;
            int r = PickResult();
            if (r < 2) return false;
            Refresh();
            if (r == 2 && Status == 1) { MirrorAll(dir); return true; }
            return false;
        }

        /// <summary>Copies one save file into the backup folder (background).</summary>
        public static void Mirror(string file)
        {
            if (!Available || Status != 1) return;
            try { Write(Path.GetFileName(file), File.ReadAllBytes(file)); }
            catch (IOException) { }
        }

        public static void MirrorAll(string dir)
        {
            var saves = Path.Combine(dir, "SAVES");
            if (!Directory.Exists(saves)) return;
            foreach (var f in Directory.GetFiles(saves, "*.SAV")) Mirror(f);
        }
    }
}
