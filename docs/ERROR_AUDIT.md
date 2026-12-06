# Project-wide Error Audit

Updated: 2026-12-06

## Scope

The repository contains two distinct code paths:

- `app/`: the Android application written in Kotlin and built by the Gradle workflow.
- `UnityProject/Assets/BVE/Scripts/`: Unity C# source files. The current working branch now contains `UnityProject/Packages/manifest.json`, `UnityProject/ProjectSettings/ProjectVersion.txt`, and `EditorBuildSettings.asset`, plus a Unity C# source-validation workflow. The metadata is present, but the repository still does not run a licensed Unity Editor compile or Unity Android player build in CI.

A successful Gradle build therefore validates the Android/Kotlin application only. It does not compile or validate the Unity C# sources.

## Verified build

- Commit `5dacd1fff50941f051875548fc84ad57706d2962` completed the Android debug APK workflow successfully.
- The workflow was adjusted to run on development branches, so later branch changes receive the same Android build check.
- The build result is compilation/package evidence only; no Android device runtime test was performed.

## Corrected issues

### Repeated Map Include at different offsets

Previously, `BveRouteEngine.parseMap` used one global visited set for the entire route load. If the same Map file was included more than once, the later include was silently skipped, even when it was placed at a different route distance.

The set now represents the active recursion stack only. A file is removed from the set after its parse completes, allowing legitimate repeated includes while still detecting recursive include cycles. Unique map-file reporting remains de-duplicated separately.

Events at equal distances now retain source/include insertion order rather than being reordered alphabetically by source path. Invalid and negative distance declarations also produce diagnostics instead of being silently ignored or clamped.

### Station stop integration

The simulation could approach a station marker and then fail to settle exactly at it because the final integration step could cross the marker or stop just short and resume traction. The simulation now clamps the final step to the station marker and applies a holding brake within the stop tolerance.

### ZIP import rollback

The ZIP importer previously deleted the current Scenarios directory before validating the new archive. A damaged or unreadable ZIP could therefore erase a working import. Imports now extract into a staging directory and replace the previous data only after extraction succeeds; the previous directory is restored if promotion fails.

## Regression tests

- Added a simulation test for stopping at and holding a station marker.
- Added route-engine tests for including the same Map at multiple offsets and detecting recursive Include cycles.
- The Android CI workflow now runs `:app:testDebugUnitTest` before `:app:assembleDebug`.

## Remaining confirmed gaps (not compile errors)

1. Unity C# compilation is not currently verifiable from this branch because Unity project metadata and a Unity build/test workflow are absent.
2. The Android folder picker currently copies the selected SAF tree into app-private storage. It stores a persisted URI permission, but it does not operate directly on the selected shared-storage tree. This differs from the intended shared Scenarios-folder workflow.
3. Shift_JIS / Windows-31J decoding paths need verification on the minimum supported Android runtime and Unity Android runtime. Successful Kotlin compilation does not validate actual character decoding.
4. Route parsing is still a subset. Include expansion and event extraction do not establish full BVE5.8 command semantics.
5. Regression coverage is still limited to the initial station-stop and Include cases; scenario references, malformed command splitting, and event ordering need dedicated tests.
6. Windows plugin DLL compatibility, full vehicle configuration loading, detailed scenery/model rendering, and accurate signal/block logic remain unimplemented.

## Next audit and repair order

1. Expand regression tests for scenario references, nested Includes, malformed command splitting, and route event ordering.
2. Correct SAF storage behavior so the user-selected Scenarios tree is used according to the agreed storage design, without silently substituting app-private storage.
3. Verify and test Shift_JIS / Windows-31J decoding on Android.
4. Restore a complete Unity project structure and add a separate Unity compile validation workflow before treating the C# scripts as build-verified.
5. Continue BVE command semantics only after parser regression tests pass.

## Validation status

- Android Gradle build and unit tests: passed for commit `f35c0576e74d95ddaa06b4bdd3e4ec8a1d85f78d` (includes the station-stop regression test).
- Route Include regression tests and subsequent importer changes: validation is running on the latest branch commit; check the branch Actions result before treating these newest changes as verified.
- Unity C# source validation (including Android-conditional source/JNI stubs and SAF packaging checks): passed on working-branch commit `9fe9b4e9b150e3d6361a86e817dba2d5603aacdc` (GitHub Actions run `47675974495`). This is not a Unity Editor compile.
- Legacy Gradle Android debug APK and unit tests: passed on the same commit (GitHub Actions run `47675974469`). This APK is the separate legacy Android/Kotlin application, not the Unity runtime.
- Unity Editor compile, Unity Android player/IL2CPP build, and Android device runtime: not run.
