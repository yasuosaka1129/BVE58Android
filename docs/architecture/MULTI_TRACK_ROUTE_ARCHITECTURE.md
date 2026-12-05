# Multi-track route architecture

Status: architecture baseline for prototype 0.3.x. A limited interpreter now converts integer `Rail(index)`, `Curve(radius)` and `Gradient(per-mille)` commands into independent per-rail state streams. Full BVE command semantics, cant, `RailStart`, multi-track rendering and turnout traversal remain unimplemented.

## Goals
- Preserve the existing distance-indexed route event pipeline and single-track behaviour.
- Represent every BVE map rail index independently, including its lateral position and geometry.
- Keep geometric rails separate from the navigable route/turnout graph. A parallel platform rail is not automatically a selectable route.
- Allow route-specific scenery and structures to attach to a rail without baking them into one centreline.
- Make unsupported or ambiguous map commands diagnosable rather than silently merging rails.

## Coordinate and distance model
Use route distance in metres as the longitudinal key. Use a right-handed route-local frame: X lateral (positive right), Y elevation (positive upward), Z forward along increasing route distance.
Each sampled rail point is expressed in route-local coordinates. The route frame is derived from the active reference alignment; each rail's lateral offset is applied in that frame. Curvature, cant and gradient are sampled by distance. World placement is a later transform owned by the scene/route renderer.

## Core model
- RouteDocument: route metadata, source files, diagnostics, reference alignment and rail collection.
- RailDefinition: stable integer BVE rail index, initial state and ordered distance events.
- RailState: lateral offset, vertical offset, curve state, cant state and visibility/structure references at a given distance.
- RailSample: distance plus local position, tangent, normal and binormal.
- TrackSection: sampled mesh input for one rail over a bounded distance interval.
- TrackConnection: directed connection between rail IDs at a route distance, with connection kind (turnout, merge, continuation) and source-command provenance.
- TrackGraph: validated connections; graph traversal is separate from mesh generation.
- RouteDiagnostics: unsupported commands, unresolved rail references, discontinuities and invalid connections.

## Parsing pipeline
1. Parse the scenario and recursively included map files as today.
2. Convert map commands into typed events with source file and line provenance.
3. Partition rail-targeted events by BVE rail index; do not fold all rail events into the current centreline.
4. Resolve each rail's state in increasing route distance, applying documented BVE command semantics and defaults.
5. Sample each rail independently in the common route frame.
6. Build connection graph edges only from explicit, supported connection/turnout semantics. Never infer a switch solely because two meshes approach each other.
7. Validate monotonic distances, finite coordinates, rail references and connection endpoint continuity.

## Geometry and rendering
Generate one mesh stream per rail. Each stream owns its railhead pair, sleepers and ballast/profile settings. Share immutable mesh/material assets where possible, but do not share mutable geometry state between rails. Build meshes in bounded chunks to avoid large Unity meshes and allow culling. Keep .x/DDS scenery as a separate attachment layer keyed by route distance and rail/reference frame.
Turnout geometry is a dedicated mesh builder driven by a validated TrackConnection; it must not be faked by overlapping two straight rails. Until turnout semantics are implemented, preserve both rail geometries and emit a diagnostic.

## Simulation implications
The train's active path is a sequence of rail segments, not simply the nearest visible rail. The current single-route train dynamics remain unchanged until graph traversal is implemented. At a supported turnout, route selection changes the active path while preserving continuous position, heading and speed. Signal/block occupancy and other-train support are later graph consumers, not prerequisites for drawing parallel rails.

## Compatibility and migration
- Keep a default/reference rail adapter so existing single-track routes continue to render.
- Unknown rail commands must not crash parsing; retain diagnostics and source provenance.
- Do not assume a fixed maximum rail count.
- Avoid route-specific hard-coded rail IDs.
- Keep map parsing, rail sampling, mesh building and train path traversal in separate modules.
- Add regression fixtures for one rail, parallel rails, rail elevation differences, curves, gradients, includes and explicit turnouts before enabling multi-track mode by default.

## Implementation sequence
1. Introduce typed rail/event/state/sample/connection models and adapt the existing centreline as the default rail. (Partial: rail state, sample, local vector and per-rail sampler exist; route event conversion and connection models remain.)
2. Parse and resolve BVE rail-indexed events without changing the current preview.
3. Add multi-rail sampling tests and discontinuity diagnostics.
4. Render independent rail meshes and verify the Osaka Monorail route plus a parallel-track fixture.
5. Implement supported turnout/merge semantics and active-path traversal.
6. Expand scenery, cant and signal/block consumers to use the shared rail/path model.\n\n## Current interpreter limitations\nThe current interpreter is intentionally conservative: it accepts one numeric radius for `Curve` (an optional cant argument is diagnosed but ignored), interprets `Gradient` as per-mille and converts it to rise/run, and treats `RailStart` as unsupported. It is not yet verified against a broad corpus of BVE5.8 maps. The geometry sampler requires at least two state points to generate an extended segment; a rail with only one state currently produces only its initial sample. No mesh is generated or displayed by Unity yet.\n