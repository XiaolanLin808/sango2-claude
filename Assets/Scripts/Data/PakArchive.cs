using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Sango2.Data
{
    /// <summary>
    /// Reader for Sango2.PAK. Layout (verified against the 1.05+ PAK):
    /// header 24 bytes: "PAKS", u32 count, u32 dirOffset, u32 unknown, 8 zero bytes.
    /// The directory at dirOffset holds count entries of 64 bytes:
    /// u32 size, u32 offset, 16 zero bytes, char name[40] (ASCII, backslashes, NUL-terminated).
    /// Files are stored raw. Loose files in an override folder replace PAK entries of the same path.
    /// </summary>
    public sealed class PakArchive : IDisposable
    {
        public const int EntrySize = 64;
        public struct Entry { public string Name; public uint Offset; public uint Size; }

        readonly FileStream _stream;
        readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        readonly string _overrideDir;
        readonly object _lock = new object();

        public int Count => _entries.Count;
        public IEnumerable<Entry> Entries => _entries.Values;

        public PakArchive(string pakPath, string overrideDir = null)
        {
            _overrideDir = overrideDir;
            _stream = new FileStream(pakPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.RandomAccess);
            var hdr = new byte[24];
            ReadExact(_stream, hdr, 0, 24);
            if (hdr[0] != 'P' || hdr[1] != 'A' || hdr[2] != 'K' || hdr[3] != 'S')
                throw new InvalidDataException("Not a Sango2 PAK (missing PAKS magic)");
            int count = BitConverter.ToInt32(hdr, 4);
            long dirOffset = BitConverter.ToUInt32(hdr, 8);
            if (count <= 0 || dirOffset + (long)count * EntrySize > _stream.Length)
                throw new InvalidDataException("Corrupt PAK directory");

            var dir = new byte[count * EntrySize];
            _stream.Position = dirOffset;
            ReadExact(_stream, dir, 0, dir.Length);
            for (int i = 0; i < count; i++)
            {
                int o = i * EntrySize;
                uint size = BitConverter.ToUInt32(dir, o);
                uint off = BitConverter.ToUInt32(dir, o + 4);
                int n = 0;
                while (n < 40 && dir[o + 24 + n] != 0) n++;
                string name = Encoding.ASCII.GetString(dir, o + 24, n);
                _entries[Normalize(name)] = new Entry { Name = name, Offset = off, Size = size };
            }
        }

        /// <summary>Checks that a file looks like a Sango2 PAK without loading its directory.</summary>
        public static bool LooksValid(string path)
        {
            try
            {
                using (var fs = File.OpenRead(path))
                {
                    var h = new byte[12];
                    if (fs.Read(h, 0, 12) != 12) return false;
                    return h[0] == 'P' && h[1] == 'A' && h[2] == 'K' && h[3] == 'S' && BitConverter.ToUInt32(h, 8) < fs.Length;
                }
            }
            catch { return false; }
        }

        public static string Normalize(string name) => name.Replace('/', '\\').TrimStart('\\').ToUpperInvariant();

        public bool Contains(string name)
        {
            name = Normalize(name);
            return _entries.ContainsKey(name) || OverridePath(name) != null;
        }

        Dictionary<string, string> _overrides;

        // The iOS file system is case-sensitive, so index the override folder once by normalized name.
        string OverridePath(string norm)
        {
            if (_overrideDir == null || !Directory.Exists(_overrideDir)) return null;
            if (_overrides == null)
            {
                _overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                int root = _overrideDir.TrimEnd('/', '\\').Length + 1;
                foreach (var f in Directory.GetFiles(_overrideDir, "*", SearchOption.AllDirectories))
                    _overrides[Normalize(f.Substring(root))] = f;
            }
            return _overrides.TryGetValue(norm, out var p) ? p : null;
        }

        /// <summary>Returns the file bytes, or null if the file is not present.</summary>
        public byte[] Read(string name)
        {
            string norm = Normalize(name);
            string ov = OverridePath(norm);
            if (ov != null) return File.ReadAllBytes(ov);
            if (!_entries.TryGetValue(norm, out var e)) return null;
            var buf = new byte[e.Size];
            lock (_lock)
            {
                _stream.Position = e.Offset;
                ReadExact(_stream, buf, 0, buf.Length);
            }
            return buf;
        }

        static void ReadExact(Stream s, byte[] b, int off, int len)
        {
            while (len > 0)
            {
                int r = s.Read(b, off, len);
                if (r <= 0) throw new EndOfStreamException();
                off += r; len -= r;
            }
        }

        public void Dispose() => _stream.Dispose();
    }
}
