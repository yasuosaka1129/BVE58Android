# Unity C# Error Audit

Updated: 2026-12-06

## Scope

This audit covers `UnityProject/Assets/BVE/Scripts/` only. Kotlin/Android application files were not changed as part of this Unity work.

## Confirmed issues corrected

1. **Missing audio import type:** `BveVehicleAudioRuntime.cs` imported `BVE.Unity.Import` and used `BveVehicleSoundEntry`, but the namespace/type did not exist in the Unity source tree. Added the serializable data model with the fields consumed by the runtime.
2. **Audio clip lifetime:** Reconfiguring the audio component discarded references to previously loaded clips without destroying them. Configuration and object destruction now stop playback, clear AudioSource clip references, and release loaded clips.
3. **Audio loop restart:** When a loop was stopped, its AudioSource retained the same clip. The old comparison then prevented the same clip from playing again. Loop selection now restarts a stopped source even when the selected clip is unchanged.
4. **Repeated Run entries:** Multiple Run entries could start concurrent loads before the first asynchronous load completed. The runtime now starts only one Run load for a configuration.
5. **Malformed route command acceptance:** Empty command names and arbitrary text after a closing parenthesis were accepted. The tokenizer now reports these as diagnostics.
6. **Invalid scenario path fallback:** An invalid scenario path could normalize to an empty path and then resolve references as though the scenario were at the Scenarios root. Invalid scenario paths are now rejected.
7. **Invalid weighted references:** A malformed weight was diagnosed but the entire malformed text was still retained as a file path. Such entries are now skipped.
8. **Rail geometry numeric safety:** Added independent per-rail sampling with curve, gradient, lateral and vertical offsets; validates ordered distances, finite inputs, sample limits and generated coordinates. Near-straight curves use a stable midpoint approximation.

## Unity project structure

Added the Unity editor version file for Unity 6000.0.32f1 and a package manifest declaring the audio and UnityWebRequest built-in modules.

## Validation

A source-validation project compiles every C# script against a small set of Unity API stubs and runs smoke tests for command chaining, quoted arguments, route timeline construction, scenario reference safety, independent rail geometry, and the limited route-to-rail-state interpreter.

- Validation workflow: `.github/workflows/unity-source-validation.yml`
- Previous successful run for commit `38554b46cf5658003db623c92ded1e0c60cb58ad` (geometry foundation): https://github.com/yasuosaka1129/BVE58Android/actions/runs/47579679136\n- Interpreter and multi-rail regression tests passed on commit `4d0f07a0a6409535e0e90805c85d717f1f7ab05a`: https://github.com/yasuosaka1129/BVE58Android/actions/runs/47580671137\n- A follow-up change isolates each rail's active curve/gradient state and adds a regression assertion; validation is running on commit `92bc52925c51763806625e5579482803ccd25e9d`: https://github.com/yasuosaka1129/BVE58Android/actions/runs/47580736868

**Important limitation:** This is a C# source compile/smoke test, not a Unity Editor compile or Android IL2CPP build. Unity API compatibility, scene integration, Android audio playback, and runtime behavior still require validation in the actual Unity Editor/device environment.

## Remaining Unity-side work

- The sound-entry type is a data model only; a BVE vehicle sound-section importer still needs to populate it.
- A limited interpreter now handles integer `Rail(index)`, `Curve(radius)` and `Gradient(per-mille)` commands. `Curve` cant is ignored with a diagnostic; `RailStart` remains diagnostic-only. These semantics have not yet been verified against a broad BVE5.8 route corpus. The sampler consumes the resulting `BveRailState` values, and no Unity mesh renderer is connected yet.
- Shift_JIS / Windows-31J decoding needs a Unity Android-compatible implementation and runtime tests.
- Route parsing currently extracts a subset of syntax; it does not implement full BVE5.8 command semantics.
- Scenario SAF integration, vehicle configuration loading, scenery/model loading, track geometry, signal/block behavior, and full train operation are not complete.
