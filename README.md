# BVE 5.8 Android Simulator — prototype 0.3.0

An incremental Android simulator prototype. It imports a BVE Scenarios directory into app-private storage, discovers scenario files and provides an initial route-analysis and driving preview.

## Implemented prototype features

- Import ZIP packages or a selected Scenarios folder while preserving relative folder structure.
- Discover BVE Scenario files and show folder, list or card layouts with recursively indexed thumbnails.
- Parse Scenario Route references and recursively read Map Include files.
- Build distance-indexed route events and sample an approximate track centerline from curve radius and gradient commands.
- Apply a starter train dynamics model with traction, coasting resistance, gradient force, service braking and speed caps.
- Add an approximate curve-speed envelope and approach braking for upcoming speed-limit changes.
- Display a basic signal indication from the next section/signal marker; multi-train block occupancy is not implemented.
- Add station marker detection, station approach braking and a door traction interlock.
- Show a perspective track preview, speedometer, signal state, speed limit, position and basic cab controls.

## Important compatibility limits

This is **not** a full BVE 5.8 implementation. The current parser and simulation engine support only a subset and interpret some command parameters approximately. In particular:

- Transition curves and transition gradients are not yet modelled with full BVE semantics.
- Track structures, scenery, animated objects, detailed cant/superelevation, accurate signal block logic and multiple-train occupancy are not implemented.
- The train model currently uses prototype mass, traction and brake values; it does not yet load all vehicle performance, motor, brake and timetable parameters from vehicle data.
- Station stopping, door operation and signal aspects are starter approximations and require validation against actual route files.
- The perspective track view draws a simplified track preview; it does not yet render BVE .x models, DDS textures, vehicles or full scenery.
- Windows ATS/BveEx/DetailManager/MotorMaster DLLs cannot be loaded directly on Android and require compatible native replacements.

## Build and test

Open the project in Android Studio with JDK 17 and Android SDK Platform 35, or use the **Build Legacy Android Prototype APK** GitHub Actions workflow. That Gradle workflow builds the older native Android prototype and does **not** package the Unity 3D runtime. The Unity project has a separate Editor build command: **BVE → Build Android APK** (or `BveAndroidBuild.BuildAndroidFromCommandLine`), which outputs `Builds/BVE58Android-Unity.apk` after Unity Editor and Android Build Support are installed and configured.

Build success confirms compilation only. It does not prove route correctness or runtime compatibility. Test with route data that you are authorized to use, and report any parser diagnostics or unexpected behaviour so the supported command set can be expanded.

Do not commit route or vehicle packages to this repository. Keep imported content on the device and respect the rights holders' redistribution terms.