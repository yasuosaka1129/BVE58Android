# BVE58Android — Unity migration foundation

This folder starts the Unity-based rendering/runtime migration while the existing Kotlin Android prototype remains intact as a compatibility reference. Do not delete the Kotlin implementation until the Unity implementation passes route-by-route parity checks.

## Open in Unity

Create/open this folder as a Unity project using a current Unity 6 LTS editor with the Universal Render Pipeline (URP) package. The scripts are under `Assets/BVE/Scripts`. Create a scene with:
- A GameObject containing `BveTrackMeshRenderer`, `MeshFilter` and `MeshRenderer`.
- A URP/Lit material assigned to the MeshRenderer.
- Alignment elements populated from parsed route commands by the route adapter (not yet implemented).

## Current migration foundation

- BVE Scenario Route/Title discovery and recursive Map Include parsing.
- A neutral route-event model with source file/line diagnostics.
- Metric geometry sampling with curvature transitions, vertical grade and cant profiles.
- Procedural rail and ballast mesh generation.
- A frame-rate independent starter train-dynamics class with replaceable vehicle parameters.

## Compatibility status — important

This is a migration foundation, **not yet a full BVE 5.8 player**. The parser currently preserves map command text and categorizes events; it does not yet implement the full BVE command grammar, exact command parameter semantics, legacy route encodings in every case, or all include/track-index rules. In particular:
- BVE transition curves, transition gradients, cant and track-position commands still need command-specific adapters and validation against reference routes.
- `.x` models and DDS textures need dedicated import/conversion support; this folder does not yet render them.
- Vehicle performance curves, motor characteristics, brake systems, pressure systems, and vehicle-specific control logic need proper parsers.
- Signal aspects, block occupancy, ATS/ATC/other protection systems, station stop offsets, door sides and door timing need BVE-specific implementations.
- Windows ATS/BveEx DLL plugins cannot execute directly on Android; equivalent native implementations are required.
- The procedural track renderer currently builds rail/ballast ribbons. Sleepers, fasteners, switches, structures, scenery, catenary and shadows are next-stage work.

## Migration rule

Keep the Kotlin prototype available until the Unity runtime has:
1. Parsed the same scenario and included map files.
2. Produced matching route event distances and diagnostics.
3. Matched track centerline, gradient, cant and transition profiles.
4. Matched vehicle performance and braking against test cases.
5. Passed station, door, signal and protection-system tests.
6. Built and run on a real Android device with a measured frame-time and memory budget.

Never commit third-party route/vehicle packages without redistribution permission.
