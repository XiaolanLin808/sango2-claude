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
    ///
    /// It also reads Sango2.pkz, the compressed copy the iOS build ships (Tools/stage_data.py): "PKZ1", u32 entry
    /// count, u32 block count; per block u32 offset, u32 packed size, u32 raw size; per entry u8 name length, the
    /// name, u32 block, u32 offset in block, u32 size. Blocks are raw LZMA1 (<see cref="Lzma"/>) of up to 256 KB of
    /// whole files from one folder; decoded blocks are kept in a small LRU cache. Entries under P10\, P11\, P12\
    /// are the optional portrait packs, used for SHAPE\FACE\ when <see cref="Portraits"/> selects one.
    /// </summary>
    public sealed class PakArchive : IDisposable
    {
        public const int EntrySize = 64;
        public struct Entry { public string Name; public uint Offset; public uint Size; public int Block; }
        struct Block { public long Offset; public int Packed, Raw; }

        readonly Block[] _blocks;   // null for a raw PAK
        readonly Dictionary<string, Entry> _packs = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, byte[]> _blockCache = new Dictionary<int, byte[]>();
        readonly LinkedList<int> _blockLru = new LinkedList<int>();
        const int BlockCacheMax = 48;   // up to 12 MB of decoded blocks

        /// <summary>0 = the original portraits; 1, 2, 3 = the 三国志10 / 11 / 12 packs (when the archive has them).</summary>
        public int Portraits;
        public bool HasPortraitPacks { get; private set; }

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
            ReadExact(_stream, hdr, 0, 12);
            if (hdr[0] == 'P' && hdr[1] == 'K' && hdr[2] == 'Z' && hdr[3] == '1')
            {
                int ne = BitConverter.ToInt32(hdr, 4), nb = BitConverter.ToInt32(hdr, 8);
                var bt = new byte[nb * 12];
                ReadExact(_stream, bt, 0, bt.Length);
                _blocks = new Block[nb];
                for (int i = 0; i < nb; i++)
                    _blocks[i] = new Block { Offset = BitConverter.ToUInt32(bt, i * 12), Packed = BitConverter.ToInt32(bt, i * 12 + 4), Raw = BitConverter.ToInt32(bt, i * 12 + 8) };
                var br = new BinaryReader(_stream, Encoding.ASCII, true);
                for (int i = 0; i < ne; i++)
                {
                    string name = Encoding.ASCII.GetString(br.ReadBytes(br.ReadByte()));
                    var e = new Entry { Name = name, Block = br.ReadInt32(), Offset = br.ReadUInt32(), Size = br.ReadUInt32() };
                    if (name.Length > 4 && name[0] == 'P' && name[3] == '\\') { _packs[Normalize(name)] = e; HasPortraitPacks = true; }
                    else _entries[Normalize(name)] = e;
                }
                return;
            }
            ReadExact(_stream, hdr, 12, 12);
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
                    if (h[0] == 'P' && h[1] == 'K' && h[2] == 'Z' && h[3] == '1') return BitConverter.ToInt32(h, 4) > 0;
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
            Entry e;
            if (Portraits > 0 && norm.StartsWith("SHAPE\\FACE\\", StringComparison.Ordinal)
                && _packs.TryGetValue("P" + (9 + Portraits) + "\\" + norm, out e)) { }
            else if (!_entries.TryGetValue(norm, out e)) return null;
            var buf = new byte[e.Size];
            lock (_lock)
            {
                if (_blocks != null) Buffer.BlockCopy(BlockData(e.Block), (int)e.Offset, buf, 0, buf.Length);
                else
                {
                    _stream.Position = e.Offset;
                    ReadExact(_stream, buf, 0, buf.Length);
                }
            }
            return buf;
        }

        byte[] BlockData(int i)
        {
            if (_blockCache.TryGetValue(i, out var d))
            {
                _blockLru.Remove(i); _blockLru.AddLast(i);
                return d;
            }
            var b = _blocks[i];
            var packed = new byte[b.Packed];
            _stream.Position = b.Offset;
            ReadExact(_stream, packed, 0, packed.Length);
            d = new byte[b.Raw];
            Lzma.Decode(packed, 0, packed.Length, d, 0, b.Raw);
            _blockCache[i] = d; _blockLru.AddLast(i);
            if (_blockLru.Count > BlockCacheMax) { _blockCache.Remove(_blockLru.First.Value); _blockLru.RemoveFirst(); }
            return d;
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
