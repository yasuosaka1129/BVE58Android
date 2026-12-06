# BVE5.8 Compatibility Roadmap

## Goal

The long-term product goal is the highest practical compatibility with BVE Trainsim 5.8 route, vehicle, sound, scenery, signalling, safety-system and driving behaviour on Android. Complete compatibility is a target, not a claim of current feature parity. Each feature must be implemented against documented behaviour and validated fixtures before it is marked compatible.

## Compatibility rules

1. Preserve BVE5.8 file syntax, defaults, units, evaluation order and error behaviour wherever verified.
2. Keep parsing, semantic interpretation, simulation state and rendering separate.
3. Never silently ignore unsupported commands. Retain source file/line diagnostics and expose unsupported features to users.
4. Prefer exact deterministic behaviour over visual approximations.
5. Keep Android-specific storage, audio and input adapters outside the format/semantics core.
6. Do not execute Windows-only plugins/DLLs on Android. Implement documented behaviour in managed code where legally and technically possible, otherwise report the missing plugin explicitly.
7. Do not bundle third-party routes, vehicles, sounds or models without redistribution permission.
8. Every compatibility claim must be linked to a fixture and automated test; device-only behaviour additionally needs Unity Editor/device verification.

## Compatibility areas and acceptance criteria

| Area | Required work | Acceptance evidence |
|---|---|---|
| Scenario files | Encoding, comments, metadata, route/vehicle references, weighted choices, relative paths | Valid/invalid scenario fixture suite |
| Text and encoding | UTF-8 and Windows-31J/Shift_JIS handling with deterministic fallback/diagnostics | Japanese fixture round-trip and Android runtime test |
| Map syntax | Full command tokenizer, includes, command chaining, quoting, numeric formats, source provenance | Parser corpus from varied BVE5.8 maps |
| Track semantics | Rail indices, RailStart, Rail, Curve, Gradient, cant, rail offsets, structures, track events | Golden event/state fixtures and route-distance comparisons |
| Track graph | Turnouts, branches, merges, route selection and continuous path traversal | Junction fixtures with path continuity checks |
| Scenery | .x and supported model formats, textures, transparency, transforms, LOD and visibility | Model/texture fixture gallery and visual comparisons |
| Vehicle configuration | Vehicle parameters, panels, train formations, car dimensions, bogies and device definitions | Vehicle import fixtures and parameter comparison |
| Vehicle physics | Mass, acceleration, resistance, braking, adhesion and train formation effects | Deterministic reference calculations and recorded runs |
| Sound | Motor, running, flange, brake, horn, door, plugin-provided sounds and sound position/loop rules | Audio event timeline comparison and Android playback test |
| Signalling | Signal aspects, signal placement, blocks, section occupancy and speed limits | Signal/block state fixtures and route playback tests |
| Safety systems | ATS and other supported BVE5.8 safety-system behaviours, acknowledgements, alarms and interventions | State-machine fixtures and scenario-based tests |
| Driving input | Master controller, brake, reverser, horn, lights, keyboard mappings and touch controls | Input equivalence tests; PC-like keyboard operation |
| Rendering | Lighting, shadows, fog, draw distance, camera, cab/panel rendering and animation | Unity Editor and Android device visual checks |
| Storage and lifecycle | Shared Scenarios folder, Android permissions/SAF where required, import errors and resume behaviour | Android storage/device tests |
| Performance | Long routes, many rails/models, memory/audio lifecycle and frame pacing | Defined Android device performance budget |

## Current verified baseline (2026-12-06)

- A limited route geometry interpreter exists for Rail(index), Curve(radius) and Gradient(per-mille).
- Independent per-rail geometry state and rail sampling foundations exist.
- A source-validation project compiles the current Unity C# source against Unity API stubs and runs smoke tests.
- This source validation is not a Unity Editor compile, Android IL2CPP build, or device test.
- A first Unity runtime world scaffold now creates a camera/light and synthetic track preview; interpreted Rail/Curve/Gradient route geometry can be passed to a runtime mesh renderer. An Editor installer creates a minimal scene and adds it to Build Settings, and an Editor APK build entry point exists. These are scaffolding only: a new `BveScenarioWorldLauncher` now connects a selected scenario, launch-plan validation, `IBveScenarioTree` route reading and Unity route rendering, with an in-memory end-to-end regression test. A read-only Unity C# `BveAndroidSafScenarioTree` now implements `IBveScenarioTree` for a previously granted SAF tree URI, including recursive enumeration and safe file reads. The actual SAF folder-picker/permission-grant flow and scenario-picker UI connection are still pending, and the Gradle APK workflow still builds the legacy native Android app.
- RailStart, cant, turnout traversal, real scenery/material/texture rendering, full vehicle import/physics, signals and safety systems are not complete.
- A shared text decoder now routes Android byte decoding through Java's charset implementation; Windows-31J aliases are kept distinct from standard Shift_JIS. Actual Android device decoding and Unity Editor code-page availability are not yet verified.
- Shared asset references can now resolve relative to a map or from the Scenarios root, which supports sibling packs such as Nagoya_Common.
- A format registry classifies common model, texture, image, audio, material, vehicle, route, configuration, animation and archive extensions. It reports support level separately from file recognition. Model formats are recognized only; DDS is metadata-only; audio has a limited Horn/Motor/Run playback path for WAV/OGG/MP3/AIFF; other image/material/config formats are not yet connected to runtime importers.
- DDS legacy headers (DXT1/3/5 and DX10 marker) can be inspected, but no DDS pixel decoder or Unity texture upload exists yet.
- A clean-room text-mode .x parser reads mesh vertices/faces, normals, UVs, basic material values and texture filenames. Model references can be resolved and text-.x meshes converted to Unity Mesh/GameObject objects. Structure.Put placements now interpolate position and orientation on the selected rail's sampled geometry and create shared-mesh instances. The current X/Y/Z mapping is a provisional lateral/vertical/longitudinal interpretation; BVE coordinate/winding and model-origin conventions still need reference-route verification. Texture pixel decoding/upload is not implemented. Binary/compressed .x, skinning and animation remain unsupported.
- The parser does not yet implement the complete BVE5.8 command set.

## Delivery phases

### Phase 1 — Format and semantic core
Build encoding support, complete tokenization, source diagnostics, include handling and a typed command/event model. Add fixtures before implementing each command family.

### Phase 2 — Track and route graph
Complete rail-state semantics, cant/offsets, RailStart and explicit connection/turnout graph. Keep geometry independent from active train path.

### Phase 3 — Vehicle and simulation
Import vehicle configuration and formations, then implement deterministic vehicle physics and train operation.

### Phase 4 — Environment and systems
Implement scenery/model rendering, sound event behaviour, signalling and supported safety systems.

### Phase 5 — Android product integration
Finish shared Scenarios storage, permissions, touch/keyboard equivalence, performance, lifecycle and device validation.

### Phase 6 — Compatibility certification
Run a broad, permission-cleared route/vehicle corpus. Compare parser outputs, event timelines, train state and visual/audio behaviour with BVE5.8 reference runs. Publish a feature matrix distinguishing verified, partial, unsupported and untested behaviours.

## Immediate next tasks

1. Add per-command typed event models with source file, line and route-distance provenance.
2. Verify Windows-31J/Shift_JIS decoding on Android and Unity Editor, including Japanese fixture files.
3. Convert parsed .x mesh data into validated Unity Mesh objects with explicit BVE-to-Unity coordinate/winding conversion, then decode/upload DDS and common raster-image formats and bind resolved material textures.
4. Verify Structure.Put axis, rail-selection and model-origin semantics against known BVE5.8 routes; then add Structure.FreeObj/related scenery commands and route-relative texture binding.
5. Add importers for vehicle panels, animation, configuration and additional audio command families, each gated by the asset format registry and explicit support diagnostics.
5. Expand the current rail interpreter to preserve per-rail state and implement documented RailStart/Curve/Gradient/Rail semantics with tests.
6. Create clean-room fixtures for parallel rails, curves, gradients, common-pack references and junctions.
7. Add a compatibility diagnostic report so every unsupported command is visible rather than silently discarded.

### Latest Unity C# increment — .x diffuse materials

- Added `BveXUnityMaterialBuilder` for supported text-.x material diffuse RGBA values and material names, with finite-value validation and range diagnostics.
- Texture filenames are deliberately reported as references only; no texture decoding/upload or route scenery placement is claimed.
- Added tests for converted material values and invalid floating-point data. Unity Editor/Android runtime rendering still needs actual Unity and device verification.

- Added a Unity object factory that connects parsed .x mesh data and converted diffuse materials to a renderable `GameObject`/`MeshFilter`/`MeshRenderer`. This is a reusable import stage, not yet wired to `Structure.Load` or route-distance placement; texture pixel loading remains unsupported.


### Latest Unity C# increment — Structure.Load route integration

- Added extraction of `Structure.Load(index, filename)` declarations from the normalized route command stream, preserving source path, line number and track distance.
- `BveWorldRuntime.LoadRoute` now stores the declaration catalog and surfaces malformed/duplicate declaration diagnostics.
- Regression fixtures cover route-to-runtime extraction, quoted filenames containing semicolons, duplicate indexes and invalid paths.
- This does not yet read `.x` files from Scenarios or place models in the world. The next stage is safe model asset resolution and explicit route-distance/coordinate placement. The existing `.x` parser/factory is not yet invoked by `Structure.Load`.


### Latest Unity C# increment — Structure.Put rail-frame placement

- Added active Rail(index) tracking to the Structure placement parser so each Structure.Put records the selected rail.
- Added interpolation of sampled rail position, tangent, normal and lateral frame at the command's route distance. X/Y/Z offsets are currently applied as lateral/vertical/longitudinal offsets.
- Added a scene builder that creates one Unity GameObject per parsed model mesh and placement, shares the imported mesh/material assets, and aligns each instance with the local rail tangent/up frame.
- BveWorldRuntime.LoadStructureModels now connects Scenarios model loading to the route geometry and placement catalog.
- Validation covers selected-rail preservation, interpolated placement coordinates, out-of-range rejection and generated instance mesh/position assignment.
- Remaining verification: compare axis/sign/model-origin conventions with BVE5.8 reference output; support route-specific rail semantics beyond the currently interpreted geometry subset; add textures and other scenery commands. Unity Editor and Android device rendering remain untested.


### Latest Unity C# increment — PNG/JPEG material textures

- Added a bounded texture loader for PNG/JPG/JPEG files referenced by text-.x materials. Encoded image input is capped at 32 MiB and unsupported extensions (including DDS) are rejected with explicit diagnostics.
- Structure model loading now resolves each material texture relative to the model file and the Scenarios tree, reads the image bytes, decodes them through Unity ImageConversion, and assigns the resulting Texture2D to the corresponding material.
- Added source validation coverage for PNG/JPEG acceptance, sampling settings, empty data and unsupported DDS rejection. The CI validation stubs exercise integration and input guards; they do not perform real image decoding.
- Remaining work: DDS decoding, texture lifetime cleanup, non-UTF-8 .x text support, material transparency/specular fidelity, and actual Unity Editor/Android device rendering verification.
