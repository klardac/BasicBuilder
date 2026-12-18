# Basic Builder 2.43.1

*Türkçe: [README.tr.md](README.tr.md)*

A building tool for the Unity 6 editor. It makes walls, floors, doors, windows, niches, columns, stairs, railings,
roofs and mouldings from clean quad meshes whose UVs have the right texel density. Everything sits on the levels of a
building, every edit can be undone with Ctrl+Z, and a bake turns the result into plain objects (Ctrl+Z undoes it too, and a backup is kept).
It does not need Basic Cutter.

- [Install](#install)
- [Quick start](#quick-start)
- [Toolbar, shortcuts and workflow](#toolbar-shortcuts-and-workflow)
- [Buildings and levels](#buildings-and-levels)
- [Walls and floors](#walls-and-floors)
- [Doors, windows and niches](#doors-windows-and-niches)
- [Roofs](#roofs)
- [Columns](#columns)
- [Stairs](#stairs)
- [Railings](#railings)
- [Wall joins and mouldings](#wall-joins-and-mouldings)
- [Rooms and floor holes](#rooms-and-floor-holes)
- [Boolean cutters and imported meshes](#boolean-cutters-and-imported-meshes)
- [Library, styles and presets](#library-styles-and-presets)
- [Colliders](#colliders)
- [Bake and export](#bake-and-export)
- [Texel density and UVs](#texel-density-and-uvs)
- [Limits](#limits)

## Install

`Window > Package Manager > + > Install package from git URL...`

```
https://github.com/klardac/BasicBuilder.git?path=/Assets/BasicBuilder
```

Needs Unity 6 (tested with 6000.3). It only produces meshes, so it is made to work with the Built-in pipeline, URP and HDRP.

## Quick start

1. `Tools > Basic Builder > Create Building`. Set up the levels in the Building inspector.
2. `Draw Walls`: click corners. When the walls close a room, a floor is added.
3. `Place Openings`: click on walls to add doors and windows.
4. Add columns with `Place Columns`, stairs from `GameObject > Basic Builder`, railings with `Draw Railing`.
5. Select a closed wall and press **Add Roof**.
6. Drag materials onto faces. Set the texture scale in `Project Settings > Basic Builder`.
7. When you are done, `Tools > Basic Builder > Bake...`.

**To see a finished building,** run `Tools > Basic Builder > Create Sample Scene`. It makes a two-storey house with an L plan,
a tiled roof, stairs, a porch and a balcony, all of it editable. Beside it stands a test building with one of every part,
textured with an "F" so mirrored or turned UVs are easy to spot. The house uses the [library](#library-styles-and-presets),
which is installed first if it is not there yet.

## Toolbar, shortcuts and workflow

- **Toolbar:** in the Scene view (Overlays menu > Basic Builder). It has the active level, every tool, Library, Styles, Bake
  and the quick start (?).
- **Shortcuts** (`Edit > Shortcuts > Basic Builder`): Alt+Shift+W walls, F floor, R railing, O openings, C columns, S styles.
- **Right click in the Scene view:** on a wall, add a window, door or niche there, add or delete a corner, split the wall;
  on a floor, add a hole or a railing along its edge; on a roof, add a window or a chimney; select the level or bake.
- **Typed lengths:** while drawing, type a length (`3.5`) and press Enter: the next corner goes exactly that far towards
  the mouse. Click the length label beside a selected corner to type that side's length.
  `Project Settings > Basic Builder > Lengths In Centimetres` shows centimetres.
- **Snapping:** while drawing, the mouse snaps to the corners, middles and lines of walls and lines up with other corners
  (dashed guides). Shift: 45° steps. Ctrl: free.
- **Materials:** drag a material from the Project window or the library onto a face. It goes to that face only (a wall's front,
  back, top or reveal, a stair's sides, ...); the field that will change is shown at the mouse.
- **Plan image:** `Tools > Basic Builder > Add Plan Image` lays a floor plan on the level to trace. **Set Scale From Two
  Points:** click two points and type the real length. It is never baked or exported.
- **Measure:** click two points; or hover in a room for the clear width between two wall faces (Shift: along the wall).
- **Lengths** and **Rooms** on the toolbar show the length of every wall, and every room's name and net area.
- **Align:** `Tools > Basic Builder > Align` lines up or spreads out the selected objects along X or Z.
- **Problems:** `Tools > Basic Builder > Problems` lists every warning in the scene; click one to go to its part. Openings a
  wall had to leave out are outlined in red with the reason.
- **Mesh checks:** every mesh is checked as it is made, cuts of Boolean Cutters too: open edges, edges shared by more than two faces
  (non-manifold), faces turned inside out, degenerate triangles, broken or mirrored UVs and missing materials. A selected part's
  problems are marked in red in the Scene view; in the Problems list click one to go to it. **Check All** there also finds faces of
  different parts lying over each other. Turn it off with **Check Meshes** in the settings.

## Buildings and levels

- **Theme:** one asset with the materials of a whole building (`Create > Basic Builder > Building Theme`; the library has Brick, Modern and
  Rustic). Choose it in the Building inspector: parts use it wherever they have no material of their own. **Use The Theme Everywhere**
  takes the materials you gave by hand off, so everything follows the theme.
- **Moving and sizing:** columns, stairs, floor holes, rugs and what is on a roof have an orange square to move them on the grid, and columns
  and stairs onto the walls' corners and lines (Ctrl: freely). Dragging a size cube stretches that side and the other side stays; with
  Ctrl both sides stretch. A sloped roof's corners and sides work the same way.
- The Building inspector lists the levels: name, height, slab thickness and the active level, on which new parts are made.
  Levels stack by themselves: changing a level's height moves everything above it.
- **Add Level Above**, **Add Basement**, **Remove Active Level**; on each level **+** (copy it above) and **▲ ▼** (move it).
- **Repeat** (under the levels): copies one level or a run of levels, with everything on them, any number of times right above
  them; the levels above move up. When the run is the top of the building, only the new top keeps the roofs. One undo step.
- The eye hides a level, **G** ghosts it (hidden, drawn as lines) and **L** locks it. The Scene view can show all levels,
  the active one, or the active one and those below. None of this affects the game.
- `Move Selection To Active Level` moves objects to the active level and keeps their height above the floor.

## Walls and floors

- **Draw:** `Draw Walls` / `Draw Floor`. Clicking the first corner or pressing Enter finishes; Backspace removes the last corner,
  Esc cancels, a right click finishes and leaves the tool.
- **Paint** (press I in the Scene view): the first click takes the material of the face under the mouse, every click after
  paints a face with it; Ctrl + click takes another, Shift + click paints the inside of the room's walls. I or Esc leaves.
- **Dirt masks** (Settings > Dirt Masks): walls, floors, columns and stairs get vertex colours, red near the bottom (Dirt
  Height) and green in corners and along floor edges (Corner Width). The sample shader `Basic Builder/Lit Dirt` (and its
  material in Runtime/Shaders) darkens them; use it on your own materials.
- **Quick Actions**: select a part and a small bar at the Scene view's right offers what fits it (a wall: Add Opening, Add
  Moulding, Add Floor, Materials, Reverse, Bake; a floor, an opening, stairs, a column, a roof, a room, a house: theirs).
  Settings > Quick Actions turns it off.
- **Toolbar**: Settings > Basic Builder > Toolbar shows, hides and reorders its buttons, and can show icons only.
- **Counts**: the Building's inspector shows its triangles, quads, colliders, materials and meshes as you build.
- **Command Palette**: press Ctrl+K and type `bb:` (or Alt+Shift+Space): every tool, window, action on the selection and
  library item by name. The **Library** has a star on each item and a Favorites tab.
- **Select Similar** (right click a part): every part of its kind, those on its level, those using the material of
  the face clicked, those of the same size, or those with the same basic settings (the Quick Actions ones).
- **Probes, portals, foundation** (Building inspector): Add Reflection Probes fills each room with a box-projected probe;
  Add Occlusion Portals puts one in every door and window (a door's shuts with it); Foundation Depth hangs a skirt under
  the ground floor's outside (Foundation Material, else the outer wall's). New stairs get a Ramp collider.
- **History** (`Tools > Basic Builder > History`): bakes, house rebuilds, removed levels, applied arrays and mirrors of
  several objects are listed with the scene, each with a backup of its building (a prefab in `Assets/Basic Builder Backups`,
  the newest 10 per building kept by default; Settings > Backups To Keep). Each building has its own backups, even if two
  buildings share a name. **Undo To Here** undoes an operation and everything after it while those undo steps are still
  available in the current Unity session. **Restore** uses the building's backup key to find the right building (by name for
  backups from before 2.43) and backs up its current state first. **Save Checkpoint** keeps a backup outside the retention limit.
- **Mirror / Array** (toolbar): mirror the selection across the building's X, Y or Z, through its middle or a plane you
  drag (on the grid and walls; Ctrl: freely), in place or as a copy; also on the right-click menu. Basic Builder parts are
  mirrored by their settings (corners, stair turns, door hinges), never by a negative scale; other objects get one. Building
  parts are not mirrored upside down; a window mirrored onto another wall moves to it. **Add Array** gives the selection a
  live array: a line (count and spacing), spread between two ends, along a path of its own or a grid, on the axes you choose,
  spacing pivot to pivot or as a gap. Copies follow the original (prefabs stay prefabs); a window or door is copied along its
  wall and round corners, leaving out copies that do not fit; **Fill Wall** spreads a number of them (or as many as a
  spacing allows) across their straight stretch of wall, inside a start and end margin, centred. **Apply** keeps the copies and removes the array.
- **House:** click its corners like walls (square corners only, so L, T or U plans; two corners and Enter make a rectangle):
  a finished house inside them (its outer walls stay inside), one to three storeys, a hall from the front door that the
  rooms open onto, inside doors, windows, stairs going up from the hall with railings and one roof, in the Brick, Modern or
  Rustic theme. Its front faces the camera; drag its corner handles in the Scene view, or change the front, storeys, wall
  thickness or theme on the **House** component, and it is built again (it asks first if you changed it by hand).
- **Room:** click two opposite corners: a **Room** object whose walls (inside the corners), floor and, if you like, roof are
  its children. Size it in its inspector or with its cubes, move it with the blue square in the middle of its floor (it lands
  on other rooms' walls and the grid; Ctrl: freely). Where a room meets one moved or made before it, the two share one wall;
  where they overlap, the part of the newer one inside the older is cut away, its floor too. Openings on a cut-away wall are
  kept hidden and come back when the room moves out. **Room Above** puts the same room on the level
  above. A room reaching out from under the rooms of the level above gets a
  lean-to roof over that part. Shared walls take the inside material on both faces. Touching rooms with
  a roof share one roof (an L, a T...). Rooms join only when their sides are parallel.
- **Edit in the Scene view:** drag corners and side middles. Shift+click a side's middle adds a corner, Delete removes the selected one.
  Pull a selected corner's blue handle to round it (one segment: a chamfer; half the width: a half circle). The green
  arrow sets a wall's height.
- **Pull new sides:** the green **+** at a selected corner extends the wall from an end, or starts a new joined wall from
  a middle corner. The orange button on a side's middle adds a corner there (for a T).
- **Walls:** thickness; the drawn line is the wall's centre, front or back; the height comes from the level unless you set
  it; separate materials for the front, back, top and ends, and reveals. **Reverse Direction** swaps front and back. **Add Floor Under Loop**
  adds a floor out to a closed wall's outer face.
- **Rugs:** **Add Rug** on a floor (or right click it): it lies on the floor, with a border and rounded corners if you like.
- **Lower part:** drop a material on **Lower Part** for bathroom tiles, panelling or a stone base up to a height, on one face or both.
- **Material zones:** `Advanced > Material Zones` gives a stretch of a face another material, up to a height or all the way.
- **Floors:** the thickness comes from the level unless you set it; separate materials for the top, bottom and edge.
  **Add Railing Along The Edge** adds a closed railing 5 cm inside the edge. **Paint The Room's Walls** paints every
  wall face of the room at once, all the way or up to a height.
- **Texture Tiling (UV):** add this component to any part to scale, turn or shift its textures.

## Doors, windows and niches

- `Place Openings`: pick a kind, a shape (rectangle, arch, circle), a style or a prefab, and click on walls. A prefab's
  hole is sized to its model.
- An opening is a child of its wall and stays on it: it slides along, sits in the middle of the thickness, and a door
  stays on the floor.
- Holes are woven into the wall's quads: rectangles leave quads only, arches and circles get a ring of quads.
- With several selected: align them, give them one sill height, distribute or space them.
- **Reveal, trim and sill:** a reveal material of its own; a trim (frame) on the outside, inside or both, which follows arches and
  circles; a sill under a window. They are part of the wall's mesh.
- **Generated model:** **Add Generated Model** (or Model in the Place Openings panel) makes a frame with glass panes and bars,
  or a door leaf, that fits the hole and follows its size.
- **Windows** can have louvred **Shutters**, a **Flower Box** and an **Open Sash**. **Door leaves** can be plain, with 1 to 6 raised panels, or
  glazed above, with a **Handle**.
- **Doors that open:** with **Openable** on, the leaf turns on its hinges. Choose left, right or double leaves, the side it
  swings to and the angle. In Play mode the **Door** component has `Open()`, `Close()`, `Toggle()` and the events
  `opened` / `closed`, or **Open When Near** opens it when the player comes close. Works after a bake too.
- **Your own models:** add **Opening Frame** to a model (at the bottom middle of its frame, with its outer size). Fit To Model sizes
  the hole to it; with Scale To Hole the model follows the hole instead. Scripts on it keep working.

## Roofs

- Select a closed wall and press **Add Roof**, use Roof on the toolbar, or tick *Add a roof* in the Room tool.
- **The roof follows its wall:** move, reshape or thicken the wall, or change the level's height, and the roof goes along.
  **Follows Wall** in the roof's inspector shows the wall: clear it to move and reshape the roof by hand, or tie an older roof
  to its wall with **Follow The Wall Under It**.
- **Types:**

  | Type | Outline |
  |---|---|
  | **Flat**: a slab | any |
  | **Gable**: ridges along the wings, triangular gable walls at their ends | square corners (rectangle, L, T, U, ...) |
  | **Hip**: slopes on every side | square corners (rectangle, L, T, U, ...) |
  | **Shed**: one slope | a rectangle |

  An outline that does not suit the type gets a flat roof and a warning.
- Pitch, overhang, thickness and materials for the roof, underside, eaves and gables. On a rectangle **Ridge Across** turns a gable roof's
  ridge to the short side.
- Inside, the underside starts at the walls' inner top edge, so no ledge shows. **Ceiling** closes the room with a flat ceiling on
  top of the walls instead.
- **Roof windows:** **Add Roof Window** in the roof's inspector, or right click the roof where you want it. Move it over the roof
  and it settles on the slope there. It cuts its own hole and must fit on one slope.
- **Details:** **Gutters** with downpipes, **Ridge Tiles**, and a **Parapet** round a flat roof.
- **Solar:** **Add Solar Panels** (rows and columns of panels) or **Add Water Heater** (collectors with a tank along their top). They lie
  on the slope; on a flat roof they stand tilted.
- **Chimneys:** **Add Chimney**, or right click the roof. It stands on the slope and always rises over the ridge; **Down Into The
  House** takes it down to a fireplace.

## Columns

- `GameObject > Basic Builder > Column (Square)` / `Column (Round, Classical)`, or `Place Columns` to click them onto the grid.
  A column that is selected when the tool opens is copied.
- **Section:** rectangle (with rounded corners), round or polygon.
- **Rings:** the base and capital are profile rings. Drag the orange rings in the Scene view; click between two for a new one;
  Delete removes one. Two neighbouring rings rounded by half their distance make a torus.
- **They stretch like a 9-slice:** base and capital keep their size and depth, only the shaft grows.
- **Taper** and **Entasis** (needs Bands above 1), and the presets Plain, Pillar and Classical.

## Stairs

- `GameObject > Basic Builder > Stairs (Straight)`, `(L)` or `(U)`. The origin is the middle of the first step's front edge; stairs climb along +Z.
- **Modules:** flights and landings in any order; a landing goes straight on, turns left or right, or makes a U-turn.
- **Rise:** from the level, up to the next level's floor. **Auto Steps** picks the number of steps (17 for 3 m) and the flights share
  them. All risers are equal; a warning shows when they are uncomfortable.
- **Style:** Solid, Slab or Ramp (**Make It 1:12** for an accessible one); nosing; separate materials for steps, sides and underside.
- **Collider:** the steps, or a smooth ramp for character controllers.
- **Spiral:** `GameObject > Basic Builder > Spiral Stairs`: wedge steps round a pole with a helical railing.

## Railings

- `Draw Railing`, `GameObject > Basic Builder > Railing`, **Add Railing** in the stairs' inspector, or along a floor's edge.
- **Following stairs:** the railing keeps to its side of the stairs: up the nosings, round the landings, and along when they change.
- Square or round handrail, optional bottom rail, posts at sharp corners and at most **Max Post Spacing** apart, and an infill:
  balusters (never a gap wider than **Max Gap**), a panel, bars or none.
- **Post Caps:** flat, pyramid or ball. **Turned** balusters look lathe-made (about 200 triangles each).

## Wall joins and mouldings

- Two walls whose ends meet are mitred (L); a wall that ends on another stops at its face (T); three or more ends meet
  cleanly (Y, X). Thicknesses may differ. Switch it off with **Join Other Walls**.
- **Add Moulding...** on a wall: skirting, chair rail, cornice or string course on either face or both. It mitres at corners and stops
  at openings. The profile can be edited point by point.

## Rooms and floor holes

- `Add Floors To Rooms` gives every room on the active level that has none a floor. Rooms are found from any walls that touch or cross.
- **Stairwells:** a floor opens by itself where stairs come up, with **Headroom** (2.1 m) above the steps.
- **Add Hole** on a floor: a hole you can move, turn, resize and round.

## Boolean cutters and imported meshes

- `GameObject > Basic Builder > Boolean Cutter (Box / Cylinder / Sphere)` cuts the parts it touches and follows when you move it. Any
  closed, readable mesh will do.
- **Mode:** *Auto* weaves prisms that go square through a wall or floor into the quads, and cuts the rest as a boolean; *Woven*
  and *Boolean* force one. The inspector lists how each part was cut.
- **Cuts** picks the kinds of part, **Reveal Material** the cut's inner faces. A bake keeps the cuts and removes the cutters.
- `Cut Opening Into Selected Mesh` puts a window in an imported mesh (closed and Read/Write enabled). The original mesh is kept
  and comes back when the openings go.

## Library, styles and presets

- **Library:** `Tools > Basic Builder > Library > Open Library`. **Install Library** makes everything in
  `Assets/Basic Builder Library`, for the project's render pipeline:
  - 39 materials with 2K textures and normal maps: tiles, parquet, marble, concrete, brick, plaster, wood, adobe, paint, roof
    tiles, metal, slate, solar cells, rugs, frames, glass;
  - 26 windows, doors and niches to drag onto a wall;
  - 3 building themes.

  **Mine** holds your own materials: drop in a material or a texture (a `_Normal` texture beside it becomes its normal map). When a
  newer Basic Builder has a better library, the window offers to update it. **An update replaces your changes to the library's
  own files.**
- **Styles:** `Tools > Basic Builder > Styles`. An *Opening Style* keeps an opening's size, shape, trim, sill, materials and model; a *Wall
  Style* keeps thickness, height, materials and mouldings. Place, draw or apply them, or make one from the selected part.
- **Presets:** Library > My Presets saves any part's settings (not its corners) for other parts, and exports them as a `.unitypackage`.
- **Buildings and Room Templates:** Library > Buildings saves the selected building, or the selected rooms (one or several), with a
  picture, in `Assets/Basic Builder Presets`. Click one to place it at the middle of the Scene view: a building on its own, rooms on the
  selected level (they join the rooms they touch). Each copy is unlinked and edited on its own.
- **Building Manager** (`Tools > Basic Builder > Building Manager`): every building in the open scenes with its levels, rooms, triangles,
  colliders and state; search and filter; click, Ctrl- and Shift-click to pick several. Select/Frame, Rename, Hide, Show, Isolate, Lock,
  Duplicate, and for each picked building (all shown when none is picked): Bake (each on its own, with the Bake window's settings),
  Validate, Export OBJ (one file each), Save Prefab, Save As Preset, Probes & Portals, Restore (its latest backup), Set Theme and Set
  Colliders. A progress bar can stop it; what failed is listed at the end.

## Colliders

Each wall, floor, column and railing has its own **Collider**:

- **Simple** (new parts): the fewest boxes that leave a wall's openings free; boxes or a few convex pieces for a floor; a capsule or box
  for a column; a box per side for a railing. A part with a free-form cut uses its mesh instead.
- **Mesh:** exactly what is seen.
- **None.**

## Bake and export

- **Bake Selection**, **Bake Building** or the Bake button of a part: the mesh stays and Basic Builder's editable settings
  are removed. Before baking, Basic Builder saves a backup of the building in **History** and offers to save the scene if it
  has unsaved changes. In the current Unity session, Ctrl+Z undoes the bake in one step, including when meshes were combined.
  If the undo step is no longer available, restore the building's backup from **History**.
- `Bake...` has options:
  - **Mark Static:** batching, lightmaps, occlusion and reflection probes. Glass, railings and models never hide what is behind them.
  - **Merge:** **Separate** keeps parts as individual objects. **By Material**, **By Level** and **By Room** combine meshes by
    material, level or room. Combining meshes does not merge their colliders.
  - **Remove Hidden Faces:** drops faces pressed against another part.
  - **Share Identical Meshes** (Separate only): parts with the same mesh, such as a row of windows, use one mesh.
  - **Exterior Only:** leaves out what is never seen from outside: walls, doors, stairs, columns, railings and rugs wholly indoors
    (over a floor and under the level above or a roof), the faces of the walls two rooms share, reflection probes and portals. Floors
    and the outer walls' inner faces stay, for the view through the windows. **Keep Inside Colliders** keeps their colliders. A
    **Bake Scope** component (Auto, Exterior, Interior) on an object overrides it for it and its children. The window shows the
    triangles and colliders before and after.
  - **Generate LODs** (Separate, whole building): a LOD Group on the building, without new meshes: LOD0 everything, LOD1 without
    mouldings and rugs, LOD2 also without what is indoors and the railings. Colliders are not touched.
  - **Save Mesh Assets:** needed for prefabs and other scenes.
- Before a bake, every mesh check runs, faces of parts over each other too.
- **Export:** `Export Selection As OBJ...` (with its `.mtl` and a folder of textures, quads kept as quads) and `As FBX...` (with Unity's FBX
  Exporter package).
- **Small Parts Cast Shadows** in the settings: off makes the shadow pass cheaper.
- **Insides Of Selected Buildings Only** in the settings (off by default): in the editor, what an exterior-only bake would
  leave out (inside walls and their doors, inside stairs, railings, rugs) is drawn only for the selected buildings. With
  3000 houses a Scene View frame took about 104 ms instead of 178 ms. Colliders, saved scenes, play mode and builds are not
  affected. Limits: it uses `Renderer.forceRenderingOff`, which is not per camera, so in edit mode the Game view and camera
  previews leave the insides out too; a renderer switched off this way by something else is left alone.

## Texel density and UVs

`Project Settings > Basic Builder`:

- **Texel Density (px/m)**, 512 by default: a texture covers its size in pixels divided by this, so 1024 px covers 2 m.
- **Material Rules:** a density, a real-world size, a turn or an offset for one material.

How the UVs run:

- On walls U runs along the wall and V up the front, over the top and down the back, so textures turn the edge without a break.
  Corners, rounded ones too, neither tear nor stretch the texture.
- Floor tops are mapped in X/Z, so neighbouring floors line up, and their edges carry on from the top: tiles run over the edge.
- On columns and stairs V follows the profile over mouldings, nosings and steps.
- No face is ever mirrored.

**Texel Density Checker:** `Tools > Basic Builder > Texel Density Checker` shows a checker of 64 px squares and the density of the selected object.

## Large scenes

- **Use Forward+ with the GPU Resident Drawer.** In the URP asset: *GPU Resident Drawer: Instanced Drawing*; in its renderer:
  *Rendering Path: Forward+*; in Project Settings > Graphics: *BatchRendererGroup Variants: Keep All*. With 3000 houses (171,000
  renderers) the Scene View drew the whole town at 60 FPS instead of 10, a district at 113 instead of 27, a street walk at 89
  instead of 18. Forward+ alone gains nothing. Leave *GPU Occlusion Culling* off: it was 10-15 % slower here. Basic Builder
  does not change these settings for you.
- **Do not hide objects with the Scene View's visibility** (the eye in the Hierarchy) while the GPU Resident Drawer is on: one
  hidden object took the town from 60 to 26 FPS.
- **Performance Mode** (Settings > Large Scenes, off by default, for when the GPU Resident Drawer cannot be used): the
  insides of the buildings far from every Scene View camera, and not selected, are not drawn. Improves editor performance
  by hiding distant building interiors. Affects all editor cameras, including Game View. Automatically disabled when
  entering Play Mode. With 3000 houses and Forward: 16.6 FPS over the town instead of 10.7, 39.4 over a district instead
  of 26.6, 26.3 walking a street instead of 17.3. Nothing is saved or undone; bakes and exports see everything.
- **Performance Diagnostics** (under it) shows how the project draws and what to change.
- **City Preview** (Tools > Basic Builder > City Preview) draws the town in a window of its own, near buildings whole and far
  ones as proxies, boxes or merged regions. With 3000 houses and regions of 100 m: 82 FPS over the town, 117 over a district,
  47 walking a street (the Scene View with Forward: 10.7, 26.6, 17.3). It changes nothing in the scene; a click selects the
  building. Proxies are kept in Library/BasicBuilderCache (safe to delete).
- **Mesh Cache In Library** (Settings > Large Scenes, off by default) keeps the parts' meshes in the Library.
- **Compact Building Storage** (off by default) reduces serialized mesh data by regenerating geometry from building
  definitions and a local cache. Actual savings depend on scene composition. In our 3,000-house benchmark, scene size
  decreased by 3.5%. Opening a project without an existing cache can take significantly longer.
- **Box Colliders: Optimized** puts a part's boxes on one object per direction: with 3000 houses 384,000 objects instead
  of 591,000 and a scene file of 1113 MB instead of 1280 (13 % smaller), saved in 22 s instead of 24.5 and opened in 21.7 s
  instead of 25.4. The boxes stay under the part, on its layer, in its Rigidbody; a reference to one box object of a part
  does not survive the switch. Switching rebuilds the parts once (156 s with 3000 houses).
- Edits stay local: dragging a wall among 3000 houses took 16 ms a frame; undo and redo 70-90 ms; a refresh of everything
  with nothing changed (after a setting or a deletion at the top) 1.1 s; Rebuild All 48 s; a bake of all of it 3.3 min
  (it was 44).

## Limits

- Parts that are not baked keep their mesh in the scene: a prefab of them makes it again when placed. For a lasting prefab, bake with
  **Save Mesh Assets**.
- An opening cannot cross a sharp corner of a wall. Of two that overlap, the second is left out with a warning.
- Gable and hip roofs need square corners, shed roofs a rectangle.
- A woven cutter's outline must be star-shaped from its middle (boxes, cylinders, polygons). Booleans may leave thin triangles near curves.
- A slab stair's sides have one triangle per step; solid stairs are all quads.
- Mouldings have one profile along the wall and end with its joint.
