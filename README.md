# Basic Builder

An editor-only building tool for Unity 6: walls, floors, doors, windows, niches, columns, stairs, railings, roofs and mouldings built from clean quad meshes with texel-density-correct UVs, organised in building levels. Works with the Built-in pipeline, URP and HDRP (it only produces meshes) and does not need [Basic Cutter](https://github.com/klardac/BasicCutter).

Version 2.41.0.

## Features

- **Levels:** a building is a stack of levels (height, slab thickness, basements). Changing a level's height moves everything above it. Show all levels, the active one only, or the active one and those below it.
- **Walls and floors:** draw them by clicking corners on the active level, then edit them in the Scene view. You can drag corners and edge middles, add and delete corners, and round or chamfer any corner (a radius of half the width makes a half circle). Wall height follows the level. Everything can be undone.
- **Openings:** windows, doors and niches (rectangle, arch, circle) are woven into the wall's quad grid. Rectangular openings leave all quads; round ones get a ring of quads. Openings slide along their wall, and can be aligned, given a sill height, distributed or spaced. Window and door prefabs can be used. Each opening can have its own reveal material, a trim (frame) on either face and a sill.
- **Columns:** square, round or polygonal, with a base and a capital made of profile rings. Drag the rings in the Scene view, add and delete rings, and round them (two rings rounded by half their distance make a torus). Base and capital keep their size while the shaft stretches (9-slice), and mouldings keep their depth on any section. Taper, entasis and presets (plain, pillar, classical) are included. A Place Columns tool puts them on the grid.
- **Stairs:** modular flights and landings (straight, left, right, U-turn) in any order. The rise comes from the level and is shared by even risers (auto step count with a comfort check). Solid or slab style, nosing, and a mesh or ramp collider. Textures run up each riser, over the nosing and along the tread without a seam.
- **Railings:** drawn on the level, along a floor's edge, or following a side of stairs (up the nosings and around landings). Square or round handrails, posts at corners and at a maximum spacing, and balusters (never a gap wider than asked), panels or bars as infill.
- **Roofs and mouldings:** flat, shed, gable and hip roofs that follow their wall, over L, T and U plans too; skirtings, cornices and string courses along walls.
- **Library:** 39 ready-made materials (2K procedural textures with normal maps: tiles, parquet, marble, concrete, brick, drywall, wood, adobe, paint, clay and metal roofs, slate, frames, glass), 26 window, door and niche prefabs, and 3 themes that change a whole building's materials. Drag a prefab onto a wall and it becomes an opening; drag a material onto a face.
- **Joints, checks and workflow:** walls of different thicknesses and Y/X joints meet cleanly; bake checks for overlapping faces and open edges; hide, ghost and lock levels; part presets; per part texture tiling; your own window and door models fitted to openings; material zones and one-click room painting; ramps; simple colliders per part (boxes for walls, floors and railings, a capsule or box for columns) or mesh.
- **Doors and tracing:** doors that open in Play mode (single or double leaf, by script or when someone comes near), snapping to walls while drawing, a plan image to trace with two-point scale, room names and areas, a measure tool, a problems list.
- **Inspectors and shortcuts:** redrawn inspectors (summaries, cards, material swatches, icon buttons, previews), Scene view right-click actions on walls and floors, a two-click Room tool, Library search, always-on wall lengths.
- **Export and bake:** OBJ export (FBX through Unity's FBX Exporter), bake with optional combining by material, level or room, copy and reorder levels, preset export/import, your own materials in the Library, align and distribute.
- **Boolean Cutter:** any closed mesh (box, cylinder, sphere or your own) cuts the parts it touches and follows when moved. Prisms that go square through a wall or floor are woven into the quad grid like openings (windows, doors, niches, floor holes of any outline, with rings of quads); other shapes are true booleans whose cut faces are filled with quads again. Imported meshes with a Cut Target are cut too.
- **More:** stairwells cut into floors, floor holes, wall joins (L and T), generated window and door models, spiral stairs, room detection, and openings in imported meshes.
- **Workflow:** a Scene view toolbar, shortcuts, a style library (saved windows, doors and walls), material drag and drop onto faces, typed lengths, warnings shown in the Scene view, and a quick start window.
- **UVs:** metric, unfolded UVs. Textures wrap over edges, around rounded corners and into reveals without jumps or mirroring. Texel density is set per project and per material. Includes a texel density checker and lightmap UVs.
- **Undo and bake:** every edit can be undone with Ctrl+Z and the meshes follow at once. A bake is final: it keeps the current mesh, removes the settings and cannot be undone. The Bake window can also mark the parts static and save their meshes as assets for prefabs; every part stays its own object.

## Install

**Window > Package Manager > + > Install package from git URL...**

```
https://github.com/klardac/BasicBuilder.git?path=/Assets/BasicBuilder
```

Then try **Tools > Basic Builder > Create Sample Scene** (a finished house), or **Create Building** and **Draw Walls**.
See [CHANGELOG.md](Assets/BasicBuilder/CHANGELOG.md) for what changed in each version.

Requires Unity 6 (tested with 6000.3).

## Documentation

The guide is in [Assets/BasicBuilder/README.md](Assets/BasicBuilder/README.md) ([Turkish](Assets/BasicBuilder/README.tr.md)) and is included in the package.

## Repository layout

| Folder | Contents |
|---|---|
| `Assets/BasicBuilder` | The tool (the package). |
| `Assets/BasicBuilderTests` | EditMode tests and a snapshot script (not shipped). |
| `Assets/BasicBuilderDemo` | Test textures and materials made by the sample scene. |

## License

[CC BY-NC 4.0](LICENSE.md): free to use and modify with credit, but not for commercial use.
