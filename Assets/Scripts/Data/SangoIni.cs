using System.Collections.Generic;

namespace Sango2.Data
{
    /// <summary>
    /// The original game's INI engine (0x4551C1 open, tokenizer 0x45447B, lookups 0x454FB8 / 0x45509F),
    /// ported for exact behaviour on the shipped data:
    /// <list type="bullet">
    /// <item>TAB counts as a space; <c>//</c> and <c>;</c> start a comment, also inside values.</item>
    /// <item>A section name ends at <c>]</c>, <c>=</c>, <c>;</c> or CR; a key ends at space, <c>=</c>, <c>;</c> or CR.</item>
    /// <item>A value runs to CR or a comment, trailing spaces trimmed; an empty value (<c>KEY=</c>) is found and reads as "" / 0.</item>
    /// <item>Names compare with <c>_strcmpi</c>: bytewise, folding only ASCII letters (Big5 trail bytes in A-Z/a-z fold too).</item>
    /// <item>Section lookup finds the first section of a name; key lookup finds the n-th occurrence inside that section.</item>
    /// </list>
    /// Values stay as Big5 bytes.
    /// </summary>
    public sealed class SangoIni
    {
        public sealed class Section
        {
            public byte[] Name;
            public readonly List<(byte[] key, byte[] value)> Keys = new List<(byte[], byte[])>();

            /// <summary>n-th occurrence (n ≤ 1 means the first) of a key, or null when absent (0x45509F).</summary>
            public byte[] Get(string key, int n = 1)
            {
                var k = Ascii(key);
                foreach (var kv in Keys)
                    if (StrCmpI(kv.key, k) && --n < 1) return kv.value;
                return null;
            }

            /// <summary>Value as a string of Big5 bytes decoded only for ASCII use (numbers, file names).</summary>
            public string GetAscii(string key, int n = 1)
            {
                var v = Get(key, n);
                return v == null ? null : System.Text.Encoding.ASCII.GetString(v);
            }

            /// <summary>Integer key with the original's "default only if absent" rule (0x42C16C); atoi semantics.</summary>
            public int GetInt(string key, int def, int n = 1)
            {
                var v = Get(key, n);
                return v == null ? def : Atoi(v);
            }

            public bool Has(string key) => Get(key) != null;
        }

        public readonly List<Section> Sections = new List<Section>();

        public static SangoIni Parse(byte[] data)
        {
            // The loader appends CRLF to the file (0x4551C1) and parses a writable copy.
            var b = new byte[data.Length + 3];
            System.Array.Copy(data, b, data.Length);
            b[data.Length] = (byte)'\r'; b[data.Length + 1] = (byte)'\n';
            var ini = new SangoIni();
            int pos = 0, end = data.Length + 2;
            Section cur = null;
            while (true)
            {
                int type = Next(b, ref pos, end, out int ks, out int ke, out int vs, out int ve);
                if (type == 0) break;
                if (type == 1)
                {
                    cur = new Section { Name = Slice(b, ks, ke) };
                    ini.Sections.Add(cur);
                }
                else if (type == 2 && cur != null)
                {
                    cur.Keys.Add((Slice(b, ks, ke), vs < 0 ? System.Array.Empty<byte>() : Slice(b, vs, ve)));
                }
                // type 3 (#define / #include) does not occur in the shipped data.
            }
            return ini;
        }

        /// <summary>First section with this name (0x4555EB), or null.</summary>
        public Section First(string name)
        {
            var n = Ascii(name);
            foreach (var s in Sections) if (StrCmpI(s.Name, n)) return s;
            return null;
        }

        /// <summary>All sections with this name, in file order (0x4555EB / 0x455612).</summary>
        public IEnumerable<Section> All(string name)
        {
            var n = Ascii(name);
            foreach (var s in Sections) if (StrCmpI(s.Name, n)) yield return s;
        }

        /// <summary>"SEC\KEY" lookup through the first section of that name (0x455513).</summary>
        public byte[] Get(string section, string key, int n = 1) => First(section)?.Get(key, n);

        public int GetInt(string section, string key, int def)
        {
            var v = Get(section, key);
            return v == null ? def : Atoi(v);
        }

        // ---- tokenizer: a direct port of 0x45447B ----
        // Returns 0 at end of data, 1 section, 2 key/value, 3 directive. Strings are [start, end) ranges.
        static int Next(byte[] b, ref int pos, int end, out int ks, out int ke, out int vs, out int ve)
        {
            ks = ke = 0; vs = ve = -1;
            int i = pos;
            byte c;
            int type;
            while (true)
            {
                if (i >= end) return 0;
                do
                {
                    c = b[i++];
                    if (c == '\t') c = (byte)' ';
                    if ((c == '/' && b[i] == '/') || c == ';')
                    {
                        do
                        {
                            c = b[i++];
                            if (i >= end) return 0;
                        } while (c != '\n');
                    }
                    if (i >= end) return 0;
                } while (c == ' ' || c == '\r' || c == '\n');

                if (c == '[')
                {
                    ks = i;
                    while (c != ']' && c != '=' && c != ';' && c != '\r')
                    {
                        c = b[i++];
                        if (c == '\t') c = (byte)' ';
                        if (c == '/' && b[i] == '/') c = (byte)';';
                    }
                    ke = i - 1;
                    SkipLine(b, ref i, c);
                    pos = i;
                    return 1;
                }
                if (c == '#')
                {
                    // Directive line: not used by the shipped data; skip it.
                    SkipLine(b, ref i, c);
                    type = 3;
                    pos = i;
                    return type;
                }
                break;
            }

            // Key: starts at the current character.
            ks = i - 1;
            while (true)
            {
                if (c == ' ' || c == '=' || c == ';' || c == '\r') break;
                if (c == '/' && b[i] == '/') { c = (byte)';'; break; }
                c = b[i++];
                if (c == '\t') c = (byte)' ';
            }
            ke = i - 1;
            while (c == ' ' || c == '=')
            {
                c = b[i++];
                if (c == '\t') c = (byte)' ';
                if (c == '/' && b[i] == '/') c = (byte)';';
            }
            if (c != ';' && c != '\r')
            {
                vs = i - 1;
                int last = i;
                c = (byte)' ';
                while (c != '\r' && c != ';')
                {
                    if (c != ' ') last = i;
                    c = b[i++];
                    if (c == '\t') c = (byte)' ';
                    if (c == '/' && b[i] == '/') c = (byte)';';
                }
                ve = last;
            }
            SkipLine(b, ref i, c);
            pos = i;
            return 2;
        }

        static void SkipLine(byte[] b, ref int i, byte c)
        {
            while (c != '\n' && i < b.Length) c = b[i++];
        }

        static byte[] Slice(byte[] b, int s, int e)
        {
            if (e < s) e = s;
            var r = new byte[e - s];
            System.Array.Copy(b, s, r, 0, r.Length);
            return r;
        }

        static byte[] Ascii(string s) => System.Text.Encoding.ASCII.GetBytes(s);

        /// <summary>MSVC <c>_strcmpi</c> equality in the "C" locale: bytewise with ASCII letters folded.</summary>
        public static bool StrCmpI(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (Fold(a[i]) != Fold(b[i])) return false;
            return true;
        }

        static byte Fold(byte x) => x >= 'A' && x <= 'Z' ? (byte)(x + 32) : x;

        /// <summary>MSVC <c>atoi</c>: skips leading whitespace, optional sign, decimal digits; 0 if none.</summary>
        public static int Atoi(byte[] s)
        {
            int i = 0;
            while (i < s.Length && (s[i] == ' ' || (s[i] >= 9 && s[i] <= 13))) i++;
            bool neg = false;
            if (i < s.Length && (s[i] == '-' || s[i] == '+')) neg = s[i++] == '-';
            int v = 0;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9') v = unchecked(v * 10 + (s[i++] - '0'));
            return neg ? -v : v;
        }

        /// <summary>
        /// List splitter (0x4682B0): skips leading spaces, then takes bytes up to NUL, TAB, LF, space, '+', ',' or '='.
        /// An empty token ends every list loop in the original.
        /// </summary>
        public static byte[] NextToken(byte[] s, ref int pos)
        {
            int i = pos;
            while (i < s.Length && s[i] == ' ') i++;
            int start = i;
            while (i < s.Length)
            {
                byte c = s[i];
                if (c == 0 || c == '\t' || c == '\n' || c == ' ' || c == '+' || c == ',' || c == '=') break;
                i++;
            }
            var tok = Slice(s, start, i);
            // The terminator is consumed (except end of string).
            pos = i < s.Length ? i + 1 : i;
            return tok;
        }
    }
}
