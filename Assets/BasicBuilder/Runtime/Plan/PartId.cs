using System;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>
    /// A 128-bit identity that is never given out twice: a building, a level, a wall, a corner, an edge or an opening keeps it
    /// for good, through save, reopen, Undo and Redo. A deleted part's id never comes back on another part, so a reference to it
    /// can only find that part again (after an Undo) or nothing.
    /// </summary>
    [Serializable]
    public struct PartId : IEquatable<PartId>
    {
        [SerializeField] ulong hi, lo;

        public static readonly PartId None = default;

        public bool IsNone => hi == 0 && lo == 0;

        public static PartId New()
        {
            var b = Guid.NewGuid().ToByteArray();
            var id = new PartId { hi = BitConverter.ToUInt64(b, 0), lo = BitConverter.ToUInt64(b, 8) };
            return id.IsNone ? New() : id;
        }

        /// <summary>
        /// M7.2: the id of a part made from <paramref name="part"/> by <paramref name="by"/> at (x, y) (an array's copy): the
        /// same every time, so a copy keeps its id when the array changes round it.
        /// </summary>
        public static PartId Derive(PartId by, PartId part, int x, int y)
        {
            static ulong Mix(ulong z) { z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9UL; z = (z ^ (z >> 27)) * 0x94d049bb133111ebUL; return z ^ (z >> 31); }
            ulong s = Mix(by.hi ^ 0x9e3779b97f4a7c15UL) ^ Mix(by.lo + 0x632be59bd9b4e019UL);
            s = Mix(s ^ part.hi) ^ Mix(s + part.lo);
            s = Mix(s ^ (uint)x) ^ Mix(s + ((ulong)(uint)y << 32));
            var id = new PartId { hi = Mix(s ^ 0xd1b54a32d192ed03UL), lo = Mix(s + 0x8cb92ba72f3d8dd7UL) };
            return id.IsNone ? Derive(by, part, x + 1, y) : id;
        }

        public bool Equals(PartId o) => hi == o.hi && lo == o.lo;
        public override bool Equals(object o) => o is PartId p && Equals(p);
        public override int GetHashCode() => (hi ^ lo).GetHashCode();
        public static bool operator ==(PartId a, PartId b) => a.Equals(b);
        public static bool operator !=(PartId a, PartId b) => !a.Equals(b);
        public override string ToString() => hi.ToString("x16") + lo.ToString("x16");
    }
}
