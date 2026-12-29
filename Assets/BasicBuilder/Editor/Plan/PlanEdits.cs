using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Every change to a 3.0 building's plan goes through <see cref="Edit"/>: one Undo step, and the plan left as it was when the
    /// change fails or would break it. A plan this version cannot read is never touched.
    /// </summary>
    internal static class PlanEdits
    {
        public static bool Edit(BuildingData data, string label, Func<BuildingPlan, bool> change)
        {
            if (data == null) return false;
            if (!data.Usable)
            {
                Debug.LogWarning($"{data.name}: its building plan is of another version or broken, so it is left as it is.", data);
                return false;
            }
            BuildingIds.Claim(data);
            string before;
            using (PlanTiming.Time("edit: plan copied")) before = JsonUtility.ToJson(data.Plan);
            using (PlanTiming.Time("edit: anchors before")) Anchors.BeforeEdit(data);
            using (PlanTiming.Time("edit: Undo record")) Undo.RecordObject(data, label);
            bool ok;
            using (PlanTiming.Time("edit: change")) ok = change(data.Plan);
            using (PlanTiming.Time("edit: validate")) ok = ok && BuildingPlanOps.Validate(data.Plan);
            // M7.9b: an opening's array fits its side, or the edit is refused with why
            if (ok && PlanArrays.OpeningsFit(data.Plan) is string unfit) { ok = false; BuilderToolRouter.Refuse(unfit); }
            if (!ok) JsonUtility.FromJsonOverwrite(before, data.Plan);
            data.Changed();
            if (ok)
            {
                EditorUtility.SetDirty(data);
                int lost;
                using (PlanTiming.Time("edit: anchors follow")) lost = Anchors.Follow(data, data.Plan, true);
                if (lost > 0) Debug.LogWarning($"{data.name}: {lost} anchored object(s) lost their part and stay where they are.", data);
            }
            return ok;
        }
    }

    /// <summary>A copied building (duplicate, paste, prefab instance) gets an id of its own; its parts keep theirs.</summary>
    [InitializeOnLoad]
    internal static class BuildingIds
    {
        static BuildingIds()
        {
            ObjectChangeEvents.changesPublished += (ref ObjectChangeEventStream stream) =>
            {
                for (int i = 0; i < stream.length; i++)
                {
                    if (stream.GetEventType(i) != ObjectChangeKind.CreateGameObjectHierarchy) continue;
                    stream.GetCreateGameObjectHierarchyEvent(i, out var created);
                    if (EditorUtility.InstanceIDToObject(created.instanceId) is GameObject go)
                        foreach (var d in go.GetComponentsInChildren<BuildingData>(true)) Claim(d);
                }
            };
        }

        /// <summary>Gives <paramref name="data"/> a new building id when another loaded building has the same one.</summary>
        public static bool Claim(BuildingData data)
        {
            if (data == null || data.Plan == null || EditorUtility.IsPersistent(data)) return false;
            foreach (var other in Object.FindObjectsByType<BuildingData>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (other == data || other.Id != data.Id) continue;
                Undo.RecordObject(data, "New Building Id");
                data.Plan.building = PartId.New();
                data.Changed();
                EditorUtility.SetDirty(data);
                return true;
            }
            return false;
        }
    }
}
