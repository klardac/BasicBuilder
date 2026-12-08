using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>Ready-made stair layouts.</summary>
    internal enum StairPreset
    {
        Straight,
        /// <summary>Two flights with a landing turning left.</summary>
        LShape,
        /// <summary>Two flights side by side with a landing turning back.</summary>
        UShape,
    }

    /// <summary>Creating stairs and editing their modules. Every change can be undone.</summary>
    internal static class StairOps
    {
        public static List<StairModule> Modules(StairPreset preset)
        {
            switch (preset)
            {
                case StairPreset.LShape: return new List<StairModule> { StairModule.Flight(8), StairModule.Landing(StairTurn.Left), StairModule.Flight(8) };
                case StairPreset.UShape: return new List<StairModule> { StairModule.Flight(8), StairModule.Landing(StairTurn.UTurnLeft), StairModule.Flight(8) };
                default: return new List<StairModule> { StairModule.Flight(16) };
            }
        }

        public static BuilderStairs Create(StairPreset preset, Transform parent, Vector3 localPosition, string name = "Stairs")
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Create Stairs");
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            var st = go.AddComponent<BuilderStairs>();
            st.modules = Modules(preset);
            BuilderSystem.Refresh(st, true);
            return st;
        }

        public static void ApplyPreset(BuilderStairs st, StairPreset preset)
        {
            Undo.RecordObject(st, "Stairs Preset");
            st.modules = Modules(preset);
            BuilderSystem.Refresh(st, true);
        }

        /// <summary>Adds a landing (with the given turn) and a flight after it, at the top of the stairs.</summary>
        public static void AddTurn(BuilderStairs st, StairTurn turn)
        {
            Undo.RecordObject(st, "Add Flight");
            int last = 8;
            for (int i = st.modules.Count - 1; i >= 0; i--)
                if (st.modules[i].kind == StairModuleKind.Flight) { last = st.modules[i].steps; break; }
            st.modules.Add(StairModule.Landing(turn));
            st.modules.Add(StairModule.Flight(last));
            BuilderSystem.Refresh(st);
        }

        public static void Insert(BuilderStairs st, int index, StairModule module)
        {
            Undo.RecordObject(st, "Add Stair Module");
            st.modules.Insert(Mathf.Clamp(index, 0, st.modules.Count), module);
            BuilderSystem.Refresh(st);
        }

        public static void Remove(BuilderStairs st, int index)
        {
            if (index < 0 || index >= st.modules.Count) return;
            // the stairs keep at least one flight
            if (st.modules[index].kind == StairModuleKind.Flight && st.modules.FindAll(m => m.kind == StairModuleKind.Flight).Count <= 1) return;
            Undo.RecordObject(st, "Delete Stair Module");
            st.modules.RemoveAt(index);
            BuilderSystem.Refresh(st);
        }

        public static void Move(BuilderStairs st, int index, int delta)
        {
            int j = index + delta;
            if (index < 0 || j < 0 || index >= st.modules.Count || j >= st.modules.Count) return;
            Undo.RecordObject(st, "Move Stair Module");
            (st.modules[index], st.modules[j]) = (st.modules[j], st.modules[index]);
            BuilderSystem.Refresh(st);
        }

        /// <summary>Riser and tread comfort (Blondel: 2 risers + 1 going between 0.60 and 0.66 m), or null when fine.</summary>
        public static string Comfort(float riser, float going)
        {
            if (riser > 0.21f) return $"Steep: risers of {riser * 100f:0.#} cm (keep them under 21 cm).";
            if (riser < 0.12f) return $"Shallow: risers of {riser * 100f:0.#} cm.";
            float blondel = 2f * riser + going;
            if (blondel < 0.58f || blondel > 0.68f)
                return $"2 risers + 1 tread = {blondel * 100f:0} cm; comfortable stairs are 60–66 cm.";
            return null;
        }
    }
}
