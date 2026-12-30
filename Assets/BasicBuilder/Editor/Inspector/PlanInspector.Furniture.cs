using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BasicBuilder.EditorTools
{
    // M9.7: a piece of furniture's Inspector (a prototype's; the UI is renewed in M10), and adding furniture to a room
    internal static partial class PlanInspector
    {
        static void Furniture(BuildingData d, PartId id)
        {
            if (!d.TryFind(id, out var part)) return;
            int i = part.index;
            var f = new PlanFields(d, PartKind.Furniture, i, id);
            var x = f.plan.furniture[i];
            Title("Furniture");
            if (Fold("Model"))
            {
                f.Enum("Source", x.source, (q, v) => q.furniture[i].source = v, "A generated model, or a prefab of your own.");
                if (x.source == FurnitureSource.Generated)
                {
                    f.Enum("Type", x.model.type, (q, v) => { q.furniture[i].model.type = v; q.furniture[i].model.size = FurnitureMesher.DefaultSize(v); });
                    f.Int("Style", x.model.style, (q, v) => q.furniture[i].model.style = v, 0, FurnitureMesher.Styles - 1);
                    f.Length("Width", x.model.size.x, (q, v) => q.furniture[i].model.size.x = v, 0.1f, 6f);
                    f.Length("Height", x.model.size.y, (q, v) => q.furniture[i].model.size.y = v, 0.1f, 4f);
                    f.Length("Depth", x.model.size.z, (q, v) => q.furniture[i].model.size.z = v, 0.1f, 6f);
                    f.Int("Seed", x.model.seed, (q, v) => q.furniture[i].model.seed = v, 0, 9999, "Varies the details (books, pillows).");
                    f.Toggle("Mirrored", x.model.mirrored, (q, v) => q.furniture[i].model.mirrored = v, "Its left and right swapped.");
                }
                else
                {
                    var prefab = (GameObject)EditorGUILayout.ObjectField("Prefab", x.prefab, typeof(GameObject), false);
                    if (prefab != x.prefab) PlanFields.Commit(d, "Furniture Prefab", q => q.furniture[i].prefab = prefab);
                    f.Number("Scale", x.scale, (q, v) => q.furniture[i].scale = v, 0.01f, 100f);
                    f.Enum("Play Mode", x.life, (q, v) => q.furniture[i].life = v, "Persistent: made once near the camera or a player, kept (its state is the game's). Stateless: back to a pool when they are gone.");
                }
            }
            if (Fold("Place"))
            {
                f.Enum("Anchor", x.anchor, (q, v) => Anchor(q, q.furniture[i], v), "Floor: follows its level's height. Wall: follows the wall. Ceiling: hangs from it. Free: stays where it is.");
                if (x.anchor == FurnitureAnchor.Wall)
                {
                    f.Length("Along", x.along, (q, v) => q.furniture[i].along = v, 0f, 100f, "From its edge's start.");
                    f.Length("Out From Face", x.offset, (q, v) => q.furniture[i].offset = v, 0f, 2f);
                }
                f.Length(x.anchor == FurnitureAnchor.Ceiling ? "Below Ceiling" : x.anchor == FurnitureAnchor.Free ? "Height" : "Above Floor", x.height, (q, v) => q.furniture[i].height = v, -5f, 30f);
                f.Angle("Rotation", x.rotation, (q, v) => q.furniture[i].rotation = v, -180f, 180f);
                var room = f.plan.rooms.Find(r => r.id == x.room);
                PlanFields.Info("Room", room != null ? room.name : "None");
                if (PlanFurnitureRules.OutsideItsRoom(f.plan, x)) EditorGUILayout.HelpBox("It is (partly) outside its room.", MessageType.Warning);
            }
            if (Fold("Collider", false)) f.Enum("Collider", x.collider, (q, v) => q.furniture[i].collider = v, "In Play Mode and in a bake.");
            if (x.source == FurnitureSource.Generated && Fold("Surfaces", false))
                for (int s = 0; s < FurnitureMesher.Slots; s++)
                {
                    int slot = s;
                    var mat = x.materials != null && slot < x.materials.Count ? x.materials[slot] : null;
                    f.Material(FurnitureMesher.SlotNames[slot], mat, (q, v) =>
                    {
                        var list = q.furniture[i].materials ??= new List<Material>();
                        while (list.Count <= slot) list.Add(null);
                        list[slot] = v;
                    }, "Empty: the default.");
                }
            Buttons(("Turn 90°", true, () => PlanFields.Commit(d, "Turn Furniture", q => q.furniture[i].rotation = Mathf.Repeat(q.furniture[i].rotation + 90f + 180f, 360f) - 180f)),
                    ("Delete", true, () => { if (DirectEdit.RemovePart(d, id)) DirectEdit.ClearSelection(); }),
                    ("Select Building", true, () => SelectBuilding(d)));
        }

        // a new anchor, the piece staying where it is (on a wall: the nearest wall face of its level)
        static void Anchor(BuildingPlan q, PlanFurniture x, FurnitureAnchor to)
        {
            BuildingPlanOps.FurniturePlace(q, x, out var at, out float yaw);
            int li = q.levels.FindIndex(l => l.id == x.level);
            float floor = li >= 0 ? q.levels[li].elevation : 0f;
            if (to == FurnitureAnchor.Wall)
            {
                if (!PlanFurnitureRules.NearestFace(q, x.level, at, out var wall, out var edge, out bool left, out float along)) return;
                x.wall = wall; x.edge = edge; x.left = left; x.along = along; x.offset = 0f; x.rotation = 0f;
            }
            else { x.position = at; x.rotation = x.anchor == FurnitureAnchor.Wall ? yaw : x.rotation; x.wall = x.edge = PartId.None; }
            if (to == FurnitureAnchor.Free && x.anchor != FurnitureAnchor.Free) x.height += floor;
            if (x.anchor == FurnitureAnchor.Free && to != FurnitureAnchor.Free) x.height -= floor;
            x.anchor = to;
        }

        /// <summary>The "Add Furniture" menu of a room: each model, at the room's middle, on its floor, one Undo step.</summary>
        static void AddFurnitureButton(BuildingData d, PartId room)
        {
            if (!GUILayout.Button("Add Furniture...", EditorStyles.miniButton)) return;
            var menu = new GenericMenu();
            PlanFurnitureRules.Menu(menu, "", type => { if (PlanFurnitureRules.AddToRoom(d, room, type).IsNone && PlanFurnitureRules.NoPlace != null) FurnitureCatalog.Place(type, 0, PlanFurnitureRules.NoPlace); });
            menu.ShowAsContext();
        }
    }
}
