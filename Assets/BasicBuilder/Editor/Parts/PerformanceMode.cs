using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// The renderers Basic Builder switches off in the editor (Renderer.forceRenderingOff, which is not saved, not undone
    /// and not per camera): by <see cref="InteriorView"/> and by Performance Mode. Each holds the ones it wants off; one is
    /// off while anyone holds it. A renderer already switched off by someone else is never held, so never switched on here.
    /// </summary>
    internal static class RenderingOff
    {
        static readonly Dictionary<Renderer, int> holds = new Dictionary<Renderer, int>();

        /// <summary>Switched off by someone else (not held here): left as it is.</summary>
        internal static bool Foreign(Renderer r) => r != null && r.forceRenderingOff && !holds.ContainsKey(r);

        /// <summary>One more hold on a renderer (switched off with the first). False for one that is someone else's.</summary>
        internal static bool Hold(Renderer r)
        {
            if (r == null) return false;
            if (holds.TryGetValue(r, out int n)) { holds[r] = n + 1; return true; }
            if (r.forceRenderingOff) return false;
            holds[r] = 1;
            r.forceRenderingOff = true;
            return true;
        }

        /// <summary>One hold given back (switched on with the last).</summary>
        internal static void Release(Renderer r)
        {
            if (r == null || !holds.TryGetValue(r, out int n)) return;
            if (n > 1) { holds[r] = n - 1; return; }
            holds.Remove(r);
            r.forceRenderingOff = false;
        }

        internal static int Count => holds.Count;

        /// <summary>
        /// Everything switched off here drawn again (before a bake or an export, so they work on what is really there).
        /// Interior View and Performance Mode switch off again on their own afterwards.
        /// </summary>
        internal static void DrawEverything()
        {
            DetailSimulation.Restart();
            InteriorView.DrawAllNow();
        }
    }

    /// <summary>
    /// Performance Mode (Settings, off by default): the insides (what an exterior-only bake leaves out) of the buildings
    /// that are not near any Scene View camera or selected are not drawn. Their drawing is switched off
    /// (<see cref="RenderingOff"/>): their colliders stay, and it is not saved or undone. It is not per camera: in edit mode
    /// the Game view leaves them out too. Play mode, builds and saved scenes draw everything. It works only while the GPU
    /// Resident Drawer is off (which draws everything quickly anyway).
    /// </summary>
    internal sealed class InsideVisibility : IDetailBackend
    {
        readonly int view;
        public InsideVisibility(int view) => this.view = view;
        public void Apply(Building building, Detail from, Detail to) => Set(view, building, to);

        // each building's level in each Scene View (by a number of its own), and what was switched off here, by building
        static readonly Dictionary<Building, Dictionary<int, Detail>> levels = new Dictionary<Building, Dictionary<int, Detail>>();
        static readonly Dictionary<Building, Renderer[]> hidden = new Dictionary<Building, Renderer[]>();
        static readonly HashSet<Building> touched = new HashSet<Building>();
        // each building's inside renderers, found once (for 3000 houses that takes about a second) and again only when a
        // part of it is rebuilt
        static readonly Dictionary<Building, Renderer[]> insideOf = new Dictionary<Building, Renderer[]>();
        static bool queued;

        internal static int HiddenCount => hidden.Values.Sum(a => a.Length);
        internal static int HiddenBuildings => hidden.Count;
        /// <summary>Renderers switched on or off here so far (for the stress bench).</summary>
        internal static int Changes;

        /// <summary>The level wanted for a building in one view: its insides are left out when no view wants it in full.</summary>
        internal static void Set(int view, Building b, Detail level)
        {
            if (b == null) return;
            if (!levels.TryGetValue(b, out var byView)) levels[b] = byView = new Dictionary<int, Detail>();
            byView[view] = level;
            Update(b);
        }

        /// <summary>A Scene View closed: what only it wanted is undone.</summary>
        internal static void ForgetView(int view)
        {
            foreach (var b in levels.Keys.ToList())
                if (levels[b].Remove(view)) Update(b);
        }

        static void Update(Building b)
        {
            bool full = !levels.TryGetValue(b, out var byView) || byView.Count == 0 || byView.Values.Any(l => l == Detail.Full);
            if (full) Show(b);
            else if (!hidden.ContainsKey(b)) Hide(b);
        }

        /// <summary>Every building's insides found at once, when the mode starts, so the changes that follow cost little.</summary>
        internal static void Prepare(IEnumerable<Building> all)
        {
            foreach (var b in all) if (b != null) InsideOf(b);
        }

        static Renderer[] InsideOf(Building b)
        {
            if (insideOf.TryGetValue(b, out var rs) && rs.All(r => r != null)) return rs;
            var parts = InteriorOps.Interior(BuilderSystem.PartsUnder(new[] { b.gameObject }));
            insideOf[b] = rs = parts.Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<Renderer>(true)).Distinct().ToArray();
            return rs;
        }

        static void Hide(Building b)
        {
            var ours = new List<Renderer>();
            foreach (var r in InsideOf(b))
                if (RenderingOff.Hold(r)) ours.Add(r);
            hidden[b] = ours.ToArray();
            Changes += ours.Count;
        }

        static void Show(Building b)
        {
            if (!hidden.TryGetValue(b, out var rs)) return;
            hidden.Remove(b);
            foreach (var r in rs) RenderingOff.Release(r);
            Changes += rs.Length;
        }

        /// <summary>Everything switched off here drawn again, and every level forgotten.</summary>
        internal static void ShowAll()
        {
            foreach (var b in hidden.Keys.ToList()) Show(b);
            hidden.Clear();
            levels.Clear();
            touched.Clear();
            insideOf.Clear();
        }

        /// <summary>A part was rebuilt: its building's insides are found again (and left out again if they were).</summary>
        internal static void Touched(Component part)
        {
            if (part == null || (hidden.Count == 0 && insideOf.Count == 0)) return;
            var b = part.GetComponentInParent<Building>(true);
            if (b == null) return;
            insideOf.Remove(b);
            if (!hidden.ContainsKey(b)) return;
            touched.Add(b);
            if (queued) return;
            queued = true;
            EditorApplication.delayCall += () =>
            {
                queued = false;
                foreach (var t in touched.ToList())
                {
                    if (t == null || !hidden.ContainsKey(t)) continue;
                    Show(t);
                    Update(t);
                }
                touched.Clear();
            };
        }
    }
}
