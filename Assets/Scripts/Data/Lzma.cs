using System;

namespace Sango2.Data
{
    /// <summary>
    /// LZMA1 decoder for raw streams (lc=3, lp=0, pb=2, as written by Tools/stage_data.py), after Igor Pavlov's
    /// public-domain reference decoder (LzmaSpec.cpp in the LZMA SDK). Decodes a whole block into memory; the
    /// caller knows the uncompressed size, so the optional end marker is not needed.
    /// </summary>
    public static class Lzma
    {
        const int Lc = 3, Lp = 0, Pb = 2;
        const int NumStates = 12, PosStatesMax = 1 << Pb, MatchMinLen = 2;
        const int NumLenToPosStates = 4, EndPosModelIndex = 14, NumFullDistances = 1 << (EndPosModelIndex >> 1), NumAlignBits = 4;
        const ushort ProbInit = 1024;

        sealed class Rc
        {
            readonly byte[] _b; int _p; readonly int _end;
            public uint Range = 0xFFFFFFFF, Code;
            public Rc(byte[] b, int off, int len)
            {
                _b = b; _p = off; _end = off + len;
                if (Next() != 0) throw new InvalidOperationException("LZMA: bad range coder start");
                for (int i = 0; i < 4; i++) Code = (Code << 8) | Next();
            }
            byte Next() => _p < _end ? _b[_p++] : (byte)0;
            void Norm() { if (Range < (1u << 24)) { Range <<= 8; Code = (Code << 8) | Next(); } }
            public int Bit(ushort[] p, int i)
            {
                uint v = p[i], bound = (Range >> 11) * v;
                int bit;
                if (Code < bound) { v += (2048 - v) >> 5; Range = bound; bit = 0; }
                else { v -= v >> 5; Code -= bound; Range -= bound; bit = 1; }
                p[i] = (ushort)v;
                Norm();
                return bit;
            }
            public uint Direct(int n)
            {
                uint res = 0;
                do
                {
                    Range >>= 1; Code -= Range;
                    uint t = 0u - (Code >> 31);
                    Code += Range & t;
                    Norm();
                    res = (res << 1) + (t + 1);
                } while (--n > 0);
                return res;
            }
            public int Tree(ushort[] p, int off, int bits)
            {
                int m = 1;
                for (int i = 0; i < bits; i++) m = (m << 1) + Bit(p, off + m);
                return m - (1 << bits);
            }
            public int Reverse(ushort[] p, int off, int bits)
            {
                int m = 1, sym = 0;
                for (int i = 0; i < bits; i++) { int b = Bit(p, off + m); m = (m << 1) + b; sym |= b << i; }
                return sym;
            }
        }

        sealed class LenDec
        {
            readonly ushort[] _choice = New(2), _low = New(PosStatesMax << 3), _mid = New(PosStatesMax << 3), _high = New(256);
            public int Decode(Rc rc, int posState)
            {
                if (rc.Bit(_choice, 0) == 0) return rc.Tree(_low, posState << 3, 3);
                if (rc.Bit(_choice, 1) == 0) return 8 + rc.Tree(_mid, posState << 3, 3);
                return 16 + rc.Tree(_high, 0, 8);
            }
        }

        static ushort[] New(int n) { var a = new ushort[n]; for (int i = 0; i < n; i++) a[i] = ProbInit; return a; }

        /// <summary>Decodes <paramref name="outSize"/> bytes of a raw LZMA1 stream into dst[dstOff..].</summary>
        public static void Decode(byte[] src, int srcOff, int srcLen, byte[] dst, int dstOff, int outSize)
        {
            var rc = new Rc(src, srcOff, srcLen);
            var lit = New(0x300 << (Lc + Lp));
            var isMatch = New(NumStates << 4); var isRep = New(NumStates); var isRepG0 = New(NumStates);
            var isRepG1 = New(NumStates); var isRepG2 = New(NumStates); var isRep0Long = New(NumStates << 4);
            var posSlot = New(NumLenToPosStates << 6);
            var posDec = New(1 + NumFullDistances - EndPosModelIndex);
            var align = New(1 << NumAlignBits);
            var lenDec = new LenDec(); var repLenDec = new LenDec();
            uint rep0 = 0, rep1 = 0, rep2 = 0, rep3 = 0;
            int state = 0, pos = 0;
            int pbMask = (1 << Pb) - 1;

            while (pos < outSize)
            {
                int posState = pos & pbMask;
                if (rc.Bit(isMatch, (state << 4) + posState) == 0)
                {
                    int prev = pos > 0 ? dst[dstOff + pos - 1] : 0;
                    int b = 0x300 * (prev >> (8 - Lc));
                    int sym = 1;
                    if (state >= 7)
                    {
                        int match = dst[dstOff + pos - (int)rep0 - 1];
                        do
                        {
                            int mb = (match >> 7) & 1; match <<= 1;
                            int bit = rc.Bit(lit, b + ((1 + mb) << 8) + sym);
                            sym = (sym << 1) | bit;
                            if (mb != bit) break;
                        } while (sym < 0x100);
                    }
                    while (sym < 0x100) sym = (sym << 1) | rc.Bit(lit, b + sym);
                    dst[dstOff + pos++] = (byte)sym;
                    state = state < 4 ? 0 : state < 10 ? state - 3 : state - 6;
                    continue;
                }

                int len;
                if (rc.Bit(isRep, state) != 0)
                {
                    if (rc.Bit(isRepG0, state) == 0)
                    {
                        if (rc.Bit(isRep0Long, (state << 4) + posState) == 0)
                        {
                            state = state < 7 ? 9 : 11;
                            dst[dstOff + pos] = dst[dstOff + pos - (int)rep0 - 1]; pos++;
                            continue;
                        }
                    }
                    else
                    {
                        uint dist;
                        if (rc.Bit(isRepG1, state) == 0) dist = rep1;
                        else
                        {
                            if (rc.Bit(isRepG2, state) == 0) dist = rep2;
                            else { dist = rep3; rep3 = rep2; }
                            rep2 = rep1;
                        }
                        rep1 = rep0; rep0 = dist;
                    }
                    len = repLenDec.Decode(rc, posState);
                    state = state < 7 ? 8 : 11;
                }
                else
                {
                    rep3 = rep2; rep2 = rep1; rep1 = rep0;
                    len = lenDec.Decode(rc, posState);
                    state = state < 7 ? 7 : 10;
                    int lenState = len < NumLenToPosStates - 1 ? len : NumLenToPosStates - 1;
                    int slot = rc.Tree(posSlot, lenState << 6, 6);
                    if (slot < 4) rep0 = (uint)slot;
                    else
                    {
                        int direct = (slot >> 1) - 1;
                        uint dist = (uint)((2 | (slot & 1)) << direct);
                        if (slot < EndPosModelIndex) dist += (uint)rc.Reverse(posDec, (int)dist - slot, direct);
                        else
                        {
                            dist += rc.Direct(direct - NumAlignBits) << NumAlignBits;
                            dist += (uint)rc.Reverse(align, 0, NumAlignBits);
                        }
                        rep0 = dist;
                    }
                    if (rep0 == 0xFFFFFFFF) break;   // end marker
                }
                len += MatchMinLen;
                if (rep0 >= (uint)pos) throw new InvalidOperationException("LZMA: distance past start of block");
                int from = dstOff + pos - (int)rep0 - 1;
                int n = Math.Min(len, outSize - pos);
                for (int k = 0; k < n; k++) dst[dstOff + pos + k] = dst[from + k];
                pos += n;
            }
            if (pos != outSize) throw new InvalidOperationException("LZMA: stream ended early");
        }
    }
}
