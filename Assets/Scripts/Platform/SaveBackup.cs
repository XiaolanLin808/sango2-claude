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
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void Sango2_ImportPick();
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern int Sango2_ImportResult(System.Text.StringBuilder buf, int cap);
        public static bool Available => true;
        static int NativeStatus() => Sango2_BackupStatus();
        public static void Pick() => Sango2_BackupPick();
        static int PickResult() => Sango2_BackupPickResult();
        static void Write(string name, byte[] data) => Sango2_BackupWrite(name, data, data.Length);
        static void Restore(string dir) => Sango2_BackupRestore(dir);
        public static void PickImport() => Sango2_ImportPick();
        static int ImportResult(out string[] files)
        {
            var sb = new System.Text.StringBuilder(8192);
            int r = Sango2_ImportResult(sb, sb.Capacity);
            files = r == 2 ? sb.ToString().Split(new[] { (char)10 }, System.StringSplitOptions.RemoveEmptyEntries) : new string[0];
            return r;
        }
#else
        public static bool Available => false;
        static int NativeStatus() => 0;
        public static void Pick() { }
        static int PickResult() => 0;
        static void Write(string name, byte[] data) { }
        static void Restore(string dir) { }
        public static void PickImport() { }
        static int ImportResult(out string[] files) { files = new string[0]; return 0; }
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

        /// <summary>
        /// Polls the import picker. -1 nothing new; otherwise the number of saves placed in slots (0 = cancelled or none valid).
        /// Each valid file keeps its slot number if that slot is empty, else takes the first empty slot, else replaces its own slot.
        /// </summary>
        public static int PollImport(string dir)
        {
            if (!Available) return -1;
            int r = ImportResult(out var files);
            if (r < 2) return -1;
            int n = 0;
            foreach (var f in files)
            {
                try
                {
                    var data = File.ReadAllBytes(f);
                    if (!Sango2.Game.Model.SaveGame.IsSave(data)) continue;
                    int slot = Sango2.Game.Model.SaveGame.SlotOfName(Path.GetFileName(f));
                    if (slot < 0 || File.Exists(Sango2.Game.Model.SaveGame.PathOf(dir, slot)))
                    {
                        int free = -1;
                        for (int i = 0; i < Sango2.Game.Model.SaveGame.Slots && free < 0; i++)
                            if (!File.Exists(Sango2.Game.Model.SaveGame.PathOf(dir, i))) free = i;
                        if (free >= 0) slot = free; else if (slot < 0) continue;
                    }
                    var to = Sango2.Game.Model.SaveGame.PathOf(dir, slot);
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.WriteAllBytes(to, data);
                    Mirror(to);
                    n++;
                }
                catch (IOException) { }
                try { File.Delete(f); } catch (IOException) { }
            }
            return n;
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
