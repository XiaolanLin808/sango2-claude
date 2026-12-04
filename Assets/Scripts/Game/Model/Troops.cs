using System.Collections.Generic;

namespace Sango2.Game.Model
{
    /// <summary>
    /// The troop pool (0x4A662C, 128 × 0x6C). Nodes are reused without clearing (only the reset 0x438530 zeroes the
    /// pool), so stale fields of a freed troop survive into its next allocation exactly like the original.
    /// Used list = Scenario.Troops (allocation appends at the tail); free list is LIFO.
    /// </summary>
    public sealed class TroopPool
    {
        public readonly Troop[] Slots = new Troop[128];
        readonly List<Troop> _used;
        readonly Stack<Troop> _free = new Stack<Troop>();
        public int Serial = 1;   // 0x48E3A8

        public TroopPool(List<Troop> used)
        {
            _used = used;
            Reset();
        }

        /// <summary>0x438530.</summary>
        public void Reset()
        {
            _used.Clear(); _free.Clear();
            for (int i = 0; i < 128; i++) Slots[i] = new Troop { Slot = i };
            for (int i = 127; i >= 0; i--) _free.Push(Slots[i]);   // free list chained 0 → 127
            Serial = 1;
        }

        /// <summary>0x43866A. Null on overflow ("TROOP node overflow").</summary>
        public Troop Alloc()
        {
            if (_free.Count == 0) return null;
            var t = _free.Pop();
            _used.Add(t);
            t.Serial = Serial;
            if (++Serial > 0xFFFF) Serial = 1;
            return t;
        }

        /// <summary>0x438722: back to the free list; members and the king list are NOT unlinked.</summary>
        public void Free(Troop t)
        {
            if (!_used.Remove(t)) return;   // "Free Invalid Troop node"
            _free.Push(t);
            t.Serial = 0;
        }

        /// <summary>Free slots, top of the stack first (save games).</summary>
        public int[] FreeSlots() { var a = new int[_free.Count]; int i = 0; foreach (var t in _free) a[i++] = t.Slot; return a; }

        /// <summary>Restores the used list and the free stack (save games); <paramref name="free"/> is top first.</summary>
        public void Restore(int[] used, int[] free)
        {
            _used.Clear(); _free.Clear();
            foreach (var s in used) _used.Add(Slots[s]);
            for (int i = free.Length - 1; i >= 0; i--) _free.Push(Slots[free[i]]);
        }

        /// <summary>0x438810: troop by id (slot | serial&lt;&lt;16), null if freed or reused.</summary>
        public Troop ById(int id)
        {
            int slot = id & 0xFFFF;
            if (slot >= 128) return null;
            var t = Slots[slot];
            return t.Id == id ? t : null;
        }
    }

    public static class TroopOps
    {
        /// <summary>0x438909: (re)link the troop into a king's troop list (head insert).</summary>
        public static void SetKing(Troop t, King k)
        {
            if (t.King != null) { t.King.Troops.Remove(t); t.King = null; }   // 0x4388E5 / 0x4095B7
            k?.Troops.Insert(0, t);
            t.King = k;
        }

        /// <summary>0x406E11: the general leaves his city and troop, takes the troop's king, joins at the head.</summary>
        public static void Join(General g, Troop t)
        {
            if (g == null || t == null) return;
            Scenario.LeaveCity(g);
            Scenario.LeaveTroop(g);
            if (g.King != t.King) { Scenario.ClearKing(g); Scenario.SetKing(g, t.King); }
            t.Members.Insert(0, g);
            g.Troop = t;
        }

        /// <summary>0x412099: a troop parked at a city with one member (no map objects).</summary>
        public static Troop CreateInCity(Scenario sc, General g, City c)
        {
            if (c == null) return null;
            var t = sc.TroopPool.Alloc();
            if (t == null) return null;
            t.Losses = 0; t.Path = null;
            t.Leader = g; t.Money = 0;
            t.X = c.X; t.Y = c.Y;
            SetKing(t, c.Owner);
            Join(g, t);
            t.Origin = c; t.Dest = c;
            return t;
        }
    }
}
