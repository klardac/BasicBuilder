# Basic Builder

An editor-only building tool for Unity 6: walls, floors, doors, windows, niches and columns built from clean quad meshes with texel-density-correct UVs, organised in building levels. Works with the Built-in pipeline, URP and HDRP (it only produces meshes) and does not need [Basic Cutter](https://github.com/klardac/BasicCutter).

Preview (0.4.0). Railings and modular stairs are coming next.

## Features

- **Levels:** a building is a stack of levels (height, slab thickness, basements). Changing a level's height moves everything above it. Show all levels, the active one only, or the active one and those below it.
- **Walls and floors:** draw them by clicking corners on the active level, then edit them in the Scene view. You can drag corners and edge middles, add and delete corners, and round or chamfer any corner (a radius of half the width makes a half circle). Wall height follows the level. Everything can be undone.
- **Openings:** windows, doors and niches (rectangle, arch, circle) are woven into the wall's quad grid. Rectangular openings leave all quads; round ones get a ring of quads. Openings slide along their wall, and can be aligned, given a sill height, distributed or spaced. Window and door prefabs can be used.
- **Columns:** square, round or polygonal, with a base and a capital made of profile rings. Drag the rings in the Scene view, add and delete rings, and round them (two rings rounded by half their distance make a torus). Base and capital keep their size while the shaft stretches (9-slice), and mouldings keep their depth on any section. Taper, entasis and presets (plain, pillar, classical) are included. A Place Columns tool puts them on the grid.
- **UVs:** metric, unfolded UVs. Textures wrap over edges, around rounded corners and into reveals without jumps or mirroring. Texel density is set per project and per material. Includes a texel density checker and lightmap UVs.
- **Bake:** keep the current mesh and remove the settings.

## Install

**Window > Package Manager > + > Install package from git URL...**

```
https://github.com/klardac/BasicBuilder.git?path=/Assets/BasicBuilder
```

Then try **Tools > Basic Builder > Create UV Test Scene**, or **Create Building** and **Draw Walls**.

Requires Unity 6 (tested with 6000.3).

## Documentation

The guide (in Turkish) is in [Assets/BasicBuilder/README.md](Assets/BasicBuilder/README.md) and is included in the package.

## Repository layout

| Folder | Contents |
|---|---|
| `Assets/BasicBuilder` | The tool (the package). |
| `Assets/BasicBuilderTests` | EditMode tests and a snapshot script (not shipped). |
| `Assets/BasicBuilderDemo` | Test textures and materials made by the UV test scene. |

## License

[CC BY-NC 4.0](LICENSE.md): free to use and modify with credit, but not for commercial use.
