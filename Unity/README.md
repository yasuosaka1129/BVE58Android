# Unity renderer foundation

This folder is the first Unity-side rendering milestone for the BVE 5.8 Android simulator.

## Responsibility split

- The BVE parser and simulation remain authoritative for route commands, vehicle physics, signals, blocks, stations and doors.
- The parser exports a distance-ordered BveTrackData JSON document.
- Unity consumes it to create the track bed, rails and sleepers, then positions the visible train by simulation distance.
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
3. Add BveTrackMeshBuilder to an empty TrackRoot GameObject and assign bed, rail and sleeper materials.
4. Load route JSON with BveTrackData.FromJson(json) and call Build(data).
5. Add BveTrackVehicleFollower to the train root, call SetTrack(data), then update it with the BVE simulation's travelled distance.

## Performance and next integration work

- Current sleeper generation creates one GameObject per sleeper. Replace this with combined or instanced meshes before rendering the full line on mobile.
- Chunk long routes into approximately 100-250 m mesh sections and generate mesh data off the main thread before applying it on Unity's main thread.
- Add parser export for BVE curve, transition curve, gradient, cant, track structure and object placement commands; validate chainage against Osaka Monorail Main Line Ver1.2.
- Implement .x model conversion/import and DDS texture/material mapping. Keep route assets user-imported; do not commit third-party route packages.
- Android Unity-as-a-Library / APK packaging is a later integration step. These source files are not yet a built Unity project or APK.
