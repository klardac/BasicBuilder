using System.Linq;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    /// <summary>
    /// Lighting and culling helpers for a building, made in one go from what it knows: a reflection probe filling each room
    /// (box projected), and an occlusion portal in every door and window (a door's opens and shuts with its leaves). Each
    /// press replaces what the last one made. One undo step.
    /// </summary>
    internal static class ProbeOps
    {
        public const string ProbesName = "Reflection Probes", PortalName = "Occlusion Portal";

        /// <summary>A reflection probe in every room the walls of each level enclose. Returns how many.</summary>
        public static int AddReflectionProbes(Building b)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup(), count = 0;
            foreach (var level in b.GetLevels())
            {
                var old = level.transform.Find(ProbesName);
                if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
                var rooms = RoomOps.FindRooms(level);
                if (rooms.Count == 0) continue;
                var holder = new GameObject(ProbesName);
                Undo.RegisterCreatedObjectUndo(holder, "Add Reflection Probes");
                holder.transform.SetParent(level.transform, false);
                float height = LevelOps.ClearHeight(level);
                foreach (var room in rooms)
                {
                    // the room's centre lines, less a little for the walls' halves
                    float x0 = room.Min(p => p.x), x1 = room.Max(p => p.x), z0 = room.Min(p => p.y), z1 = room.Max(p => p.y);
                    var go = new GameObject("Reflection Probe");
                    go.transform.SetParent(holder.transform, false);
                    go.transform.localPosition = new Vector3((x0 + x1) * 0.5f, height * 0.5f, (z0 + z1) * 0.5f);
                    var probe = go.AddComponent<ReflectionProbe>();
                    probe.mode = UnityEngine.Rendering.ReflectionProbeMode.Baked;
                    probe.boxProjection = true;
                    probe.size = new Vector3(Mathf.Max(0.1f, x1 - x0 - 0.2f), height, Mathf.Max(0.1f, z1 - z0 - 0.2f));
                    count++;
                }
            }
            Undo.SetCurrentGroupName("Add Reflection Probes");
            Undo.CollapseUndoOperations(group);
            return count;
        }

        /// <summary>An occlusion portal in every door and window of the building, the size of its hole. Returns how many.</summary>
        public static int AddOcclusionPortals(Building b)
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup(), count = 0;
            foreach (var o in b.GetComponentsInChildren<BuilderOpening>())
            {
                if (o.kind == OpeningKind.Niche || o.Wall == null) continue;
                var old = o.transform.Find(PortalName);
                if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
                var go = new GameObject(PortalName);
                Undo.RegisterCreatedObjectUndo(go, "Add Occlusion Portals");
                go.transform.SetParent(o.transform, false);
                var portal = go.AddComponent<OcclusionPortal>();
                var so = new SerializedObject(portal);
                so.FindProperty("m_Center").vector3Value = new Vector3(o.holeOffset.x, o.holeOffset.y + o.height * 0.5f, 0f);
                so.FindProperty("m_Size").vector3Value = new Vector3(o.width, o.height, o.Wall.thickness + 0.02f);
                so.ApplyModifiedPropertiesWithoutUndo();
                // a door's portal follows its leaves; windows and passages stay open
                var door = o.GetComponentInChildren<BuilderDoor>();
                portal.open = door == null || door.startOpen;
                if (door != null)
                {
                    Undo.RecordObject(door, "Add Occlusion Portals");
                    door.portal = portal;
                }
                count++;
            }
            Undo.SetCurrentGroupName("Add Occlusion Portals");
            Undo.CollapseUndoOperations(group);
            return count;
        }
    }
}
