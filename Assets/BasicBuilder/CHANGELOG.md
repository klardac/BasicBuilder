# Changelog

All notable changes to Basic Builder. Dates are when the version was prepared.

## [2.43.1] - 2026-12-16

### Fixed
- A building copied with its backup key (Ctrl+D, copy and paste, an array, a mirror) shared the other's backup folder,
  and keeping only the newest backups could throw away the other's. Before each backup, a building that shares its key
  with another in the open scenes gets one of its own, unless its folder is the one there. Buildings Duplicate and
  Save As Preset no longer copy the key.
- History: Restore of an operation put the backup in place of the first building of that name, which could be another
  building of the same name. It now goes in place of the building with the backup's key (by name only for backups
  from before 2.43). Restore in the list of a building's backups goes in place of that building.
- Buildings > Restore put back the oldest backup, not the latest.
- Backups were ordered by name: two of one second were put in the order of their labels, and "name 1" (the later)
  before "name". They are now ordered by the time in the name, then by when the file was written, so keeping only
  the newest and the latest backup are right.

### Faster
- Bake with Combine removes the merged parts without an undo record each (they are on the bake's undo step already,
  as in 2.42 without Combine). Bake, undo, redo, undo tested for every Combine mode.

## [2.43.0] - 2026-12-16

### Fixed
- Backups of buildings of the same name were kept in one folder, and keeping only the newest could throw away another
  building's backups (with 3000 houses of one name, a bake threw away 2999 of them, in 177 s). Each building now has a
  folder of its own (its name and a key kept on it, which a restored backup brings back); the folder by name alone is
  still listed and never thrown away from. A copied building gets a key of its own at its next backup.

### Checked before release
- Every EditMode test (452), and: bake, undo, redo, undo again; backups kept apart and restored in place; Rebuild All
  and the refresh of everything give the same meshes and colliders; Compact Building Storage gets the meshes back after
  opening with the cache in memory, on disk, or lost.
- Undo inside a bake: the baked buildings' whole hierarchies are put on the bake's undo step first
  (RegisterFullObjectHierarchyUndo); what the bake removes is then destroyed without an undo record each. Undoing brings
  back every part, opening, array, copy and collider (tested), as before.

### Measured (3000 houses)
- Bake: 197 s (2640 s before 2.42, 357 s in 2.42).
- Since 2.39.0: refresh of everything with nothing changed 10.0 s, now 1.1 s; undo 734 ms, now 89 ms; redo 762 ms, now
  86 ms; Rebuild All 125 s, now 48 s; bake 44 min, now 3.3 min. With Box Colliders: Optimized the scene file is 1113 MB
  instead of 1280 and has 384,000 objects instead of 591,000.

### Next (not in this release)
- Performance Mode's first switch on (1-3 s), City Preview's first frame (2.1 s), finding the renderers and bounds again
  instead of keeping them (about 1 s), City Preview's P99 walking a street (42 ms; aim under 33).
- The first refresh after opening a scene (about 18 s; aim under 10).
- Rebuild All under 30 s: floors (10.7 s), opening models (10.5 s) and railings (9.0 s) could share what is worked out
  as walls now do; floor edges (6.9 s).
- Hidden faces in a bake (60 s, 20 ms a building): buildings built the same way could share the work.

## [2.42.0] - 2026-12-16

### Changed
- A bake of many buildings writes their backups in one go (one asset import for all), with old backups thrown away once
  per building afterwards; a building's backup folder is listed from the disk instead of searched in the asset database.
  A plain building (not a prefab instance) is saved as it is, without a copy made and deleted. Each scene's history is
  found once for the whole bake.
- Inside a bake, what goes (the parts' components, openings, floor holes, arrays, cutters, inside parts) is destroyed
  without an undo record each: the whole state of the baked buildings is already on the bake's undo step, and undoing
  it brings all of it back as before. Each record had grown slower with the number before it.
- Extra collider holders (see 2.40.1) are removed only when they look as the builder makes them; one with anything else
  in it stays.

### Measured (default bake options)
- 100 houses 14.0 s before, now 6.4 s; 500 houses 137.9 s before, now 36.9 s; 1000 houses over 48 min before (stopped),
  now 95 s; 3000 houses 2640 s before, now 357 s. Of it, with 3000 houses: backups 261 s, hidden faces 60 s.

## [2.41.0] - 2026-12-16

### Changed
- Rebuild All makes each different mesh once afresh in its pass (it no longer takes one built before it), then shares it
  with every part built the same way, as before.
- A wall built the same way as one already built in the pass takes what the wall mesher worked out for that one (unless
  something was refused or warned of), instead of working it out again.
- The box colliders of a part built again take its old box objects again (moved and resized) instead of deleting them
  and making new ones; only those left over go.
- Check Meshes checks a mesh once for all the parts sharing it (in its own space, then moved onto each part); a part that
  is scaled, mirrored or cut is checked on its own, as before.
- A part's convex collider pieces are counted once per refresh pass to know whether another part still uses their mesh
  (it was a search of the whole scene for every piece).

### Measured (3000 houses)
- Rebuild All: 125 s before, now 48 s. Walls 64.5 s before, now 9.5 s (the mesher 25.7 s before, now 0.3 s; their box
  colliders 17.4 s before, now 1.5 s); checking the meshes 29.5 s before, now under 1 s. Of 147,000 parts 724 meshes are
  made, the rest shared; making them (with lightmap UVs) takes 9.3 s.

## [2.40.1] - 2026-12-16

### Fixed
- An array of a room's wall or floor: the room took the copies for walls (or floors) of its own that no piece needed,
  moved what was on them to the original and deleted them; the array made them again from the original, so its box
  colliders grew four times at every refresh (4, 16, 64, 256). The room now leaves an array's copies alone, and the
  colliders of a wall or floor it removes go with it.
- Parts that already gained extra collider holders lose them on their next build (only the builder's own holders, by
  name; colliders of yours stay).
- Tested on a small scene: 100 refreshes and 20 rebuilds keep the boxes (Standard and Optimized), more and fewer copies
  and their undo and redo, saving and opening again, a bake.

## [2.40.0] - 2026-12-16

### Changed
- Undo and redo look first at the buildings their undo step was seen changing (change events and recorded property
  modifications, kept per undo step), then at every other building a few a frame, so a change the step made unseen is
  still followed. A step never seen, or one whose object is gone, looks at every building as before.
- The editor's refresh of everything (after a setting, a scene opened, a top object deleted, an undo it could not place)
  keeps the list of parts between refreshes and passes over the buildings in which nothing that shapes them changed
  since they were last found up to date: their own and their neighbours' change counts and transforms, and what reaches
  in from outside (settings, materials, meshes and model assets, cutters, parts outside buildings). Their rooms and
  arrays are not laid out again either. A refresh a script calls (BuilderSystem.RefreshAll) still looks at everything.
- Changing a lighting, audio or other asset that buildings do not use no longer marks every building changed.
- Building places are remembered again only for buildings that moved, were rebuilt or are new.
- Box colliders (and their holder) are on their part's layer, and follow it when it changes. They used to be on
  Default.

### Added
- BuilderSystem.Settle(): what an undo left to look at later, and a pending refresh, done at once. Called before a scene
  is saved, a bake, an OBJ export and a player build.

### Measured (3000 houses)
- Undo 734 ms before, now 67-114 ms; redo 762 ms before, now 74-93 ms.
- Refresh of everything from the editor with nothing changed: 10.0 s before, now 1.1 s (finding the parts 910 ms before,
  now 7 ms; remembering places 1.2 s before, now 0.27 s; rooms 610 ms before, now 22 ms; arrays 114 ms before, now 1 ms).
- Storage and colliders compared (save, open, first refresh after opening):
  Standard + Standard boxes: 1280 MB, 591,000 objects, 24.5 s, 25.4 s, 17.9 s;
  Standard + Optimized boxes: 1113 MB, 384,000 objects, 22.0 s, 21.7 s, 18.4 s;
  Compact + Optimized boxes: 1067 MB, 384,000 objects, 24.9 s, 21.6 s, 18.3 s.
  Unity's allocated memory after opening stayed at 2.5-2.6 GB in all three.

## [2.39.0] - 2026-12-16

### Added
- Settings > Large Scenes > Compact Building Storage (off by default): the parts' meshes are kept in the Library (the mesh
  cache), not in the scene file. While the scene is saved they are left out (only those the cache holds), and put back at
  once, so the open scene keeps them. When it is opened, the first refresh takes them from the cache, or builds them again.
  A player build builds or takes them for its copy of each scene; play mode, bakes and prefab exports work on the open
  scene. A scene saved for the first time keeps its meshes.

### Measured (3000 houses)
- The scene file: 1235 MB instead of 1280 (3.5 % smaller): the 147,000 parts share only 723 different meshes (22 MB), so
  the file is mostly objects and components. Opening took 33.5 s either way.
- The first refresh after opening: 18.3 s standard; compact with the cache in memory 18.8 s, read from disk 19.8 s (reading
  0.24 s), with no cache (everything built again) 137 s.

## [2.38.0] - 2026-12-16

### Added
- Settings > Large Scenes > Mesh Cache In Library (off by default): every part's mesh is kept in
  Library/BasicBuilderCache/Meshes once by the signature it was built from (256 files), written when a scene is saved. A
  part that has lost its mesh gets it back from there, only when the signature worked out from what it is now matches. A
  broken, older or half-written file is ignored and written again; Rebuild All never reads it. Performance Diagnostics
  shows its size, with Clear Mesh Cache and Clear Proxy Cache.
- Settings > Large Scenes > Box Colliders: Standard (as built, the default), Deduplicate (a box exactly like another of the
  same part is left out) or Optimized (boxes of a part with the same section that meet are merged, and a part's boxes of
  one direction share one object). Openings stay open: only boxes with the same section along their whole face merge.
  Trigger colliders are never touched.
- City Preview draws far buildings as regions of 200 m by default (50 and 100 m remain).

### Measured (3000 houses)
- Writing the whole cache: 2.6 s (723 meshes, 22 MB); again with nothing changed: 2 ms.
- Box colliders, Optimized: 324,000 boxes on 117,000 objects instead of 324,000 (tidied in 19 s); the builder's own
  layout already left no two boxes to merge.

## [2.37.0] - 2026-12-16

### Added
- City Preview: Far Buildings > Regions merges the buildings of a region (50, 100 or 200 m squares; 100 by default) into
  one mesh, a sub-mesh a material: from their proxies, or from their boxes when all of them are far. A building belongs to
  the one region its middle is in, so it is never drawn twice. A region with a selected or near building is drawn building
  by building. A region whose building changed or moved is made again, a few a frame. Clicking still selects the building.

### Measured (3000 houses, City Preview with its frame drawn by the GPU, against the Scene View with Forward)
- Regions of 100 m: 82 FPS over the town (Scene View 10.7), 117 over a district (26.6), 47 walking a street (17.3).
  Regions of 200 m: 87, 119 and 54 (longest street frame 66 ms, P99 42 ms); of 50 m: 80, 71 and 31.
- A region made again after one building moved: 0.1-8 ms; the frame 11-24 ms. Regions and proxies in memory: 8-21 MB.

## [2.36.0] - 2026-12-16

### Added
- Tools > Basic Builder > City Preview: the open scene's buildings in a window of their own, each as much as its distance
  needs (whole, from outside only, a proxy, a box). It has its own camera and preview scene: the Scene View, the Game view
  and the scene are not touched, and Performance Mode and Insides Of Selected Buildings Only do not change it. A click
  selects the building in the scene; Show In Scene View takes the Scene View there.
- Proxies: a building's outer walls, roofs, floors and columns merged into one mesh. Kept in memory (never saved) and in
  Library/BasicBuilderCache/Proxies by what they are made of, so equal houses share one and a broken or older file is made
  again. A few are made each frame; the window says while it is still making them.
- Far buildings as boxes, one at a time or instanced.

### Measured (3000 houses)
- Over the town, as instanced boxes: 91 FPS (the Scene View with Forward: 10.7). Over a district or a street, building by
  building, it gains nothing (26.9 and 17.6 FPS): use Regions (2.37.0).
- The window's first frame: 2.1 s; proxies for a district (174 near enough to need one, 162 shared): 1.0 s.

## [2.35.0] - 2026-12-16

### Added
- Settings > Large Scenes > Performance Mode (off by default): the insides (what an exterior-only bake leaves out) of the
  buildings that no Scene View camera is near and that are not selected are not drawn. It switches their drawing off
  (Renderer.forceRenderingOff): not saved, not undone, colliders stay. It is not per camera, so in edit mode the Game view
  leaves them out too; play mode, builds, bakes and exports draw everything. It waits while the GPU Resident Drawer is on
  (or cannot be told), while a prefab is open and while objects are isolated.
- Settings > Large Scenes > Performance Diagnostics: the pipeline asset, rendering path, GPU Resident Drawer (asked for,
  drawing now or not), BatchRendererGroup variants, GPU occlusion and SRP Batcher, with a recommendation, buttons to the
  assets, and a count of the objects hidden in the Scene View.

### Changed
- Hiding or showing objects with the Scene View's visibility (the eye in the Hierarchy) no longer rebuilds every
  building (it took 9 s with 3000 houses).
- Insides Of Selected Buildings Only and Performance Mode share the renderers they switch off: one stays off while either
  wants it, and one switched off by something else is never switched on.

### Measured (3000 houses, Forward, GPU Resident Drawer off)
- Performance Mode: 16.6 FPS over the town instead of 10.7, 39.4 over a district instead of 26.6, 26.3 walking a street
  instead of 17.3 (longest frame 55 ms, P99 46 ms). Switching on took 1.2-3.0 s (finding every building's insides: 0.8 s);
  while walking, 743 buildings changed (2885 renderers), each in at most 0.03 ms.
- Hiding the insides with the Scene View's visibility instead was tried and dropped: a frame after a change took up to
  2 s, and the street walk fell to 1 FPS.

## [2.34.0] - 2026-12-16

### Added
- Large scenes: the README recommends Forward+ with the GPU Resident Drawer (and BatchRendererGroup Variants: Keep All).
  Measured with 3000 houses (171,000 renderers) in the Scene View: 60 FPS over the whole town instead of 10 with Forward,
  113 instead of 27 over a district, 89 instead of 18 walking a street, 185 instead of 123 editing one house. Forward+
  alone gains nothing; GPU occlusion culling made it 10-15 % slower. Nothing in the project is changed for you.
- A spatial index of the buildings (50 m cells): an edit finds the buildings near it without looking at every one.
- Detail levels for each Scene View camera (Full, Exterior, Proxy, Distant by distance and size, with a margin against
  flicker, the selected buildings always in full, a few changes a frame). Off, and it changes nothing on screen yet: the
  stress bench uses it to measure its cost. It never runs while the GPU Resident Drawer is on.
- Stress bench: a render suite (Forward, Forward+, GPU Resident Drawer, GPU occlusion; overview, district, street and
  editing cameras; ways of leaving the insides out) on a neighbourhood kept between runs.

### Changed
- Boolean cutters keep their own list: a refresh no longer searches the scene for them. A cutter that moves, changes,
  comes or goes rebuilds only the parts where it was and where it is, not the whole scene. (An undo of a cutter that
  is a top object on its own still looks at everything.)
- Arrays group their copies once per refresh.
- The local refreshes find a changed building's neighbours through the index.
- Insides Of Selected Buildings Only is off by default; its limits are written down, and a renderer switched off by
  something else is left alone.

### Measured (3000 houses, against 2.32.0)
- Building the neighbourhood: 375 s instead of 1251-1356 s (each house 134-278 ms instead of 767-813 ms).
- One wall dragged: 16 ms a frame instead of 74; one wall changed, near it only: 11 ms instead of 296; released: 5 ms
  instead of 328; undo 861 ms instead of 1103; redo 775 ms instead of 1165.
- Hiding even one object with the Scene View's visibility (the eye in the Hierarchy) made the GPU Resident Drawer much
  slower: 60 to 26 FPS over the town, 113 to 31 over a district.
- The detail levels, decided while walking a street (GPU Resident Drawer off): 17.4 FPS instead of 17.7 (1.7 %); a look
  at the ~1950 buildings in view took 3.1 ms, at most 10 times a second.

## [2.33.0] - 2026-12-15

### Added
- Settings > Insides Of Selected Buildings Only (on by default): in the editor, what an exterior-only bake would leave out
  is drawn only for the selected buildings. With 3000 houses a Scene View frame takes about 104 ms instead of 178 ms.
  Only the drawing stops (it is not saved): colliders, play mode and builds are not affected.

### Changed
- An edit, and each house built, lays out only the arrays in the buildings it touched (and the arrays whose copies are
  there), not every array in the scene after a look through all of it.
- The local refreshes count the scene's top objects and buildings again only when an object was made, deleted, moved to
  another parent or given or stripped of components.

## [2.32.0] - 2026-12-15

### Changed
- Taking a room away lays out only the rooms near where it was, not every room on the level.
- Adding a room above lays out only it, the room under it and the rooms near them.
- Ghost levels are looked for when the hierarchy or a level's ghost mark changes, not on every Scene View repaint.
- A floor's edges on wall faces are worked out again only when something in its building changed: a refresh with nothing
  changed no longer describes every wall for the floors.

## [2.31.0] - 2026-12-15

### Changed
- Adding a room lays out only that room and the rooms near it, not every room on the level.
- Room layout finds each room's neighbours and roof groups through a grid, not by checking every pair of rooms.
- Floor holes look up a building's stairs once per refresh, not once per floor.
- The level dropdown in the scene overlay looks for the selected building only when the selection or hierarchy
  changes, not on every editor frame.

## [2.30.0] - 2026-12-14

### Changed
- Inspector edits, handles, scene menu actions, quick actions, painting, presets, align, arrays, mirror, the draw tool
  and building and level commands rebuild only what they changed and what is near it, not the whole scene. Opening a
  scene, changing a setting, a boolean cutter and undoing to a history entry still look at everything.

## [2.29.0] - 2026-12-14

### Changed
- Undo and redo rebuild only the objects whose components they changed, not the whole building they are in (the whole
  building when an object came or went). 300 houses on one level: undo takes about 0.2 s instead of 0.9 s.
- Doors built the same way in a scene share their leaf meshes. A changed door gets its own. 300 houses build in about
  41 s instead of 108 s, and the scene file is about 30% smaller.
- Building a house makes its windows' and doors' models once, at the end, not also as each one is placed.
- Applying an opening style, and duplicating, repeating or moving a level, rebuild only that building, not the scene.

## [2.28.0] - 2026-12-14

### Changed
- Inside a building, an edit rebuilds the parts it is, holds or sits in, then, wave by wave, the parts near a part that
  was rebuilt (where it was and where it is now), until nothing more changes. A deleted part's neighbours are found from
  where it was. 300 houses on one level: a wall change takes about 30 ms instead of 0.9 s.
- Rooms are laid out only around the selection or the changed buildings, and on a level only the rooms that changed and
  those near them (all of them when a room comes or goes). Dragging a wall in a scene of 300 houses takes about 8 ms a
  frame instead of 63 ms.
- Telling whether a shared mesh is still used by another part stops at the first one.

## [2.27.0] - 2026-12-14

### Changed
- An edit rebuilds only what it touches: the building it is in (or, outside a building, its top object) and the loose
  walls near it. With 300 houses in a scene, changing a wall takes about 120 ms instead of 1.7 s. Undo and redo find the
  buildings they changed from their change counts (about 0.3 s instead of 1.9 s). An asset, a setting, a boolean cutter,
  a deleted top object or an opened scene still looks at everything.
- Walls look for the walls they join on their own level only, by place; while dragging, only that level is looked at,
  and arrays are laid out only when the drag involves one.
- Floors find the walls along their edges from bounds kept for the whole refresh, and each wall is described once for
  all of them: 300 houses on one level refresh in 0.9 s instead of 35 s.
- Rooms: a level whose rooms (and the rooms above them) have not changed is not laid out again; a room is compared only
  with the rooms near it.
- Bake: hidden faces are looked for among one building's parts, near each other (4 m cells): 300 houses bake in about a
  minute instead of ten. Two buildings that touch keep their faces where they meet.

## [2.26.0] - 2026-12-14

### Added
- **Repeat** levels (Building inspector): one level or a run of levels, any number of times, right above them; only the
  new top keeps the roofs. One undo step, one rebuild.
- **Library > Buildings:** building presets and room templates (one or several rooms), saved with a picture and a short
  summary; placed unlinked, rooms on the selected level.
- **Building Manager** (`Tools > Basic Builder > Building Manager`): a list of the scene's buildings with their size and
  state; search, filter, multi-select, totals; select, frame, rename, hide, isolate, lock, duplicate; and, for each picked
  building, bake, validate, export OBJ, save prefab, save as preset, probes and portals, restore, theme and colliders, with
  a progress bar that can be cancelled and a list of what failed.
- Bake **Exterior Only:** leaves out the parts and wall faces that are never seen from outside, reflection probes and
  portals; floors and the outer walls' inner faces stay. **Keep Inside Colliders**; a **Bake Scope** component overrides
  it per object. The Bake window shows the counts before and after.
- Bake **Generate LODs:** a LOD Group on a building baked whole (Separate): LOD1 without mouldings and rugs, LOD2 also
  without the inside and the railings. No new meshes; colliders stay.

## [2.25.0] - 2026-12-14

### Changed
- Faster with many buildings: a wall looks for the walls it joins only among those near it (a 4 m grid), and the
  cutters are found once a refresh. With 100 houses in a scene, a refresh with nothing changed takes about a tenth
  of the time it did.
- A new house builds only its own parts: adding houses no longer gets slower as the scene grows.
- While a handle, a slider or the move tool is held, only the selection is rebuilt, without going through the scene;
  rooms are laid out only when the drag involves a room.
- Bake no longer rebuilds the parts that are up to date before it starts.
- Parts built the same way in a scene (two same houses, a row of windows) share one mesh; one that is changed gets
  its own, and the others stay as they were. Less memory.

### Added
- Profiler markers: BasicBuilder.RefreshAll, BasicBuilder.Refresh <part>, BasicBuilder.Rooms, BasicBuilder.Arrays,
  BasicBuilder.Build House and BasicBuilder.Bake.

## [2.24.0] - 2026-12-14

### Added
- Select Similar: parts **of This Size** or **With These Settings** (the Quick Actions settings).
- Bake: **Share Identical Meshes** (Separate, on by default): parts with the same mesh, such as a row of windows or the
  doors' leaves, use one mesh.

### Changed
- While a handle, a slider or the move tool is held, only the selected parts (and what they sit in or hold) are rebuilt;
  the walls joined to them, floors and railings follow on release.
- The library draws only the cells in view, so a long list no longer loads every material and preview.

## [2.23.0] - 2026-12-14

### Added
- **Any square-cornered house** (L, T, U...): Draw House is drawn corner by corner like walls (two corners and Enter still
  make a rectangle). A selected house shows corner handles in the Scene view; dragging one rebuilds it.
- Door **Threshold**: a sill across the wall under the door; the leaf is shortened from below by the same amount.
  Library front, glazed and patio doors get 2 cm (run Update Library).
- Quick Actions: a few basic settings of the selected parts under the actions (wall thickness and height, railing infill,
  stairs style, roof pitch and so on); several selected parts change together.
- Library, Mine tab: "What makes a good material" explains seamless textures, real size, Wrap Mode and normal maps.

### Changed
- New houses get a hall from the front door with corridors into the other wings; rooms open onto the hall where they can,
  and the stairs go up from the hall.
- A house's Width and Depth are no longer in the inspector; drag its corners instead.

### Fixed
- Bake left windows that had an array (and their copies or mirrored copies) behind.

## [2.22.1] - 2026-12-12

### Fixed
- Compiles on Unity 6000.6: object ids no longer use `GetInstanceID`, which is an error there
  (the tools, menus and windows did not load).

## [2.22.0] - 2026-12-12

### Added
- **Command Palette**: Basic Builder's tools, windows, the selection's actions and the library in Unity's search
  (Ctrl+K; "bb:" for only them; Alt+Shift+Space opens it so).
- Library **favorites**: a star on each item, a Favorites tab (kept on this computer).

## [2.21.0] - 2026-12-12

### Added
- Building: **Add Reflection Probes** (a box-projected probe filling each room) and **Add Occlusion Portals** (every door
  and window; a door's shuts with its leaves).
- Building: **Foundation Depth** and **Foundation Material**: a skirt under the ground floor's outside, for uneven ground.
- **Select Similar** (right click any part): all of its kind, those on its level, or those using the clicked face's material.
- Spiral stairs: a collider choice, Ramp (one smooth slope), Mesh or None.

### Changed
- New stairs and spiral stairs get a Ramp collider.

## [2.20.1] - 2026-12-12

### Fixed
- The Library window's tab could show its class name: it says Basic Builder Library however it was opened.

## [2.20.0] - 2026-12-12

### Added
- **Room Above** (Quick Actions, room inspector): the same room on the level above (a new level if there is none), with
  its walls' and floor's settings; a roof it has goes up to it.

## [2.19.1] - 2026-12-12

### Fixed
- A window or door on a room's wall that a moved room cut short was pushed along the wall: it is kept hidden now and
  comes back where it was.
- Rooms a little off each other's walls (within a wall's thickness) did not share the wall, and short stubs of wall
  could stick out of the house: they merge now, and stubs are left out.

## [2.19.0] - 2026-12-12

### Added
- A room that reaches out from under the rooms of the level above gets a lean-to roof over that part, sloping down
  and away from the walls above; it goes when the room is covered again.

## [2.18.0] - 2026-12-12

### Added
- **Paint mode** (I): the first click takes a face's material, the next ones paint faces with it; Ctrl + click takes
  another, Shift + click paints the room's walls. I, Esc or a right click leaves it.
- **Dirt masks** (Settings): vertex colours on walls, floors, columns and stairs (red near the bottom, green in corners and
  along floor edges), and a sample URP shader **Basic Builder/Lit Dirt** with a material that darkens them.
- Place Openings: **Repeat** one, a row or the wall filled between margins (an array on the placed opening).
- Toolbar: **Parts** (railing, columns, stairs, roof) and **Details** (lengths, rooms, measure) menus keep it short;
  their buttons can still be shown on the bar in the settings.

### Changed
- The **Bake** window is laid out again: what to bake, the four ways to merge with a picture each, the options with
  what they do, the counts now and after, the mesh checks' verdict and one big Bake button.
- A floor's edge on a wall's face takes the walls' material (the lower half the wall below's, the upper half the one
  above's when they differ), unless it has a material of its own.
- A selected room hides Unity's move gizmo, so its blue square is easy to grab.

### Fixed
- The House tool's stairs started in the corner, against the wall: they start in the room now and climb to the corner,
  with a way off beside the top.

## [2.17.0] - 2026-12-12

### Added
- **Quick Actions** bar for the selected part, at the Scene view's right (Settings > Quick Actions).
- The toolbar can be reordered, its buttons hidden, and shown as icons only (Settings > Toolbar).
- The Building inspector counts triangles, quads, colliders, materials and meshes.
- Basic Builder's own icons for the toolbar and the Quick Actions.

## [2.16.1] - 2026-12-12

### Fixed
- A grid array of windows up a wall left out its upper rows: rows over each other no longer count as overlapping.

## [2.16.0] - 2026-12-12

### Added
- Array **Fill Wall**: windows or doors across their straight stretch of wall, by count or spacing, inside start and
  end margins, centred.

## [2.15.0] - 2026-12-12

### Added
- **History** window: large operations listed with the scene, a backup of the building before each (bake, house rebuild,
  level removal, Array Apply, mirroring several objects), Undo To Here, Restore and Save Checkpoint.

### Changed
- A bake is one undo step now: Ctrl+Z brings the settings back.

## [2.14.0] - 2026-12-12

### Added
- **Mirror / Array** tool. Mirror the selection across X, Y or Z (its middle or a dragged plane), in place or as a copy, also
  from the right-click menu; parts are mirrored by their settings, not a negative scale; a window moves to the wall it lands on.
  **Array**: live copies in a line, between two ends, along a path or in a grid; windows and doors along their walls and round
  corners; Apply frees them.

## [2.13.0] - 2026-12-12

### Added
- **House** tool: a finished house in a rectangle (rooms, doors, windows, stairs, railings, one roof) in a theme; change its
  front, size, storeys, wall thickness or theme and it is built again.
- **Rooms** as objects: the Room tool makes a Room whose walls, floor and roof are its children; move it with its blue square,
  size it with its cubes. Rooms that meet share one wall, the newer one is cut where they overlap (its hidden openings come
  back), shared walls are inside on both faces, and touching rooms share one roof.
- **Mesh checks** as every mesh is made (Boolean Cutter cuts too): non-manifold and open edges, flipped faces, degenerate
  triangles, broken or mirrored UVs, missing materials. Marked in red in the Scene view, listed in Problems (with Check All
  for faces of parts over each other), and run before a bake. Settings > Check Meshes.
- Roofs: **solar panels** and a **solar water heater** (collectors and a tank). Floors: **rugs**.
- Columns, stairs, floor holes, rugs and roof parts move on the grid with an orange square; columns and stairs also onto
  the walls. Size cubes stretch one side (Ctrl: both).
- Library: Solar Cells, Wool Rug and Red Rug.

### Fixed
- Mouldings ran over shutters and flower boxes: they stop there now.
- A floor's edges did not carry on the tiles of its top: they do now.

## [2.12.0] - 2026-12-10

### Added
- Gable and hip roofs over any outline with square corners (L, T, U...), with valleys, and gables on the wings' ends.
- A roof follows its wall: its outline, top and thickness. **Follow The Wall Under It** ties an older roof to its wall.
- **Roof windows** that lie on the slope and cut their own hole, **chimneys** that rise over the ridge, and a flat
  **Ceiling** under a sloped roof: in the roof's inspector, or right click the roof.
- **Building themes:** one asset with a whole building's materials; parts without their own use it. Brick, Modern and Rustic
  come with the library.
- Walls: a **Lower Part** with its own material and height (tiles, panelling, a stone base); material zones and Paint The
  Room's Walls can stop at a height.
- Doors: panelled and glazed leaves, handles. Windows: shutters, flower boxes, sashes turned open.
- Roofs: gutters with downpipes, ridge tiles, parapets. Railings: post caps, turned balusters.
- Library: Shuttered Window, Glazed Door; its doors have panels and handles.
- **Create Sample Scene** (was Create UV Test Scene): a finished two-storey house beside the test building.
- The guide in English; the Turkish one is README.tr.md.

### Changed
- The drawing panel is as high as what is in it: its help was cut off.

### Fixed
- The drawings of icon buttons hung out of their buttons.
- Roof on a wall that has one put a second roof on it: it selects the first now.
- A floor with several holes side by side could have hairline cracks between its faces.

## [2.11.2] - 2026-12-10

### Changed
- The question before a bake also offers to save the scene: a saved scene is the only way back from a bake.
- A bake's Combine keeps each part's own colliders (none, boxes, a stair's ramp) instead of one mesh collider made
  from everything that is seen.
- OBJ export puts the textures in a `<model>_textures` folder: a picture of yours beside the model is never replaced.
- Room tool: shows both sides while drawing; a room no wider than its walls is not made.
- Library: clay, metal and slate roof tiles stand out (their normal maps were nearly flat). The Library window says when
  the project's library is out of date and updates it.
- A building's levels take two lines each in the inspector, so they fit a narrow one.

### Fixed
- Sloped roofs left a ledge on top of the walls inside: their underside starts at the walls' inner top edge there now
  (**Wall Thickness** in the roof's inspector). Outside nothing changes.
- Combine By Material lost parts when the building's name had a dash in it, or two materials had the same name.
- Remove Hidden Faces dropped faces that only a switched-off part covered.
- Changing a copy of a floor with sloped sides took the first floor's collider away.
- Simple colliders filled a free-form cutter's hole, and left a hole for an opening the wall had refused.
- A door that opens when someone is near measured from its hinge, and a script could not open it before its first
  frame.

## [2.11.1] - 2026-12-10

### Fixed
- A bake with Combine By Material stopped half way on a building with an openable door (lightmap UVs on), and a
  bake cannot be undone.
- Walls and floors that are switched off (inactive), or on a building or level that is, lost their windows, doors
  and holes when anything else changed, and for good in a bake. They keep the mesh they have until they are
  switched on again.

## [2.11.0] - 2026-12-09

### Added
- Bake: **Remove Hidden Faces** (on by default) drops the faces pressed against another part (a wall's bottom on a
  floor, the ends of two walls in a joint, a slab's underside on a wall's top). Fewer triangles; nothing visible
  changes.
- Settings: **Small Parts Cast Shadows** (on by default). Off: railings, mouldings and window and door models cast
  no shadows, for a cheaper shadow pass. A bake's Combine keeps them apart so they stay shadowless.

### Changed
- Lightmap UVs wait while a handle or a field is being dragged and are made when it is let go (and before a bake
  or an export): dragging corners and sliders is faster.
- Snapping and the measure tool keep the walls they read until the scene changes, instead of reading them on every
  mouse move.
- Combined bake meshes use 16-bit indices when they have few enough vertices.

### Fixed
- A bake with Mark Static made windows (glass), doors and railings occluders, so occlusion culling could hide what
  is behind a window. They are only occludees now.
- A bake saved as assets now also saves the door leaves' meshes and the floors' convex collider meshes.

## [2.10.2] - 2026-12-09

### Fixed
- A railing's simple colliders lay square across each side instead of along it. Parts rebuild once.

## [2.10.1] - 2026-12-09

### Changed
- Floors with sloped or round sides get few colliders: the floor is cut into convex pieces (a box for each
  rectangular one, a thin convex mesh collider for the others) that follow its sides exactly, instead of dozens of
  narrow box strips. Floors whose sides all meet square keep their fewest boxes.

## [2.10.0] - 2026-12-09

### Added
- Doors open: a door model's leaf (Openable, on by default) is a part of its own that swings on its hinges, with a
  box collider that blocks while it is closed. One leaf hinged left or right, or two; swing to the front or the
  back; the open angle. The Scene view shows the swing. In Play mode the **Door** component turns the leaves:
  `Open()`, `Close()`, `Toggle()`, `opened` / `closed` events, or Open When Near (a tagged object, or any
  CharacterController or moving Rigidbody). It stays after a bake.
- Drawing (and measuring) snaps to the walls' corners, side middles and lines, and in line with corners, with a
  dotted guide. Ctrl draws freely.
- **Plan image:** Tools > Basic Builder > Add Plan Image lays a plan on the level to trace; Set Scale From Two Points.
  Editor only, outside the building (left out of bakes and exports), not pickable.
- Toolbar **Rooms:** every room's name (its floor's) and net area in the Scene view.
- Toolbar **Measure:** the distance between two points, or the clear width between wall faces at the mouse.
- **Problems** window: every warning in the scene in one list; click to select and frame the part.

## [2.9.0] - 2026-12-09

### Added
- Each wall, floor, column and railing has its own **Collider**: Simple, Mesh or None. Simple is the default for new
  parts: walls get the fewest boxes that leave their openings open (strips under and over windows in a row are
  shared, corners closed), floors get box strips round their holes (sloped and round edges followed within a few
  cm), round and polygon columns a capsule and square ones a box, railings a box along every straight run. Older
  parts keep what they had. The project-wide Colliders setting is gone; roofs, mouldings and spiral stairs follow
  their own Collider switch.
- Walls: a green **+** beside the selected corner drags out a new side (an end corner: the wall grows; any other
  corner: a new wall starts there and joins it), and a corner button in the middle of every side adds a corner
  there, so a T is two clicks and a drag.

### Fixed
- Textures on trims, wall tops, column rings and every other swept face that spans a bend: they no longer shear
  round a frame or show a diagonal crease on a ring's underside. Parts made before rebuild once.
- Railing panels and bars stand plumb on flights (they leaned with the pitch and missed the posts).
- The inner railing of a U-turn stops at the turn and starts again with the next flight, instead of folding back on
  itself.

## [2.8.1] - 2026-12-09

### Added
- Every setting, button and level-table column explains itself on mouse hover (English tooltips), in the inspectors
  and the tool panels.

### Changed
- Basic Builder's components sit right under the Transform in the inspector, above the Mesh Filter and Mesh Renderer
  (tidied on selection; prefab instances are left as they are).

## [2.8.0] - 2026-12-09

### Changed
- Inspectors redrawn: a header strip with the part's kind, a one-line summary and a warning badge; settings in titled
  cards; materials as swatches (click to pick, drop a material, right click to clear); kinds, shapes, roof types,
  sections, stair styles and infills as drawn icon buttons; lengths with units and sliders; help in "?" tooltips;
  small drawings of an opening's front, a roof's cross-section, a column's profile and a flight's side. The
  building's levels are a shaded table.

### Added
- Scene view right click on a wall: add a window, door or niche there, add or delete a corner, split the wall (or
  open a loop) there; on a floor: add a hole there or a railing along the edge; select the level, bake.
- **Room** in the draw tool and the toolbar: click two opposite corners for walls, a floor and (optionally) a roof.
- Library: a search field and **Recent** materials.
- Toolbar **Lengths**: every wall's side lengths in the Scene view, selected or not.

## [2.7.0] - 2026-12-09

### Added
- Bake: **Combine** in the Bake window: by material, by level or by room (the walls go with the level's shell). The
  merged parts give up their renderers; objects left empty are removed, your own children stay.
- Export: `Tools > Basic Builder > Export Selection As OBJ...` (with its .mtl and textures, quads kept as quads) and
  `As FBX...` (through Unity's FBX Exporter package, which it offers to add).
- Levels: copy a level with everything on it (**+**) and move levels up and down (**▲ ▼**) in the building's inspector.
- Presets: **Export...** and **Import...** in My Presets (presets and styles with their materials, as a .unitypackage).
- Library: **Mine** in Materials: drop your materials or textures (a texture becomes a material; a texture named like
  it plus _Normal becomes its normal map).
- `Tools > Basic Builder > Align`: line up or space evenly any selected objects along X or Z.

### Changed
- Bake removes the objects left empty (openings without a model, floor holes).

## [2.6.0] - 2026-12-09

### Added
- Wall joints: walls of different thicknesses meet cleanly in an L (cut through the outer and the inner corner);
  three or more walls ending at one point (Y, X) are cut between their neighbours and the hub is filled; too sharp a
  V leaves the ends square.
- Bake checks: before a bake (quick bake and the Bake window) faces of two parts over each other, open edges and
  degenerate triangles are listed, with Bake Anyway / Cancel / Show The First.
- Levels: hide, ghost (hidden, drawn as outlines) and lock each level in the building's inspector.
- Presets: the Library's My Presets tab saves a selected part as a Unity preset and applies presets to selected
  parts; their settings are copied, never their corners.
- Texture Tiling (`BuilderUv`): scale, turn and move one part's textures on top of the material's tiling.
- Own window and door models: `BuilderOpeningFrame` marks a model's frame (bottom middle and size); Fit To Model sizes
  the hole to it, or Scale To Hole scales the model to the hole and keeps following it. Scripts stay untouched.
- Wall material zones: other materials on parts of a face (Advanced > Material Zones); a floor's
  **Paint The Room's Walls** gives every wall face around its room a material.
- Ramps: stairs style **Ramp** (each flight one slope, flat landings) with its slope shown and **Make It 1:12**.
- Collider mode (Settings > Colliders): Mesh, Boxes (walls filled with box colliders around their openings) or None.
- Presentation: an editing slide.

## [2.2.0] - 2026-12-09

### Added
- Library (`Tools > Basic Builder > Library`, toolbar **Library**): installed into `Assets/Basic Builder Library` on
  first use, for the project's render pipeline (Built-in, URP, HDRP).
  - 36 materials with procedural 2K textures (512 px/m, 4 m repeats) and normal maps: floor tiles, oak, walnut,
    herringbone and basket-weave parquet, white and black marble, concrete floor; wall tiles, subway tiles, red and
    buff brick, formwork concrete, drywall, wood cladding, adobe, painted walls (tint the base colour); clay roof
    tiles, corrugated metal, metal roof tiles, standing seam, slate; frames, doors, stone trim and glass.
  - 24 windows, doors and niches as prefabs and styles, varied by shape, trim, sill and model: casement, Georgian,
    picture, slim, ribbon, floor-to-ceiling, transom, cottage, stone surround, arched, round, bathroom windows;
    front, arched, interior, glass, French, patio and garage doors, doorways and passages; niches.
- Drop a window or door prefab on a wall in the Scene view: it becomes that wall's opening, windows at their place
  height (`BuilderOpening.placeHeight`). The Place Openings tool takes them too.

## [2.1.0] - 2026-12-09

### Added
- Boolean Cutter (`BuilderBooleanCutter`, `GameObject > Basic Builder > Boolean Cutter (Box / Cylinder / Sphere)`):
  any closed mesh cuts the walls, floors, roofs, other parts and Cut Targets it touches, and follows when it is moved,
  turned or scaled. Two ways, chosen per cutter (Auto picks):
  - **Woven:** a prism that goes square through a wall or a floor (a box, a turned box, a cylinder, any extruded
    outline) is woven into the part's quad grid like an opening: windows, doors, niches and floor holes of any
    star-shaped outline, with rings of quads around them.
  - **Boolean:** any other shape (spheres, slanted boxes, wall corners, roofs, columns, imported meshes) is a true
    boolean; the flat faces it cuts are filled with quads again and the cut's faces take the part's reveal material.
  The inspector lists what each cutter cuts and how; the Cuts flags pick the kinds of parts. Bake keeps the cuts and
  removes the cutters under the baked objects.
- Floor holes (by hand, stairwells and cutters) are laid out like a wall's openings: a ring of quads around each hole
  and rectangles around it, instead of a fan of triangles.

### Changed
- Cut meshes share their vertices again (quads stay quads for exporters and tools that read the index buffer).

## [2.0.1] - 2026-12-09

### Changed
- Bake no longer merges parts: every part stays its own object with its own mesh (the Combine option is gone).
- Sloped roofs keep their rectangle while edited: a corner moves with the opposite one fixed, a side's middle moves
  that side; a roof whose outline is no longer a rectangle offers **Make The Outline A Rectangle**.
- Convex caps (round columns, posts, rails, balusters) are filled with strips of quads instead of a fan of triangles.
- A right click (without dragging the view) leaves the drawing and placing tools; drawing finishes what is drawn first.
- A column's add-ring dots add a ring with a plain click (Shift is no longer needed).

### Added
- Wall styles take a texture (a material is made for it); the drawing panel has a material / texture field.

## [2.0.0] - 2026-12-08

### Added
- Stairwells: stairs (straight, L, U, spiral) that arrive at a floor cut their own hole, sized for the headroom.
  Floor holes by hand (`BuilderFloorHole`), rectangular with optional rounded corners.
- Wall joins: separate walls that meet at their ends are mitred; a wall ending on another wall's side stops at its
  face.
- Roofs (`BuilderRoof`): flat (any outline), shed, gable (with gable walls) and hip; pitch, overhang, thickness.
- Mouldings (`BuilderMoulding`): skirting, chair rail, cornice and string course swept along walls, mitred at
  corners and broken at openings; editable profiles.
- Generated window and door models (`BuilderOpeningModel`): frame, glazing bars, glass or a door leaf, following
  the hole's shape and size.
- Spiral stairs (`BuilderSpiralStairs`) with a column and a helical railing.
- Rooms: **Add Floors To Rooms** finds the rooms a level's walls enclose and gives them floors.
- Cut targets: openings cut imported meshes too, keeping the original mesh.
- Styles: Opening Style and Wall Style assets, a Styles window, and style fields in the placing and drawing tools.
- A Basic Builder toolbar overlay in the Scene view with the active level, every tool, styles, bake and help;
  shortcuts (Alt+Shift+W/F/R/O/C/S); a quick start window.
- Materials dropped on a part in the Scene view go to the face's own material field.
- Typed lengths while drawing; click an edge length to type it; lengths in centimetres optionally.
- Refused openings are outlined in red in the Scene view with the reason; selected parts show their warnings.
- Inspectors keep the everyday settings first and the rest under Advanced.

## [1.1.0] - 2026-12-08

### Added
- Opening surfaces, as in Basic Cutter: a reveal (jamb) material per opening, a trim (frame) around the hole on the
  outside, inside or both faces, and a sill under windows. Trims follow arches, circles and curved walls, are open at
  the bottom of doors and sit on a sill when there is one. **Place Openings** can add them to new openings.

### Fixed
- Openings on a straight wall piece next to a sharp corner went through the wall at a slant (the reveal followed
  the corner's mitre). Stations on straight pieces are now square to the wall; only the corner itself is mitred.
- Openings too close to the inside of a sharp corner are refused with a warning instead of being skewed.
- The wall path no longer calls a native-only vector function, so the mesher also runs outside the editor.

## [1.0.1] - 2026-12-08

### Fixed
- Undo and redo now always bring the meshes back. Undo restored a part's settings and its saved signature but not
  its mesh, so the mesh kept the undone shape; the signature each mesh was really built from is now tracked.

### Changed
- Bake is final: it is no longer recorded for undo, and the baked objects' undo history is cleared, so Ctrl+Z can
  neither unbake nor reach edits made before the bake.

## [1.0.0] - 2026-12-08

### Added
- Railings (`BuilderRailing`): drawn with **Draw Railing**, along a floor's edge, or following a side of stairs.
  Square or round handrails, an optional bottom rail, posts at sharp corners and at a maximum spacing, and
  balusters, a panel or bars as infill. Stair railings follow the nosings, go around the outer side of turning
  landings and update when the stairs change.
- Bake window (**Tools > Basic Builder > Bake...**): merge parts per level or per building (one submesh per
  material, new lightmap UVs), keep part colliders or use one collider, mark static, and save the meshes as
  assets (needed for prefabs).
- Full guide in the package README, and this changelog.

### Changed
- Bake refreshes every part before removing any settings, so railings still read their stairs.
- Sweep end caps face along the path whatever the profile's winding.

## [0.5.0] - 2026-12-08

### Added
- Modular stairs (`BuilderStairs`): flights and landings in any order (straight, left, right, U-turn), rise from
  the level, auto step count with a comfort check, solid or slab style, nosing, mesh or ramp collider.
- Stair sides are a regular quad grid of step columns.

## [0.4.0] - 2026-12-08

### Added
- Columns (`BuilderColumn`): rectangular, round and polygonal sections; base and capital rings anchored to the
  bottom or top so only the shaft stretches (9-slice); ring handles; taper, entasis; Plain, Pillar and Classical
  presets; **Place Columns** tool.

### Changed
- Sweep V is measured on the profile, so faces beside mitred corners keep their true size.

## [0.3.0] - 2026-12-08

### Added
- Building levels, quad mesh and UV core, texel density settings and checker.
- Walls and floors drawn as polylines with corner, edge and bevel handles.
- Doors, windows and niches woven into the wall's quad grid; **Place Openings** tool; bake.
