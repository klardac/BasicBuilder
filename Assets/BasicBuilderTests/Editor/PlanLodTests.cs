using BasicBuilder.EditorTools;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.Tests
{
    /// <summary>M9.4e prototype: the levels are made apart from the building (its own mesh, plan and colliders kept), selected is LOD0, off takes them away.</summary>
    public class PlanLodTests
    {
        [TearDown] public void TearDown() { PlanLod.On = false; Selection.activeObject = null; }

        [Test]
        public void TheLevels_LeaveTheBuildingAsItWas_AndGoAwayWhenOff()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var d = PlanHouse.Create(Vector3.zero, HouseOptions.Box(11f, 9f, 2), "House");
            PlanMeshes.Build(d);
            var mesh = d.GetComponent<MeshFilter>().sharedMesh;
            string plan = JsonUtility.ToJson(d.Plan);
            int components = d.GetComponentsInChildren<Component>(true).Length;

            PlanLod.On = true;
            PlanLod.Flush();
            var holder = d.transform.Find(PlanLod.HolderName);
            Assert.IsNotNull(holder, "levels made");
            Assert.IsTrue((holder.gameObject.hideFlags & HideFlags.DontSave) != 0, "never saved");
            Assert.AreEqual(2, holder.GetComponent<LODGroup>().GetLODs().Length, "LOD2 first; LOD1 only when a camera needs it");
            PlanLod.Flush(one: true);
            var lods = holder.GetComponent<LODGroup>().GetLODs();
            Assert.AreEqual(3, lods.Length);
            Assert.AreSame(d.GetComponent<MeshRenderer>(), lods[0].renderers[0], "LOD0: the building's own renderer");
            int Tris(Renderer r) { var m = r.GetComponent<MeshFilter>().sharedMesh; int n = 0; for (int s = 0; s < m.subMeshCount; s++) n += (int)m.GetIndexCount(s) / 3; return n; }
            int t0 = Tris(lods[0].renderers[0]), t1 = Tris(lods[1].renderers[0]), t2 = Tris(lods[2].renderers[0]);
            Assert.LessOrEqual(t1, t0 * 0.35f, $"LOD1 at most 35% of LOD0 ({t1} of {t0})");
            Assert.LessOrEqual(t2, t0 * 0.07f, $"LOD2 at most 7% of LOD0 ({t2} of {t0})");
            Assert.AreSame(mesh, d.GetComponent<MeshFilter>().sharedMesh, "its own mesh kept");
            Assert.AreEqual(plan, JsonUtility.ToJson(d.Plan), "its plan kept");

            float cap = PlanLod.CapMB;
            try
            {
                PlanLod.CapMB = 0f;
                PlanLod.Flush(); // over the cap: LOD1 let go
                Assert.AreEqual(2, holder.GetComponent<LODGroup>().GetLODs().Length, "LOD1 let go past the cap");
                Assert.AreEqual(0, PlanLod.Stats().ones);
            }
            finally { PlanLod.CapMB = cap; }

            PlanLod.On = false;
            Assert.IsNull(d.transform.Find(PlanLod.HolderName), "off: gone");
            Assert.AreEqual(components, d.GetComponentsInChildren<Component>(true).Length);
        }
    }
}
