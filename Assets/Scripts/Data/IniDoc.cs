using System;
using System.Collections.Generic;

namespace Sango2.Data
{
    /// <summary>
    /// The game's INI files: Big5 text with repeated section names (e.g. ~400 [GENERAL] sections)
    /// and repeated keys (SKILL=..., Point=...). Values stay as Big5 bytes so they can be drawn
    /// with <see cref="Big5Font"/> without any encoding tables; ASCII values can be read as strings.
    /// </summary>
    public sealed class IniDoc
    {
        public sealed class Section
        {
            public string Name;
            public readonly List<KeyValuePair<string, byte[]>> Items = new List<KeyValuePair<string, byte[]>>();

            public byte[] GetBytes(string key)
            {
                foreach (var kv in Items) if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) return kv.Value;
                return null;
            }

            public IEnumerable<byte[]> GetAll(string key)
            {
                foreach (var kv in Items) if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) yield return kv.Value;
            }

            public string Get(string key, string def = null)
            {
                var b = GetBytes(key);
                return b == null ? def : Ascii(b);
            }

            public int GetInt(string key, int def = 0)
            {
                var s = Get(key);
                return s != null && TryParseInt(s, out int v) ? v : def;
            }

            /// <summary>Comma-separated integers, e.g. POS=123,456 or SKILL=3, 501.</summary>
            public int[] GetInts(string key) => ParseInts(Get(key));
        }

        public readonly List<Section> Sections = new List<Section>();

        public IEnumerable<Section> All(string name)
        {
            foreach (var s in Sections) if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) yield return s;
        }

        public Section First(string name)
        {
            foreach (var s in All(name)) return s;
            return null;
        }

        public static IniDoc Parse(byte[] data)
        {
            var doc = new IniDoc();
            Section cur = null;
            int i = 0, n = data.Length;
            while (i < n)
            {
                int ls = i;
                while (i < n && data[i] != '\n') i++;
                int le = i;
                i++;
                if (le > ls && data[le - 1] == '\r') le--;
                // Trim spaces/tabs (Big5 trail bytes are never 0x20 or 0x09).
                while (ls < le && (data[ls] == ' ' || data[ls] == '\t')) ls++;
                while (le > ls && (data[le - 1] == ' ' || data[le - 1] == '\t')) le--;
                if (le <= ls) continue;
                if (data[ls] == ';') continue;
                if (data[ls] == '[')
                {
                    int e = ls + 1;
                    while (e < le && data[e] != ']') e++;
                    cur = new Section { Name = Ascii(data, ls + 1, e - ls - 1).Trim() };
                    doc.Sections.Add(cur);
                    continue;
                }
                int eq = -1;
                for (int k = ls; k < le; k++)
                {
                    if (Big5Font.IsLead(data[k])) { k++; continue; }
                    if (data[k] == '=') { eq = k; break; }
                }
                if (eq < 0 || cur == null) continue;
                string key = Ascii(data, ls, eq - ls).Trim();
                int vs = eq + 1;
                while (vs < le && (data[vs] == ' ' || data[vs] == '\t')) vs++;
                var val = new byte[le - vs];
                Buffer.BlockCopy(data, vs, val, 0, val.Length);
                cur.Items.Add(new KeyValuePair<string, byte[]>(key, val));
            }
            return doc;
        }

        public static string Ascii(byte[] b) => Ascii(b, 0, b.Length);

        public static string Ascii(byte[] b, int off, int len)
        {
            var c = new char[len];
            for (int i = 0; i < len; i++) c[i] = (char)b[off + i];
            return new string(c);
        }

        public static bool TryParseInt(string s, out int v)
        {
            s = s.Trim();
            int sc = s.IndexOfAny(new[] { ';', ' ', '\t', ',' });
            if (sc > 0) s = s.Substring(0, sc);
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return int.TryParse(s.Substring(2), System.Globalization.NumberStyles.HexNumber, null, out v);
            return int.TryParse(s, out v);
        }

        public static int[] ParseInts(string s)
        {
            if (string.IsNullOrEmpty(s)) return Array.Empty<int>();
            var parts = s.Split(',');
            var r = new List<int>(parts.Length);
            foreach (var p in parts) if (TryParseInt(p, out int v)) r.Add(v);
            return r.ToArray();
        }
    }
}
