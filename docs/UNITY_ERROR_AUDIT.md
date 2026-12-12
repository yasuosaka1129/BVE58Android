# Unity C# Error Audit

Updated: 2026-12-12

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

The working branch contains `Packages/manifest.json`, `ProjectSettings/ProjectVersion.txt` for Unity 6000.0.32f1, and `ProjectSettings/EditorBuildSettings.asset`. The package manifest declares the audio and UnityWebRequest built-in modules. Static/source validation confirms their presence; opening the project in Unity Editor and a real Android player build remain outstanding.

## Validation

A source-validation project compiles every C# script against a small set of Unity API stubs and runs smoke tests for command chaining, quoted arguments, route timeline construction, scenario reference safety, independent rail geometry, the limited route-to-rail-state interpreter, shared text decoding, shared asset path resolution, DDS header inspection, .x mesh conversion and track-ribbon mesh generation. The latest runtime-world tests, Android-conditional source/JNI-stub compilation, and SAF packaging checks passed on working-branch commit `9fe9b4e9b150e3d6361a86e817dba2d5603aacdc` (GitHub Actions run `47675974495`).

- Validation workflow: `.github/workflows/unity-source-validation.yml`
- Previous successful run for commit `38554b46cf5658003db623c92ded1e0c60cb58ad` (geometry foundation): https://github.com/yasuosaka1129/BVE58Android/actions/runs/47579679136
- Interpreter and multi-rail regression tests passed on commit `4d0f07a0a6409535e0e90805c85d717f1f7ab05a`: https://github.com/yasuosaka1129/BVE58Android/actions/runs/47580671137
- A follow-up change isolates each rail's active curve/gradient state and adds a regression assertion; validation passed on commit `92bc52925c51763806625e5579482803ccd25e9d`: https://github.com/yasuosaka1129/BVE58Android/actions/runs/47580736868
- Shared asset resolver regression tests passed on commit `fc5a6ec96b8523f382059aab86f18d6a2324782a`: https://github.com/yasuosaka1129/BVE58Android/actions/runs/47583326646
- DDS header tests passed on commit `1496e6266eca9fdf027a59b03cf445f1a34e30e5`: https://github.com/yasuosaka1129/BVE58Android/actions/runs/47583363468
- Shared decoder and platform charset mapping passed source validation on commit `b9adba0165616de94880a3c68291e9a01e9e7206`: https://github.com/yasuosaka1129/BVE58Android/actions/runs/47583384522

**Important limitation:** This is a C# source compile/smoke test, not a Unity Editor compile or Android IL2CPP build. Unity API compatibility, scene integration, Android audio playback, and runtime behavior still require validation in the actual Unity Editor/device environment.

## Remaining Unity-side work

- The sound-entry type is a data model only; a BVE vehicle sound-section importer still needs to populate it.
- A limited interpreter handles integer `Rail(index)`, `Curve(radius)` and `Gradient(per-mille)` commands. `Curve` cant is ignored with a diagnostic; `RailStart` remains diagnostic-only. The resulting geometry is connected to procedural rail/sleeper/ballast/ground renderers and the `.x` Structure/FreeObj scene placement path. These semantics still need verification against a broad BVE5.8 route corpus.
- A shared decoder now uses Android's Java charset implementation for Android builds and .NET encodings in Editor/other builds. Windows-31J aliases are mapped separately from Shift_JIS. Android device decoding and Editor code-page availability still need runtime verification.
- Shared asset path resolution checks the map directory first and then the Scenarios root, with case-insensitive lookup and traversal protection. The shared resolver is consumed by Structure/FreeObj, vehicle-model manifest and Panel2 texture import paths; package-specific Nagoya_Common layouts still require route-corpus testing.
- DDS loading decodes DXT1/DXT3/DXT5 top-mip pixels into Unity Texture2D and retains transparent-pixel metadata. DX10 DDS, non-DXT compressed formats and full lower-mip reconstruction remain unsupported.
- A common asset-format registry classifies model, texture, image, audio, material, vehicle, route, configuration, animation and archive extensions. Text/non-compressed-binary `.x` has partial mesh/material/UV/vertex-colour support; PNG/JPEG/BMP and DXT1/3/5 DDS have partial texture support; WAV/OGG/MP3/AIFF retain the limited Horn/Motor/Run runtime path. The registry is not a promise of full BVE5.8 file-family support.
- Route parsing currently extracts a subset of syntax; it does not implement full BVE5.8 command semantics.
- The current `.x` importer and scenery renderer cover a defined mesh/material/texture subset, not every Nagoya_Common model feature. Unsupported templates, compressed `.x`, full DirectX material semantics, animation/skinning and package-specific edge cases remain. Sound-section import still needs broader BVE timing/pitch/position command support.
- Scenario SAF reading, scenario launch, vehicle performance/consist initialization, route signal/block updates and the core train/air-brake/ATS control loop are connected. The Android folder-picker/persisted permission UX, broad ATS plug-in parity, full route command coverage and real-device end-to-end operation remain incomplete.


## Text DirectX .x model parser

- Added a clean-room text-mode .x parser for Mesh vertices, polygon faces, MeshNormals, MeshTextureCoords, MeshMaterialList, basic Material values and TextureFilename references.
- Polygon faces are fan-triangulated into index triples; source polygon indices are retained.
- Validates finite numeric values, vertex/normal/material index bounds, face counts, UV counts, balanced blocks and input-size limits.
- Template declarations and unknown nested mesh blocks are skipped as balanced blocks. Binary/compressed .x, skinning, animation and other unsupported payloads are explicitly not supported.
- Added a model importer stage that resolves each parsed material's TextureFilename relative to the model file, then falls back to the Scenarios root. Missing references and non-image targets become diagnostics.
- The parser/importer produce data and resolved paths only; Unity Mesh creation exists for parsed meshes, but coordinate conversion, texture pixel decoding/upload and scenery placement are still pending.
- Clean-room fixture tests cover a quad mesh, normals, UVs, one material/texture reference, invalid indices, binary rejection and empty documents.
- Unity C# source validation for the parser fixture commit `42baf9e7f22df819c79cefd16361855ace0dd52c` completed successfully: https://github.com/yasuosaka1129/BVE58Android/actions/runs/47583726461


## Unity Mesh generation for parsed text .x models

- Added `BveXUnityMeshBuilder` to convert the currently parsed .x mesh subset into Unity `Mesh` data.
- Expands face corners so per-face-corner normals can be represented without losing hard edges; carries UVs and groups triangles into material-indexed submeshes.
- Uses 32-bit mesh indices when expanded vertex count exceeds 65,535 and rejects invalid face, vertex, normal, UV, or material references with diagnostics.
- Source vertex coordinates are preserved intentionally. Route placement and the definitive BVE-to-Unity coordinate transform remain the responsibility of the renderer and are not yet established.
- Added validation stubs and tests for quad conversion, UV/normal preservation, material submesh triangles, and invalid material indices.
- This conversion creates Mesh data only: it does not create Unity Materials, decode DDS/other texture pixels, instantiate GameObjects, or place scenery along a route.

## First Unity 3D world runtime scaffold

- Added `BveWorldRuntime`, initialized after a Unity scene loads, to ensure a MainCamera, directional light and generated track-world root exist. It creates a clearly synthetic 120 m startup preview so an empty Unity scene is not visually blank.
- Added `BveTrackRibbonMeshBuilder`, which converts interpreted per-rail geometry into a basic two-rail preview mesh with finite-value and gauge validation.
- Added `BveWorldRuntime.LoadRoute(BveRouteDocument, out diagnostics)` as the Unity-side entry point for a parsed route document. It runs the current limited Rail/Curve/Gradient interpreter and generates visible track meshes. A regression test now exercises parsed route text through this runtime rendering entry point.
- Added `BveScenarioWorldLauncher.Open(...)` to connect a selected scenario and route/vehicle candidate indexes through launch-plan validation, `BveRouteLoader`/`IBveScenarioTree`, and `BveWorldRuntime.LoadRoute`. A test uses an in-memory Scenarios tree and verifies the complete scenario-to-renderer call chain. SAF relative-path traversal checks also have regression tests.\n- Added `BveAndroidSafScenarioTree`, a Unity C# Android-only read adapter for a previously granted/persisted SAF tree URI. It recursively enumerates documents, reads route bytes through `ContentResolver.openInputStream`, normalizes relative paths and rejects traversal. It is read-only and applies recursion/file-count/read-size guards.\n- Added `BveScenarioSession` to own the Scenarios tree, refresh `BveScenarioCatalog`, expose the resulting scenario list, validate selected indexes and call `BveScenarioWorldLauncher.Open`. Its Android attach method verifies that the exact SAF URI has persisted read permission before attaching the tree.\n- **Important limitations:** the startup preview is not a real BVE route; the SAF folder-picker flow and persisted URI permission acquisition are not yet implemented (the session now validates an already-persisted grant), and the Android SAF adapter has not been compiled in a Unity Android build or tested on a device. The new launcher is therefore an integration API, not yet a complete user-facing launch flow. RailStart, track structures, .x scenery, DDS textures, material fidelity, turnouts, and vehicle/cab rendering remain incomplete.
- Added an Editor startup installer that creates a minimal `Assets/BVE/Scenes/BVEWorld.unity` scene if missing and adds it to Unity Build Settings without overwriting an existing scene. The actual scene creation occurs when the project is opened in Unity Editor.
- Added a Unity Editor menu/command-line build entry point (`BVE/Build Android APK`, `BveAndroidBuild.BuildAndroidFromCommandLine`) that builds enabled Unity scenes to `Builds/BVE58Android-Unity.apk`.
- The current `.github/workflows/android-apk.yml` still builds the separate Gradle Android app, not this Unity project. The APK from that workflow therefore does not contain this Unity runtime. A licensed Unity Editor Android build pipeline and device validation are still required.


## DirectX .x diffuse material conversion

- Added `BveXUnityMaterialBuilder` to convert parsed `.x` material names and diffuse RGBA values into Unity `Material` instances. Built-in rendering prefers the vertex-colour-aware `BVE/VertexColorStandard` shader; URP uses a URP-compatible shader.
- Rejects non-finite colour values, clamps finite out-of-range channels to Unity's 0–1 range with diagnostics, and applies resolved PNG/JPEG/BMP/DDS textures. Texture and diffuse alpha configure material blending where supported.
- Added validation coverage for material name/color preservation, explicit texture limitation diagnostics and rejection of NaN values.
- This remains a partial material implementation: it does not reproduce every DirectX material/render-state feature, nor guarantee identical sorting/lighting to BVE5.8. Scenery placement is connected separately through the route world.

- Added `BveStructureLoadParser.ParseDocument` to extract `Structure.Load` declarations from the normalized route command stream while retaining source file, line and track distance.
- `BveWorldRuntime` now uses the route `StructureCatalog` to resolve Structure List/model assets, import `.x` meshes, and instantiate placed scenery along the generated rail geometry. The Android SAF path now resolves referenced assets lazily without recursively enumerating the full Scenarios tree.
- Added route-to-world regression coverage proving a `Structure.Load` statement reaches the runtime catalog, plus fixtures for quoted paths, semicolons in filenames, duplicate indexes and invalid references.
- Added `BveXUnityModelFactory` to connect a validated .x mesh and its diffuse materials to a Unity `GameObject`, `MeshFilter` and `MeshRenderer`. A validation test confirms the object, mesh and material array are created together.
- The Unity model factory is consumed by Structure/FreeObj scene import. Text and uncompressed-binary `.x` mesh subsets and a limited material/texture subset are supported; full DirectX template, material, skinning and animation parity remains outstanding.


## Structure.Put rail-aware scenery placement increment

- Added selected Rail(index) capture to each Structure.Put placement record.
- Added route-distance interpolation of rail position and local tangent/normal/binormal vectors. Structure X/Y/Z values are provisionally interpreted as lateral/vertical/longitudinal offsets.
- Added Unity scene instantiation for each resolved .x mesh at each valid Structure.Put location. Mesh and material references are shared between instances to avoid duplicating parsed mesh data.
- Connected BveWorldRuntime.LoadStructureModels to the generated route geometry and Structure placement catalog.
- Added validation for selected rail tracking, placement interpolation, range checks, and generated GameObject mesh/position assignment.
- Compatibility caveat: this is a partial implementation. Axis signs, model origin, exact BVE placement semantics, curve/cant fidelity, texture decoding, binary .x support and full route command semantics still need verification. The CI checks source against stubs; it is not a Unity Editor build or Android device render test.


## PNG/JPEG texture import increment

- Added `BveXUnityTextureLoader` for PNG/JPG/JPEG, uncompressed 24/32-bit BMP, and DXT1/DXT3/DXT5 DDS texture bytes, with a 32 MiB encoded-file limit, extension checks, alpha metadata and decode diagnostics.
- Structure model loading now resolves each .x material texture path against the model directory/Scenarios tree, reads its bytes, decodes it with Unity ImageConversion and assigns the resulting Texture2D to the matching material.
- Validation covers PNG/JPEG paths, sampling settings, empty input and unsupported DDS rejection. The validation stub does not implement real pixel decoding; Unity Editor and Android runtime decoding remain to be verified.
- DX10 DDS, non-DXT compressed formats, lower-mip reconstruction, full DirectX material fidelity and all `.x` encoding variants remain open.


## 2026-12-12 rendering and route-integration update

- Added `MeshVertexColors` parsing for text `.x` meshes and carries indexed RGBA values into Unity `Mesh.colors`. A Built-in Render Pipeline shader, `BVE/VertexColorStandard`, multiplies vertex colour, diffuse tint and texture colour. The runtime material selector prefers this shader on the Built-in pipeline; URP still selects a URP shader and requires Editor/device validation for vertex-colour parity.
- Texture loading now exposes alpha metadata. PNG RGBA/grayscale-alpha and indexed-colour `tRNS` are detected, DXT1/DXT3/DXT5 decoded alpha is retained, and DirectX diffuse or texture alpha configures alpha blending. BMP `BI_RGB` reserved bytes are not treated as alpha. The vehicle and scenery loaders carry the texture capability metadata to their materials.
- `PutBetween` deformation now copies source per-vertex RGBA values into the deformed mesh. The existing placement tests additionally check colour/alpha preservation.
- The source-validation workflow passed on commit `4c63ab19d2ff5868e4ab5f9f423d76c07e4b18e4`: C# compile and smoke tests (including PNG RGBA/tRNS alpha metadata fixtures), Android-conditional source compile and SAF packaging validation. GitHub Actions run: `48912002625`.
- Existing route launch integration reads `Structure.Load` / Structure List templates, applies `Structure.Put` placements, loads `Background.Change` models and signal structures, then imports `FreeObj` models. Vehicle body models are loaded only from an explicit `consist.txt` manifest; the Panel2/runtime path already connects motion, BC/BP/MR/SAP/ER pressures and ATS intervention status.
- **Not yet verified:** Unity 6000.0.32f1 Editor shader compilation, actual model rendering in the Android player, transparency sort order on complex scenery, real route asset orientation on Hankyu/Osaka Monorail data, live cab animation and braking feel on device. The GitHub Actions source stubs do not render scenes or validate a Unity player build. Compressed `.x`, full DirectX template/material/animation parity, all BVE5.8 commands and complete ATS plug-in equivalence remain outstanding.


## 2026-12-12 lazy Scenarios asset resolution and Panel2 update

- Added an `IBveScenarioSelectiveTree` overload to `BveAssetReferenceResolver`: it checks the Map-relative asset path first, then the Scenarios-root fallback, using the adapter's cached folder lookups. Path traversal and absolute paths remain rejected.
- `BveWorldRuntime` now treats a selective SAF tree as a lazy asset provider and does not build a recursive path index for Structure, FreeObj or the player vehicle. `BveStructureModelLoader` uses lazy lookup for Structure List files, `.x` models and model textures; the vehicle consist asset loader resolves each manifest car model and texture on demand. Non-selective Editor/test adapters and callers supplying a shared index retain their existing index path.
- Added end-to-end source tests proving Structure List + model import and vehicle manifest + texture import perform zero recursive enumerations on a selective tree, preserve local-first/root-fallback resolution and reject paths outside Scenarios.
- Panel2 runtime added `ms` (absolute speed in m/s) and `acc` (signed longitudinal acceleration) subject mapping as optional compatibility extensions; the acceleration subject reports zero before the first successful physics step. Digit suffix handling now returns frame 10 for absent leading digits (for example, `kmphd1` below 10 km/h) and ordinary decimal digits for present positions.
- Unity C# compile/smoke tests, Android-conditional source/JNI-stub compile and SAF packaging checks passed on commit `5611927537e71e538e0114e8299fa14f78e21771` (GitHub Actions run `48913874787`). Android APK packaging workflow was running separately when this audit entry was written.
- **Remaining verification:** build/open in Unity 6000.0.32f1, device-side SAF provider behavior with real Scenarios trees, actual scene rendering/transparent sorting, station/track/model positions on the Osaka Monorail and Hankyu data, and complete BVE5.8 command/ATS plug-in parity.

 
## 2026-12-12 BVE PutBetween local-axis deformation fix

- Corrected `Structure[key].PutBetween` mesh deformation to project the separation between the two sampled rails onto the reference rail's local lateral and up axes. It no longer clips world Y or accidentally applies longitudinal separation as a deformation component.
- `flag=0` now interpolates the rail separation in local X and Y; `flag=1` drops only the local-Y component and retains local X. Mesh vertices still sample both rails at `placement.TrackPosition + vertex.z`, preserving the longitudinal route alignment and model origin.
- Added a regression fixture with a 30-degree bank, a vertical/lateral rail separation, and a 3m longitudinal offset. It verifies both flag modes against local-axis expected coordinates.
- Source validation passed on commit `e355e62c27b744cb656287fc7cd0ce2222c8d767` (GitHub Actions run `48921772851`): Unity C# source compilation/smoke tests, Android-conditional/JNI-stub compilation, and SAF packaging validation.
- **Still unverified:** rendered result in Unity 6000.0.32f1 and on Android hardware, and full route-corpus compatibility of all BVE Structure/Repeater commands.

 
## 2026-12-12 scenery LOD spatial-cell update

- Reworked `BveDistanceLodController` to bucket static scenery renderers into 128m spatial cells. Each cell receives one initial visibility pass; subsequent ticks process only cells currently inside the active LOD shell and a bounded 7×7×7 neighbourhood around the camera. Distant route cells are no longer enumerated on every LOD tick.
- Kept the existing per-renderer distance checks, Near/Middle/Far levels, shadow changes, and hysteresis thresholds. A conservative half-cell-diagonal margin is included in the cell activation/re-entry test so a renderer close to a boundary is not hidden early.
- Added periodic cleanup for destroyed renderers/cells and restoration of the authored enabled/shadow state when the LOD manager is disabled.
- Added tests for negative-coordinate cell flooring, the conservative activation/re-entry radius, initial/final cell processing, and the bounded neighbourhood radius.
- Unity C# compilation/smoke tests, Android-conditional source/JNI-stub compilation and SAF packaging validation passed on commit `26e00050ba15fa1ac5ef0559972492335274897c` (GitHub Actions run `48926927783`), including registration-state and disable/restore-state assertions.
- **Performance verification remains outstanding:** no Unity Editor profiling or Android-device frame-time/GC benchmark has been run. The optimisation assumes placed route scenery is static after registration; moving renderers would need to be re-bucketed. This change does not replace source model LOD with lower-detail meshes; it applies visibility and shadow LOD.
