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
- Vehicle 2.00 manifests and Parameters files are parsed for vehicle mass, motor-car count, handle notch counts and selected brake/door settings. Power/Brake Force performance tables are also parsed and linearly interpolated by speed; multiple curve columns are mapped approximately across the handle range. This is an intermediate model: step-parameter tables, current tables, exact BVE notch-to-curve switching, load compensation, jerk control and pneumatic/electric brake blending are not yet implemented.
- Station stopping, door operation and signal aspects are starter approximations and require validation against actual route files.
- The perspective track view draws a simplified track preview; full BVE .x model and DDS scenery rendering, vehicles and full scenery integration are not yet complete.
- Windows ATS/BveEx/DetailManager/MotorMaster DLLs cannot be loaded directly on Android and require compatible native replacements.

## Build and test

Open the project in Android Studio with JDK 17 and Android SDK Platform 35, or use the **Build Android APK** GitHub Actions workflow. A successful workflow uploads a debug APK artifact.

Build success confirms compilation only. It does not prove route correctness or runtime compatibility. Test with route data that you are authorized to use, and report any parser diagnostics or unexpected behaviour so the supported command set can be expanded.

Do not commit route or vehicle packages to this repository. Keep imported content on the device and respect the rights holders' redistribution terms.
## Unity migration

A Unity 6 + URP migration foundation is being developed alongside this prototype. The existing Kotlin Android implementation is intentionally retained as the compatibility reference until the Unity runtime passes route, vehicle, signalling, station and Android-device validation. See [UnityProject/README.md](UnityProject/README.md) and [the Unity migration pull request](https://github.com/yasuosaka1129/BVE58Android/pull/2).
