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

        public bool Equals(PartId o) => hi == o.hi && lo == o.lo;
        public override bool Equals(object o) => o is PartId p && Equals(p);
        public override int GetHashCode() => (hi ^ lo).GetHashCode();
        public static bool operator ==(PartId a, PartId b) => a.Equals(b);
        public static bool operator !=(PartId a, PartId b) => !a.Equals(b);
        public override string ToString() => hi.ToString("x16") + lo.ToString("x16");
    }
}
