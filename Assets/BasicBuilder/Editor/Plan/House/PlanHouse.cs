using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// 3.0's House Generator (M5): options to a finished 3.0 building in one Undo step, with no 2.x object on the way.
    /// <c>HouseOptions → HouseLayoutSolver → HouseLayout → PlanHouseWriter → BuildingPlan → HouseValidator</c>; only a plan
    /// that passed goes into the scene, so a house that cannot be built leaves the scene as it was. The building it makes is
    /// an ordinary 3.0 building: every wall, room and door can be changed by hand, and nothing builds it again.
    /// </summary>
    internal static class PlanHouse
    {
        /// <summary>Why the last <see cref="Create"/> or <see cref="Generate"/> gave up, or null.</summary>
        internal static string LastProblem;

        /// <summary>The house's plan, checked; null (and why in <see cref="LastProblem"/>) when it cannot be built. Touches no scene.</summary>
        public static BuildingPlan Generate(HouseOptions o) => Generate(o, out _);

        internal static BuildingPlan Generate(HouseOptions o, out HouseLayout layout)
        {
            layout = null;
            LastProblem = HouseLayoutSolver.Problem(o);
            if (LastProblem != null) return null;
            var probe = PlanHouseWriter.Levels(o);
            var ways = o.floors >= 3 ? new[] { HouseOps.UpperWay.Stacked, HouseOps.UpperWay.Opposite, HouseOps.UpperWay.InRoom } : new[] { HouseOps.UpperWay.Stacked };
            string last = null;
            foreach (var way in ways)
            {
                var L = HouseLayoutSolver.Solve(o, way, probe);
                if (L == null) { last = $"no room for the stairs ({way})"; continue; }
                var p = PlanHouseWriter.Structure(L, out last);
                if (p == null) continue;
                HouseLayoutSolver.Openings(L, p);
                last = HouseValidator.Check(L, p);
                if (last != null) continue;
                layout = L;
                LastProblem = null;
                return p;
            }
            LastProblem = o.floors >= 3
                ? $"A three-storey house cannot fit within this layout while keeping accessible stairs and rooms. Try a larger outline or fewer storeys. ({last})"
                : $"The house was not built: {last}. Try a larger outline or fewer storeys.";
            return null;
        }

        /// <summary>
        /// A new 3.0 house at <paramref name="position"/> (its plan's origin), one Undo step, selected; null when it cannot be
        /// built (<see cref="LastProblem"/>), and then nothing is made.
        /// </summary>
        public static BuildingData Create(Vector3 position, HouseOptions o, string name = "House")
        {
            var p = Generate(o, out _);
            if (p == null) return null;
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            var go = new GameObject(name);
            go.transform.position = position;
            StageUtility.PlaceGameObjectInCurrentStage(go);
            var d = go.AddComponent<BuildingData>();
            d.SetPlan(p);
            BuildingIds.Claim(d);
            Undo.RegisterCreatedObjectUndo(go, "Create House");
            // your own door model: an instance in each door, anchored to it
            for (int i = 0; i < p.openings.Count; i++)
                if (p.openings[i].fill == OpeningFill.Prefab) PlanOpeningPlace.Instance(d, p.openings[i].id, p.openings[i].prefab);
            PlanMeshes.Build(d);
            Undo.SetCurrentGroupName("Create House");
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = go;
            return d;
        }
    }
}
