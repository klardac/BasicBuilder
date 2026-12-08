# Changelog

All notable changes to Basic Builder. Dates are when the version was prepared.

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
