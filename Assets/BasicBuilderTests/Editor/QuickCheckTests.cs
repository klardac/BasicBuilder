using System.Collections.Generic;
using System.Linq;
using System.Text;
using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>
    /// The quick check (buildings nothing shaping them changed in are passed over) gives what a full rebuild gives, edit
    /// after edit: in the building, beside it, a cutter, a wall outside any building, a setting.
    /// </summary>
    public class QuickCheckTests
    {
        readonly List<GameObject> made = new List<GameObject>();
        Building h1, h2, h3;
        BuilderWall loose;
        BuilderBooleanCutter cutter;

        static Building House(string name, Vector3 at)
        {
            var h = LevelOps.CreateBuilding(name, at);
            RoomLayout.Create(h.GetLevels()[0].transform, new Vector3(2f, 0f, 2f), Quaternion.identity, 4f, 4f, 0.2f, true);
            return h;
        }

        [SetUp]
        public void SetUp()
        {
            Undo.ClearAll();
            // three houses side by side, touching; a loose wall at the first; a cutter in the second's wall
            h1 = House("Quick 1", new Vector3(1500f, 0f, 0f));
            h2 = House("Quick 2", new Vector3(1504.2f, 0f, 0f));
            h3 = House("Quick 3", new Vector3(1520f, 0f, 0f));
            made.AddRange(new[] { h1.gameObject, h2.gameObject, h3.gameObject });
            var looseRoot = new GameObject("Quick Loose");
            made.Add(looseRoot);
            loose = PartOps.CreateWall(new[] { new PlanPoint(new Vector2(1500f, -2f)), new PlanPoint(new Vector2(1500f, 0f)) }, false, looseRoot.transform, 0.2f, "Loose");
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            made.Add(go);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.position = new Vector3(1506.2f, 1.2f, 0f);
            go.transform.localScale = new Vector3(0.8f, 0.8f, 1f);
            cutter = go.AddComponent<BuilderBooleanCutter>();
            FromUpdate();
            FromUpdate();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var g in made) if (g != null) Object.DestroyImmediate(g);
            made.Clear();
            Undo.ClearAll();
        }

        /// <summary>Every builder mesh and box collider of the test's objects, written out.</summary>
        string Snapshot()
        {
            var sb = new StringBuilder();
            foreach (var root in made.Where(g => g != null))
            {
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true).OrderBy(m => m.transform.GetSiblingIndex()).ThenBy(m => m.name))
                {
                    var m = mf.sharedMesh;
                    if (m == null || !m.name.StartsWith("Builder ")) continue;
                    sb.Append(mf.name).Append(' ').Append(m.vertexCount).Append(' ').Append(m.subMeshCount).Append('\n');
                    foreach (var v in m.vertices) sb.Append(v.x.ToString("0.0000")).Append(',').Append(v.y.ToString("0.0000")).Append(',').Append(v.z.ToString("0.0000")).Append(';');
                    foreach (var n in m.normals) sb.Append(n.x.ToString("0.000")).Append(n.y.ToString("0.000")).Append(n.z.ToString("0.000"));
                    foreach (var u in m.uv) sb.Append(u.x.ToString("0.000")).Append(u.y.ToString("0.000"));
                    for (int s = 0; s < m.subMeshCount; s++) sb.Append('|').Append(string.Join(",", m.GetTriangles(s)));
                    sb.Append(string.Join(",", mf.GetComponent<MeshRenderer>().sharedMaterials.Select(x => x != null ? x.name : "-"))).Append('\n');
                }
                foreach (var bc in root.GetComponentsInChildren<BoxCollider>(true))
                    // bounds would wait for the physics to catch up with a moved object: its own numbers and place instead
                    sb.Append("box ").Append(bc.transform.TransformPoint(bc.center).ToString("F3")).Append(bc.size.ToString("F3"))
                        .Append(bc.transform.rotation.eulerAngles.ToString("F1")).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>As the inspector and the tools change an object: recorded for undo, and marked changed.</summary>
        static void Edited(Object o)
        {
            Undo.FlushUndoRecordObjects();
            EditorUtility.SetDirty(o);
        }

        /// <summary>A refresh of everything as the editor's update starts it (the only one the quick check is used in).</summary>
        static void FromUpdate()
        {
            BuilderSystem.MarkDirty();
            BuilderSystem.RefreshPending();
        }

        void AssertSameAsFullRebuild(string after)
        {
            FromUpdate();
            var quick = Snapshot();
            BuilderSystem.RefreshAll(true);
            var full = Snapshot();
            Assert.AreEqual(full, quick, "after " + after);
            // and the keys stored again for the next step
            FromUpdate();
        }

        [Test]
        public void TheQuickCheck_GivesWhatAFullRebuildGives_EditAfterEdit()
        {
            int skipped = BuilderSystem.QuickSkipped;
            FromUpdate();
            Assert.Greater(BuilderSystem.QuickSkipped, skipped, $"with nothing changed the buildings are passed over (hot control {GUIUtility.hotControl}, {BuilderSystem.Why})");

            var w1 = h1.GetComponentsInChildren<BuilderWall>().First();
            Undo.RecordObject(w1, "Move");
            var p = w1.points[0]; p.position += new Vector2(0.3f, 0f); w1.points[0] = p;
            Edited(w1);
            AssertSameAsFullRebuild("a wall in the first house moved");

            var w2 = h2.GetComponentsInChildren<BuilderWall>().First();
            Undo.RecordObject(w2, "Thicker");
            w2.thickness += 0.1f;
            Edited(w2);
            AssertSameAsFullRebuild("a wall in the second house, touching the first, made thicker");

            Undo.RecordObject(cutter.transform, "Move Cutter");
            cutter.transform.position += new Vector3(0.5f, 0f, 0f);
            Edited(cutter.transform);
            AssertSameAsFullRebuild("the cutter moved");

            Undo.RecordObject(loose, "Move Loose");
            var lp = loose.points[1]; lp.position += new Vector2(0f, 0.5f); loose.points[1] = lp;
            Edited(loose);
            AssertSameAsFullRebuild("the loose wall moved");

            Undo.RecordObject(h3.transform, "Move House");
            h3.transform.position = new Vector3(1508.4f, 0f, 0f);
            Edited(h3.transform);
            AssertSameAsFullRebuild("the third house moved next to the second");

            var s = BuilderSettings.instance;
            bool uvs = s.lightmapUvs;
            try
            {
                s.lightmapUvs = !uvs;
                BuilderSettings.RaiseChanged();
                AssertSameAsFullRebuild("a setting changed");
            }
            finally
            {
                s.lightmapUvs = uvs;
                BuilderSettings.RaiseChanged();
            }

            var room = h1.GetComponentInChildren<BuilderRoom>();
            Undo.RecordObject(room, "Wider");
            room.width += 0.6f;
            Edited(room);
            AssertSameAsFullRebuild("a room made wider");

            // an array of a wall in the third house: copies made, then more of them
            var source = h3.GetComponentsInChildren<BuilderWall>().First();
            // shortcut: no box colliders on the copied wall: copies of a wall with them gain boxes refresh after refresh
            // (a fault of arrays of their own, not of the quick check); with them once that is mended
            Undo.RecordObject(source, "No Colliders");
            source.colliderType = PartCollider.None;
            Edited(source);
            AssertSameAsFullRebuild("a wall's colliders taken away");
            var array = ArrayOps.Add(source.gameObject);
            Edited(array);
            AssertSameAsFullRebuild("an array added");
            Undo.RecordObject(array, "More");
            array.count += 2;
            Edited(array);
            AssertSameAsFullRebuild("more copies");

            Undo.PerformUndo();
            AssertSameAsFullRebuild("an undo");
        }
    }
}
