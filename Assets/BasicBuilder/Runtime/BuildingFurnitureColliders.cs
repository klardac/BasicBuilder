using System;
using System.Collections.Generic;
using UnityEngine;

namespace BasicBuilder
{
    /// <summary>M9.9: one generated piece of furniture's collider, as a bake leaves it: where it is (the holder's space), a box or a convex mesh.</summary>
    [Serializable]
    public struct FurnitureColliderSpec
    {
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 center, size;
        /// <summary>A convex mesh collider's mesh; none: a box (<see cref="center"/>, <see cref="size"/>).</summary>
        public Mesh mesh;
    }

    /// <summary>
    /// M9.9: a baked building's generated furniture colliders in a player (no editor code). They are made, from a pool shared by
    /// every building, when a player (tagged Player, or in <see cref="Actors"/>) or the main camera comes within
    /// <see cref="ActivateDistance"/> of the building, and go back to the pool past <see cref="ReleaseDistance"/>. Checked every
    /// frame, so a player moved somewhere else at once has them there in the next frame (or at once with <see cref="Tick"/>).
    /// <see cref="permanent"/>: all made when it is enabled and kept. Prefab furniture is not here: its instances keep their own.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BuildingFurnitureColliders : MonoBehaviour
    {
        [Tooltip("The generated furniture's colliders, made by the bake: where each is, a box or a convex mesh.")]
        public List<FurnitureColliderSpec> colliders = new List<FurnitureColliderSpec>();
        /// <summary>The building's extent in this object's space (what the distance is measured to).</summary>
        [Tooltip("The building's extent in this object's space: the colliders are made when a player comes within 60 m of it, put back past 75 m.")]
        public Bounds area;
        /// <summary>All the colliders made once and kept (no pool).</summary>
        [Tooltip("All the colliders made once and kept, rather than made near the players from a pool.")]
        public bool permanent;

        public static float ActivateDistance = 60f, ReleaseDistance = 75f;
        /// <summary>Physics actors besides the objects tagged Player (a game adds its own: vehicles, thrown things).</summary>
        public static readonly List<Transform> Actors = new List<Transform>();
        public static int Made, Reused;

        public bool IsAwake => awake;

        readonly List<Collider> taken = new List<Collider>();
        bool awake;

        static readonly List<BuildingFurnitureColliders> all = new List<BuildingFurnitureColliders>();
        static readonly Stack<BoxCollider> boxes = new Stack<BoxCollider>();
        static readonly Stack<MeshCollider> hulls = new Stack<MeshCollider>();
        static readonly List<Vector3> near = new List<Vector3>();
        static GameObject[] tagged = new GameObject[0];
        static float taggedAt = -1f;
        static int ticked = -1;
        static Transform pool;

        void OnEnable()
        {
            all.Add(this);
            if (permanent) Wake();
        }

        // its colliders stay (off with it; Unity refuses moving children while it is turned off): put back when it is far again
        void OnDisable() => all.Remove(this);

        void Update()
        {
            if (Time.frameCount != ticked) Check(false);
        }

        /// <summary>Every building's colliders brought up to where the players are now (call it after moving one far).</summary>
        public static void Tick() => Check(true);

        // the players found again when asked (Tick), else twice a second
        static void Check(bool find)
        {
            ticked = Time.frameCount;
            near.Clear();
            foreach (var t in Actors) if (t != null) near.Add(t.position);
            if (find || Time.unscaledTime - taggedAt > 0.5f || taggedAt < 0f)
            {
                taggedAt = Time.unscaledTime;
                try { tagged = GameObject.FindGameObjectsWithTag("Player"); } catch (UnityException) { tagged = new GameObject[0]; }
            }
            foreach (var go in tagged) if (go != null && go.activeInHierarchy) near.Add(go.transform.position);
            var cam = Camera.main;
            if (cam != null) near.Add(cam.transform.position);
            float on = ActivateDistance * ActivateDistance, off = Mathf.Max(ActivateDistance, ReleaseDistance);
            off *= off;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var b = all[i];
                if (b == null || b.permanent) continue;
                var world = new Bounds(b.transform.TransformPoint(b.area.center), Vector3.Scale(b.area.size, b.transform.lossyScale));
                float d = float.PositiveInfinity;
                foreach (var q in near) d = Mathf.Min(d, world.SqrDistance(q));
                if (!b.awake && d <= on) b.Wake();
                else if (b.awake && d > off) b.Sleep();
            }
        }

        void Wake()
        {
            if (awake) return;
            awake = true;
            foreach (var s in colliders)
            {
                Collider c;
                if (s.mesh != null)
                {
                    var m = Take(hulls, () => New<MeshCollider>());
                    m.convex = true;
                    m.sharedMesh = s.mesh;
                    c = m;
                }
                else
                {
                    var bc = Take(boxes, () => New<BoxCollider>());
                    bc.center = s.center;
                    bc.size = s.size;
                    c = bc;
                }
                var t = c.transform;
                t.SetParent(transform, false);
                t.localPosition = s.position;
                t.localRotation = s.rotation;
                t.localScale = Vector3.one;
                c.gameObject.layer = gameObject.layer;
                c.gameObject.SetActive(true);
                taken.Add(c);
            }
        }

        void Sleep()
        {
            if (!awake) return;
            awake = false;
            foreach (var c in taken)
            {
                if (c == null) continue;
                c.gameObject.SetActive(false);
                if (pool == null) { var p = new GameObject("Basic Builder furniture colliders (pool)"); pool = p.transform; }
                c.transform.SetParent(pool, false);
                if (c is BoxCollider bc) boxes.Push(bc);
                else if (c is MeshCollider mc) hulls.Push(mc);
            }
            taken.Clear();
        }

        static T Take<T>(Stack<T> from, Func<T> make) where T : Collider
        {
            while (from.Count > 0) { var c = from.Pop(); if (c != null) { Reused++; return c; } }
            Made++;
            return make();
        }

        static T New<T>() where T : Collider => new GameObject("Furniture collider").AddComponent<T>();
    }
}
