# Project-wide Error Audit

Updated: 2026-12-06

## Scope

The repository contains two distinct code paths:

- `app/`: the Android application written in Kotlin and built by the Gradle workflow.
- `UnityProject/Assets/BVE/Scripts/`: Unity C# source files. The current repository tree does not contain Unity's `Packages/manifest.json`, `ProjectSettings/`, or a Unity build workflow on this branch.

A successful Gradle build therefore validates the Android/Kotlin application only. It does not compile or validate the Unity C# sources.

## Verified build

- Commit `5dacd1fff50941f051875548fc84ad57706d2962` completed the Android debug APK workflow successfully.
- The workflow was adjusted to run on development branches, so later branch changes receive the same Android build check.
- The build result is compilation/package evidence only; no Android device runtime test was performed.

## Corrected issue

### Repeated Map Include at different offsets

Previously, `BveRouteEngine.parseMap` used one global visited set for the entire route load. If the same Map file was included more than once, the later include was silently skipped, even when it was placed at a different route distance.

The set now represents the active recursion stack only. A file is removed from the set after its parse completes, allowing legitimate repeated includes while still detecting recursive include cycles. Unique map-file reporting remains de-duplicated separately.

Events at equal distances now retain source/include insertion order rather than being reordered alphabetically by source path. Invalid and negative distance declarations also produce diagnostics instead of being silently ignored or clamped.

## Remaining confirmed gaps (not compile errors)

1. Unity C# compilation is not currently verifiable from this branch because Unity project metadata and a Unity build/test workflow are absent.
2. The Android folder picker currently copies the selected SAF tree into app-private storage. It stores a persisted URI permission, but it does not operate directly on the selected shared-storage tree. This differs from the intended shared Scenarios-folder workflow.
3. Shift_JIS / Windows-31J decoding paths need verification on the minimum supported Android runtime and Unity Android runtime. Successful Kotlin compilation does not validate actual character decoding.
4. Route parsing is still a subset. Include expansion and event extraction do not establish full BVE5.8 command semantics.
5. There is no automated route-parser or simulation regression test suite in the current Android module.
6. Windows plugin DLL compatibility, full vehicle configuration loading, detailed scenery/model rendering, and accurate signal/block logic remain unimplemented.

## Next audit and repair order

1. Add focused automated tests for scenario references, nested/repeated Map Include, command splitting, and route event ordering.
2. Correct SAF storage behavior so the user-selected Scenarios tree is used according to the agreed storage design, without silently substituting app-private storage.
3. Verify and test Shift_JIS / Windows-31J decoding on Android.
4. Restore a complete Unity project structure and add a separate Unity compile validation workflow before treating the C# scripts as build-verified.
5. Continue BVE command semantics only after parser regression tests pass.

## Validation status

- Android Gradle build: passed for commit `5dacd1fff50941f051875548fc84ad57706d2962`.
- Latest route Include correction: awaiting its own branch workflow result at the time this document was written.
- Unity C# compile: not run.
- Android device runtime: not run.
