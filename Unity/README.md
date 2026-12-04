# Unity renderer foundation

This folder is the first Unity-side rendering milestone for the BVE 5.8 Android simulator.

## Responsibility split

- The BVE parser and simulation remain authoritative for route commands, vehicle physics, signals, blocks, stations and doors.
- The parser exports a distance-ordered BveTrackData JSON document.
- Unity consumes it to create the Osaka Monorail-style straddle guideway beam and two top running surfaces, then positions the visible train by simulation distance.
- The host calls BveTrackVehicleFollower.SetDistance(simulationPositionMetres) every frame. Do not implement train physics in the renderer.

## Track JSON contract

BveTrackData contains routeName, gauge and samples. Each sample contains:
- distance: chainage in metres, strictly increasing
- position: Unity-space XYZ in metres (X right, Y up, Z forward)
- forward: direction vector along the track
- cantRadians: signed cant/bank angle in radians
- grade: longitudinal grade as a decimal ratio

The Kotlin/BVE geometry adapter must convert BVE coordinate conventions and command semantics before export. Do not pass raw BVE coordinates directly to Unity.

## Unity setup

1. Create/open a Unity 2022.3 LTS or newer project.
2. Copy Assets/Scripts into the Unity project's Assets/Scripts folder.
3. Add BveTrackMeshBuilder to an empty TrackRoot GameObject and assign concrete and running-surface materials.
4. Load route JSON with BveTrackData.FromJson(json) and call Build(data).
5. Add BveTrackVehicleFollower to the train root, call SetTrack(data), then update it with the BVE simulation's travelled distance.

## Important geometry note

The Osaka Monorail is a straddle-type monorail, not a conventional two-rail railway. The builder therefore generates a concrete guideway beam and two top running surfaces. Its initial width/depth/offset values are visual placeholders, not surveyed dimensions; replace them using the route's structure definitions and authorized reference measurements. Beam transitions, switches, piers, station guideways and detailed side guide surfaces are not yet implemented.

## Performance and next integration work

- Meshes are currently generated as one object per surface for the supplied sample set. Split long routes into approximately 100-250 m chunks and batch/optimize geometry for mobile.
- Add parser export for BVE curve, transition curve, gradient, cant, track structure and object placement commands; validate chainage against Osaka Monorail Main Line Ver1.2.
- Implement .x model conversion/import and DDS texture/material mapping. Keep route assets user-imported; do not commit third-party route packages.
- Android Unity-as-a-Library / APK packaging is a later integration step. These source files are not yet a built Unity project or APK.
