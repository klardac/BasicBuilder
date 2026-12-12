using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Builds a <see cref="BuilderHouse"/>: a level per storey, each split into rooms (<see cref="BuilderRoom"/>) that share their
    /// walls, with the front door, the living room, the stairs and the larger windows on its front, and one roof over the top.
    /// Its outer walls stay inside its size. The doors and windows come from the library, chosen by the building's theme.
    /// </summary>
    internal static class HouseOps
    {
        /// <summary>Where the doors and windows come from (the tests use a library of their own).</summary>
        internal static string LibraryFolder = Library.Folder;

        /// <summary>Plan of a house seen from its front: u along the front (left to right), v from the front back.</summary>
        sealed class Frame
        {
            public float w, d; // along the front, front to back
            public HouseSide front;
            public Transform level;

            public Vector2 Plan(float u, float v) => front switch
            {
                HouseSide.MinusZ => new Vector2(u - w * 0.5f, v - d * 0.5f),
                HouseSide.PlusZ => new Vector2(w * 0.5f - u, d * 0.5f - v),
                HouseSide.MinusX => new Vector2(v - d * 0.5f, w * 0.5f - u),
                _ => new Vector2(d * 0.5f - v, u - w * 0.5f),
            };

            public Vector2 Front(Vector2 p) => front switch
            {
                HouseSide.MinusZ => new Vector2(p.x + w * 0.5f, p.y + d * 0.5f),
                HouseSide.PlusZ => new Vector2(w * 0.5f - p.x, d * 0.5f - p.y),
                HouseSide.MinusX => new Vector2(w * 0.5f - p.y, p.x + d * 0.5f),
                _ => new Vector2(p.y + w * 0.5f, d * 0.5f - p.x),
            };

            public Vector3 World(float u, float v, float y = 0f)
            {
                var p = Plan(u, v);
                return level.TransformPoint(new Vector3(p.x, y, p.y));
            }

            public Vector2 FromWorld(Vector3 world)
            {
                var l = level.InverseTransformPoint(world);
                return Front(new Vector2(l.x, l.z));
            }
        }

        /// <summary>A room in the front's plan (its walls' centre lines).</summary>
        struct Area
        {
            public string name;
            public float u0, u1, v0, v1;
            public float U => (u0 + u1) * 0.5f;
            public float V => (v0 + v1) * 0.5f;
        }

        /// <summary>The doors and windows of a theme: front door, front windows, other windows, inside doors.</summary>
        static (string door, string front, string window, string inside) Styles(BuildingTheme theme) => (theme != null ? theme.name : "") switch
        {
            "Modern" => ("Glass Door", "Floor To Ceiling Window", "Modern Slim Window", "Interior Door"),
            "Rustic" => ("Arched Front Door", "Shuttered Window", "Cottage Window", "Interior Door"),
            _ => ("Oak Front Door", "Stone Surround Window", "Casement Window", "Interior Door"),
        };

        /// <summary>A new house: a building at the centre of its plan, built. One undo step.</summary>
        public static BuilderHouse Create(Vector3 centre, float width, float depth, int floors, float thickness, BuildingTheme theme, HouseSide front)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var b = LevelOps.CreateBuilding("House", centre);
            b.theme = theme;
            var h = b.gameObject.AddComponent<BuilderHouse>();
            h.width = Mathf.Max(3f, width);
            h.depth = Mathf.Max(3f, depth);
            h.floors = Mathf.Clamp(floors, 1, 3);
            h.thickness = Mathf.Max(0.05f, thickness);
            h.front = front;
            Build(h);
            Undo.SetCurrentGroupName("Create House");
            Undo.CollapseUndoOperations(group);
            return h;
        }

        /// <summary>The side of a plan nearest a point (the camera): the house's front.</summary>
        public static HouseSide Facing(Vector3 centre, Vector3 from)
        {
            Vector3 d = from - centre;
            return Mathf.Abs(d.x) > Mathf.Abs(d.z) ? d.x < 0f ? HouseSide.MinusX : HouseSide.PlusX : d.z < 0f ? HouseSide.MinusZ : HouseSide.PlusZ;
        }

        /// <summary>Whether the house was changed by hand since it was built (a rebuild would lose that).</summary>
        public static bool Edited(BuilderHouse h) => !string.IsNullOrEmpty(h.built) && h.built != Fingerprint(h);

        /// <summary>Builds the house again from its settings: its levels are emptied and filled. Recorded for undo.</summary>
        public static void Build(BuilderHouse h)
        {
            var b = h.GetComponent<Building>();
            // a level per storey, emptied
            foreach (var l in b.GetLevels())
                if (l.index < 0 || l.index >= h.floors) Undo.DestroyObjectImmediate(l.gameObject);
                else foreach (var c in l.transform.Cast<Transform>().ToList()) Undo.DestroyObjectImmediate(c.gameObject);
            while (b.GetLevels().Count < h.floors) LevelOps.AddLevel(b, true);
            var levels = b.GetLevels();
            Undo.RecordObject(b, "Build House");
            b.activeLevel = levels[0];

            bool sideways = h.front == HouseSide.MinusX || h.front == HouseSide.PlusX;
            float t = h.thickness;
            var f = new Frame { w = sideways ? h.depth : h.width, d = sideways ? h.width : h.depth, front = h.front };
            var styles = Styles(b.theme);

            // the rooms: a living room (and a kitchen) at the front, smaller rooms behind
            float a0 = t * 0.5f, a1 = f.w - t * 0.5f, b0 = t * 0.5f, b1 = f.d - t * 0.5f;
            float Grid(float x) => Mathf.Round(x / 0.05f) * 0.05f;
            bool back = b1 - b0 >= 7f;
            float vSplit = back ? Grid(b0 + (b1 - b0) * 0.55f) : b1;
            bool kitchen = a1 - a0 >= 8f;
            float uSplit = kitchen ? Grid(a0 + (a1 - a0) * 0.6f) : a1;
            var areas = new List<Area> { new Area { name = "Living Room", u0 = a0, u1 = uSplit, v0 = b0, v1 = vSplit } };
            if (kitchen) areas.Add(new Area { name = "Kitchen", u0 = uSplit, u1 = a1, v0 = b0, v1 = vSplit });
            int backRooms = back ? Mathf.Max(1, Mathf.RoundToInt((a1 - a0) / 4f)) : 0;
            for (int k = 0; k < backRooms; k++)
                areas.Add(new Area { name = "Room " + (k + 1), u0 = k == 0 ? a0 : Grid(a0 + (a1 - a0) * k / backRooms), u1 = k == backRooms - 1 ? a1 : Grid(a0 + (a1 - a0) * (k + 1) / backRooms), v0 = vSplit, v1 = b1 });

            Rect foot = Rect.zero; // the stairs, in the front's plan
            BuilderStairs stairs = null;
            for (int li = 0; li < levels.Count; li++)
            {
                var level = levels[li];
                f.level = level.transform;
                bool ground = li == 0, top = li == levels.Count - 1;
                var rooms = new List<BuilderRoom>();
                foreach (var a in areas)
                {
                    var c = f.Plan(a.U, a.V);
                    float x = sideways ? a.v1 - a.v0 : a.u1 - a.u0, z = sideways ? a.u1 - a.u0 : a.v1 - a.v0;
                    string name = ground ? a.name : a.name == "Living Room" ? "Landing" : a.name == "Kitchen" ? "Bedroom" : "Bedroom " + a.name.Substring(5);
                    rooms.Add(RoomLayout.Create(level.transform, new Vector3(c.x, 0f, c.y), Quaternion.identity, x - t, z - t, t, top, name));
                }
                var living = areas[0];

                // the stairs go up from the living room, along its outer end (or its back) wall
                if (ground && levels.Count > 1)
                    stairs = Stairs(f, rooms[0], new Rect(living.u0 + t * 0.5f, living.v0 + t * 0.5f, living.u1 - living.u0 - t, living.v1 - living.v0 - t), out foot);
                var keepOut = foot.width > 0f ? new Rect(foot.x - 0.4f, foot.y - 0.4f, foot.width + 0.8f, foot.height + 0.8f) : Rect.zero;
                bool Free(float u, float v, float half) => keepOut.width <= 0f || !(u + half > keepOut.xMin && u - half < keepOut.xMax && v > keepOut.yMin - 0.2f && v < keepOut.yMax + 0.2f);

                // the front door, clear of the stairs
                float door = living.U;
                if (!Free(door, b0, 0.6f)) door = Mathf.Min(living.u1 - 1f, (foot.xMax + living.u1) * 0.5f);
                Open(f, ground ? styles.door : styles.front, door, b0);
                // windows: more at the front, one or two on the other sides
                foreach (var a in areas)
                {
                    if (a.v0 <= b0 + 1e-3f)
                    {
                        float len = a.u1 - a.u0 - t;
                        int n = Mathf.Max(1, Mathf.FloorToInt(len / 2.4f));
                        for (int k = 0; k < n; k++)
                        {
                            float u = a.u0 + t * 0.5f + len * (k + 0.5f) / n;
                            if (Mathf.Abs(u - door) > 1.3f && (!ground || Free(u, b0, 0.6f))) Open(f, styles.front, u, b0);
                        }
                    }
                    if (a.v1 >= b1 - 1e-3f)
                    {
                        float len = a.u1 - a.u0 - t;
                        int n = len >= 4.5f ? 2 : 1;
                        for (int k = 0; k < n; k++)
                        {
                            float u = a.u0 + t * 0.5f + len * (k + 0.5f) / n;
                            if (len >= 1.6f && (!ground || Free(u, b1, 0.6f))) Open(f, styles.window, u, b1);
                        }
                    }
                    foreach (float end in new[] { a0, a1 })
                        if (Mathf.Abs(a.u0 - end) < 1e-3f || Mathf.Abs(a.u1 - end) < 1e-3f)
                        {
                            float len = a.v1 - a.v0 - t;
                            if (len >= 1.6f && (!ground || Free(end, a.V, 0.6f))) Open(f, styles.window, end, a.V);
                        }
                }
                // inside doors: living room to kitchen, each back room to the room in front of it (else to its neighbour)
                if (kitchen) Open(f, styles.inside, uSplit, Grid((b0 + vSplit) * 0.5f));
                for (int k = 0; k < backRooms; k++)
                {
                    var a = areas[areas.Count - backRooms + k];
                    float u = a.U;
                    if (kitchen && Mathf.Abs(u - uSplit) < 0.7f) u = uSplit + (u < uSplit ? -0.7f : 0.7f);
                    if (!Free(u, vSplit, 0.5f))
                    {
                        float past = keepOut.xMax + 0.5f;
                        if (past < a.u1 - 0.6f) u = past;
                        else { if (k + 1 < backRooms) Open(f, styles.inside, a.u1, a.V); continue; }
                    }
                    Open(f, styles.inside, Grid(u), vSplit);
                }

                // the stairwell above: a railing on its open sides
                if (li == 1 && stairs != null) StairwellRailing(f, rooms[0], stairs, level.slabThickness);
                if (top)
                    foreach (var r in rooms)
                        foreach (var roof in r.GetComponentsInChildren<BuilderRoof>())
                        {
                            roof.pitch = 35f;
                            roof.overhang = 0.4f;
                            roof.gutters = roof.ridgeTiles = true;
                        }
            }
            BuilderSystem.RefreshAll(true);
            Undo.RecordObject(h, "Build House");
            h.built = Fingerprint(h);
            EditorUtility.SetDirty(h);
        }

        /// <summary>A library door or window on the wall through a point of the front's plan (centre lines).</summary>
        static void Open(Frame f, string style, float u, float v)
        {
            var s = Library.Style(style, LibraryFolder);
            if (s == null) return;
            Vector3 at = f.World(u, v);
            BuilderWall wall = null;
            foreach (var w in f.level.GetComponentsInChildren<BuilderWall>())
            {
                var l = w.transform.InverseTransformPoint(at);
                var q = new Vector2(l.x, l.z);
                int n = w.closed ? w.points.Count : w.points.Count - 1;
                for (int i = 0; i < n && wall == null; i++)
                {
                    Vector2 a = w.points[i].position, e = w.points[(i + 1) % w.points.Count].position;
                    float k = Mathf.Clamp01(Vector2.Dot(q - a, e - a) / Mathf.Max(1e-8f, (e - a).sqrMagnitude));
                    if ((a + (e - a) * k - q).magnitude < 0.03f) wall = w;
                }
                if (wall != null) break;
            }
            if (wall == null) return;
            var go = new GameObject(style);
            Undo.RegisterCreatedObjectUndo(go, "Build House");
            go.transform.SetParent(wall.transform, false);
            go.transform.position = f.World(u, v, s.kind == OpeningKind.Door ? 0f : s.sillHeight);
            StyleOps.Apply(s, go.AddComponent<BuilderOpening>());
        }

        /// <summary>
        /// Stairs in a room (its inside in the front's plan): along its left end wall going back, or along its back wall going
        /// right, straight or turning back, whichever fits first. Their footprint comes out in the front's plan.
        /// </summary>
        static BuilderStairs Stairs(Frame f, BuilderRoom room, Rect inside, out Rect foot)
        {
            var st = StairOps.Create(StairPreset.Straight, room.transform, Vector3.zero);
            var options = new[] { (StairPreset.Straight, true), (StairPreset.Straight, false), (StairPreset.UShape, true), (StairPreset.UShape, false) };
            foot = Rect.zero;
            for (int oi = 0; oi < options.Length; oi++)
            {
                var (preset, up) = options[oi];
                StairOps.ApplyPreset(st, preset);
                // they climb towards the corner: the bottom step is out in the room, where it can be reached
                Vector2 dir = up ? f.Plan(0f, -1f) - f.Plan(0f, 0f) : f.Plan(-1f, 0f) - f.Plan(0f, 0f);
                st.transform.SetPositionAndRotation(f.level.position, f.level.rotation * Quaternion.LookRotation(new Vector3(dir.x, 0f, dir.y)));
                var lay = StairMesher.Plan(BuilderSystem.Describe(st));
                Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
                foreach (var pl in lay.modules)
                    foreach (float along in new[] { 0f, pl.length })
                        foreach (float across in new[] { pl.acrossMin, pl.acrossMax })
                        {
                            var q = f.FromWorld(st.transform.TransformPoint(pl.Point(along, across, 0f)));
                            min = Vector2.Min(min, q);
                            max = Vector2.Max(max, q);
                        }
                Vector2 size = max - min;
                // room to walk up to the bottom step
                bool fits = up ? size.x + 0.4f <= inside.width && size.y + 0.92f <= inside.height
                               : size.x + 0.92f <= inside.width && size.y + 0.6f <= inside.height;
                if (!fits && oi < options.Length - 1) continue; // the last one goes in anyway
                // against the left end wall up to the front, or against the back wall up to the left end
                Vector2 to = up ? new Vector2(inside.xMin + 0.02f, inside.yMin + 0.02f) : new Vector2(inside.xMin + 0.02f, inside.yMax - 0.02f - size.y);
                Vector2 shift = to - min;
                Vector2 move = f.Plan(shift.x, shift.y) - f.Plan(0f, 0f);
                st.transform.position += f.level.TransformVector(new Vector3(move.x, 0f, move.y));
                foot = new Rect(to, size);
                if (fits) break;
            }
            Undo.RecordObject(st, "Build House");
            st.style = StairStyle.Slab;
            BuilderSystem.Refresh(st, true);
            RailingOps.ForStairs(st, RailingSide.Left); // the side away from the wall
            return st;
        }

        /// <summary>A railing round the stairwell the stairs cut into the floor above, on its sides away from the walls and the arrival.</summary>
        static void StairwellRailing(Frame f, BuilderRoom room, BuilderStairs st, float slab)
        {
            var floor = room.GetComponentsInChildren<BuilderFloor>().FirstOrDefault();
            if (floor == null) return;
            var well = FloorHoles.Collect(floor, slab).FirstOrDefault(hole => hole.name.StartsWith("Stairwell"));
            if (well == null) return;
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
            foreach (var n in well.outline)
            {
                var q = f.FromWorld(floor.transform.TransformPoint(new Vector3(n.p.x, 0f, n.p.y)));
                min = Vector2.Min(min, q);
                max = Vector2.Max(max, q);
            }
            min -= Vector2.one * 0.05f;
            max += Vector2.one * 0.05f;
            var c = new[] { min, new Vector2(max.x, min.y), max, new Vector2(min.x, max.y) };
            // sides: 0 front, 1 right, 2 back, 3 left; leave out the one on a wall and the one the stairs arrive at
            Vector3 end = st.transform.TransformDirection(StairMesher.Plan(BuilderSystem.Describe(st)).endDir);
            Vector2 e = f.FromWorld(st.transform.position + end) - f.FromWorld(st.transform.position);
            int arrive = Mathf.Abs(e.x) > Mathf.Abs(e.y) ? e.x > 0f ? 1 : 3 : e.y > 0f ? 2 : 0;
            var inside = room.transform;
            var keep = Enumerable.Range(0, 4).Where(i => i != arrive && !OnWall(f, c[i], c[(i + 1) % 4], room)).ToList();
            var runs = new List<List<Vector2>>();
            foreach (int i in keep)
            {
                if (runs.Count > 0 && runs[runs.Count - 1].Last() == c[i]) runs[runs.Count - 1].Add(c[(i + 1) % 4]);
                else runs.Add(new List<Vector2> { c[i], c[(i + 1) % 4] });
            }
            if (runs.Count > 1 && runs[runs.Count - 1].Last() == runs[0][0]) { runs[runs.Count - 1].AddRange(runs[0].Skip(1)); runs.RemoveAt(0); }
            // the stairs arrive at a wall: leave a way off at the top, beside them
            foreach (var run in runs)
                foreach (int k in new[] { 0, run.Count - 1 })
                    if (run[k] == c[arrive] || run[k] == c[(arrive + 1) % 4])
                    {
                        Vector2 next = run[k == 0 ? 1 : run.Count - 2];
                        float len = (next - run[k]).magnitude;
                        run[k] = Vector2.MoveTowards(run[k], next, Mathf.Min(1f, len * 0.6f));
                    }
            foreach (var run in runs)
            {
                var pts = run.Select(q => { var l = inside.InverseTransformPoint(f.World(q.x, q.y)); return new PlanPoint(l.x, l.z); }).ToList();
                RailingOps.Create(pts, false, inside, Vector3.zero, "Stairwell Railing");
            }
        }

        /// <summary>Whether a side lies along the room's walls (within their thickness and a little).</summary>
        static bool OnWall(Frame f, Vector2 a, Vector2 b, BuilderRoom room)
        {
            Vector2 mid = (a + b) * 0.5f;
            var l = room.transform.InverseTransformPoint(f.World(mid.x, mid.y));
            var h = RoomLayout.Half(room);
            float reach = room.thickness + 0.1f;
            Vector3 dl = room.transform.InverseTransformDirection(f.World(b.x, b.y) - f.World(a.x, a.y));
            bool alongX = Mathf.Abs(dl.x) > Mathf.Abs(dl.z);
            return alongX ? Mathf.Abs(Mathf.Abs(l.z) - h.y) < reach : Mathf.Abs(Mathf.Abs(l.x) - h.x) < reach;
        }

        /// <summary>What the house's parts look like now (their settings and places, not their meshes).</summary>
        static string Fingerprint(BuilderHouse h) => Print(h.transform, false, c => c is BuilderHouse || c is Building);

        /// <summary>What a hierarchy looks like now (its settings and places, not its meshes), the root's own place left out or not.</summary>
        internal static string Print(Transform root, bool withRoot, System.Func<Component, bool> skip)
        {
            var sb = new StringBuilder();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t != root || withRoot)
                    sb.Append(t.name).Append(t.gameObject.activeSelf).Append(t.GetSiblingIndex())
                      .Append(F(t.localPosition)).Append(F(t.localEulerAngles)).Append(F(t.localScale)).Append('|');
                foreach (var c in t.GetComponents<MonoBehaviour>())
                {
                    if (c == null || skip(c)) continue;
                    var p = new SerializedObject(c).GetIterator();
                    for (bool more = p.NextVisible(true); more; more = p.NextVisible(true))
                    {
                        if (p.name == "signature" || p.name == "m_Script") continue;
                        switch (p.propertyType)
                        {
                            case SerializedPropertyType.Float: sb.Append(p.floatValue.ToString("0.###")); break;
                            case SerializedPropertyType.Integer: case SerializedPropertyType.Enum: sb.Append(p.intValue); break;
                            case SerializedPropertyType.Boolean: sb.Append(p.boolValue ? '1' : '0'); break;
                            case SerializedPropertyType.ObjectReference: sb.Append(p.objectReferenceValue != null ? p.objectReferenceValue.name : "-"); break;
                            case SerializedPropertyType.Vector2: sb.Append(F(p.vector2Value)); break;
                            case SerializedPropertyType.String: sb.Append(p.stringValue); break;
                        }
                        sb.Append(',');
                    }
                }
            }
            return Hash128.Compute(sb.ToString()).ToString();
        }

        static string F(Vector3 v) => $"{v.x:0.###};{v.y:0.###};{v.z:0.###}";
    }

    [CustomEditor(typeof(BuilderHouse))]
    internal sealed class BuilderHouseEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            var h = (BuilderHouse)target;
            var b = h.GetComponent<Building>();
            InspectorUI.Header("House", $"{Units.Length(h.width)} × {Units.Length(h.depth)}, {h.floors} storey(s)", null, "House");
            serializedObject.Update();
            var names = Library.Themes.Select(t => t.name).ToArray();
            int theme = b.theme != null ? System.Array.IndexOf(names, b.theme.name) : -1;
            EditorGUI.BeginChangeCheck();
            using (InspectorUI.Section("House", "Change anything and the house is built again: its levels are emptied and filled."))
            {
                foreach (var (name, label) in new[] { ("width", "Width"), ("depth", "Depth"), ("thickness", "Wall Thickness") })
                {
                    var p = serializedObject.FindProperty(name);
                    EditorGUILayout.DelayedFloatField(p, InspectorUI.Tip(p, label));
                }
                EditorGUILayout.PropertyField(serializedObject.FindProperty("floors"), new GUIContent("Storeys"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("front"), new GUIContent("Front", "The side with the front door: the living room, the stairs and the larger windows follow it."));
                theme = EditorGUILayout.Popup(new GUIContent("Theme", "The building's materials, and the doors and windows that go with them."), theme, names);
            }
            bool rebuild = GUILayout.Button(new GUIContent("Build Again", "Builds the house again from these settings."));
            if (!EditorGUI.EndChangeCheck() && !rebuild) return;
            if (HouseOps.Edited(h) && !EditorUtility.DisplayDialog("Build the house again?",
                    "The house was changed by hand since it was built: building it again loses those changes (Undo brings them back).", "Build Again", "Cancel"))
            {
                serializedObject.Update();
                GUIUtility.ExitGUI();
            }
            HistoryOps.Record("Build House", new[] { h.gameObject }, true);
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            serializedObject.ApplyModifiedProperties();
            if (theme >= 0 && (b.theme == null || b.theme.name != names[theme]))
            {
                Undo.RecordObject(b, "House Theme");
                b.theme = Library.Theme(names[theme]);
            }
            HouseOps.Build(h);
            Undo.SetCurrentGroupName("Build House");
            Undo.CollapseUndoOperations(group);
            GUIUtility.ExitGUI();
        }
    }
}
