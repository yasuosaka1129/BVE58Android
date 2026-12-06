# BVE58Android — Unity migration foundation

This folder starts the Unity-based rendering/runtime migration while the existing Kotlin Android prototype remains intact as a compatibility reference. Do not delete the Kotlin implementation until the Unity implementation passes route-by-route parity checks.

## Android APK build

See [ANDROID_BUILD.md](ANDROID_BUILD.md) for the Unity license setup, GitHub Actions build procedure, and APK artifact download steps. The workflow performs a real Unity Editor Android build only when the UNITY_LICENSE repository secret is configured; otherwise it explicitly skips compilation.

## Open in Unity

Open this folder as a Unity project using Unity 6 (6000.0.32f1 baseline) with the Universal Render Pipeline (URP). The initial Android preview scene is `Assets/Scenes/BvePreview.unity` and is already listed in `ProjectSettings/EditorBuildSettings.asset`. The scripts are under `Assets/BVE/Scripts`. To test the route preview on Android, extract an authorized BVE route package into `Application.persistentDataPath/BVE/Routes/` while preserving its folder structure; the initial scene looks for `BVE/Routes/Train_1107_1.txt`. Change `mapFilePath` in the Inspector if the route's entry Map filename differs. When no map is present, the scene shows a basic placeholder track and the expected file path. Create another scene with:
- A GameObject containing `BveTrackMeshRenderer`, `MeshFilter` and `MeshRenderer` (the bootstrap creates this automatically after parsing a map).
- A URP/Lit material assigned to the MeshRenderer.
- `BveMapPreviewBootstrap` on a scene GameObject; it reads a direct Map 2.02 file, builds the alignment and passes the resulting geometry to the track renderer. This is currently a development preview path, not the finished in-app route import/menu.

## Current migration foundation

- Scenario title, Route and Vehicle reference discovery. Scenario Vehicle paths are resolved relative to the scenario and recorded for the vehicle loader.
- BVE Map 2.02 distance-marker parsing (for example `9981;`), inline multiple statements, multi-line command arguments, and legacy `distance, command` rows.
- Numeric distance expressions and numeric variables such as `$a=42240;` and `$Cab16+7;`.
- Include parsing for both `Include('file.txt');` and `include'file.txt';`, with recursion protection and duplicate-include handling.
- Original command text, source filename and line number retained as route events.
- Main-track `Curve.BeginTransition`, `Curve.Begin`, `Curve.BeginCircular`, `Curve.Change`, `Curve.Interpolate`, `Curve.SetFunction`, `Curve.SetGauge`, `Curve.End`, and main `Gradient.BeginTransition`, `Gradient.BeginConst`, `Gradient.Begin`, `Gradient.Interpolate`, `Gradient.End` converted to alignment profiles.
- `Curve.SetGauge` is retained as a chainage-based gauge profile; rail spacing and sleeper cant alignment use the local gauge sample instead of a single scene-wide gauge value. A route-loading adapter can pass the completed model directly with `trackRenderer.SetGeometry(BveTrackGeometryBuilder.Build(route))`.
- Incrementally cached track geometry samples to avoid reintegrating from chainage zero on every query.
- `BveTrackGeometryBuilder.BuildAll()` discovers numeric and named `Track[key]` prefixes and builds a separate chainage-based geometry model per track key. Unqualified alignment commands remain assigned to track `0`. `Track[key].Position(x,y)` applies an immediate lateral/vertical offset, while `Track[key].X.Interpolate(x, radius)` (position component only) and `Track[key].Y.Interpolate(y, radius)` (position component only) generate interpolated offsets relative to the player rail. Other-track `Cant.Interpolate(cant)` (including the legacy `Cant(cant)` form) now creates a cant profile using the BVE half-sine interpolation function by default; `Cant.SetFunction(0)` selects half-sine and `Cant.SetFunction(1)` selects linear interpolation for subsequent cant segments. `Cant.SetGauge(gauge)` (including legacy `Gauge(gauge)`) creates a per-track gauge profile. The Unity preview now creates a separate procedural rail/ballast/sleeper mesh for each discovered track key and updates their visible chainage windows together. Secondary tracks inherit the main-track curve and gradient as their reference alignment. The relative horizontal radius / vertical pitch parameters, full other-track cant transition/function commands, switch geometry and branch topology remain pending; `Structure.Put` and `Repeater.Begin` placements now resolve their `TrackKey` and are rendered against that track's geometry when the key exists; missing track references are reported as diagnostics. `Structure.PutBetween(trackKey1, trackKey2[, flag])` is parsed and the model is stretched laterally across the two sampled track positions; flag 0 also interpolates vertical offset across the model and flag 1 preserves its vertical shape. This is a first-pass mesh deformation and does not yet reproduce every BVE model pivot, rotation, curve-span or topology edge case. Full switch topology remains pending.
- Procedural rail, ballast and cant-aligned sleeper mesh generation.
- A starter train-dynamics class and normalized touch/controller input foundation. The route-preview bootstrap instantiates prototype dynamics from parsed vehicle parameters, applies normalized controller inputs each frame, and binds speed/handle/door state to the cab panel. A route runtime profile supplies the train's current gradient and the active `SpeedLimit.Begin` / `SpeedLimit.End` limit; speed-limit events are precomputed, and track curvature/gradient profile sampling uses binary search instead of scanning every segment.
- A non-fatal route validator that reports invalid chainage, event ordering, missing structure assets, unresolved structure keys, and geometry sampling errors without discarding parsed commands.

## Route validation

After parsing a route, call `BveRouteValidator.Validate(route, geometry)` from namespace `BVE.Unity.Validation`. The returned strings are diagnostics, not a certification of full BVE compatibility. Warnings and informational messages do not stop the route from loading. The validator checks the data currently represented by the migration model; it cannot detect unsupported BVE semantics that have not yet been parsed.

## Compatibility status — important

This is a migration foundation, **not yet a full BVE 5.8 player**. The parser preserves many route commands but does not yet implement the complete BVE command grammar or all BVE 5.8 semantics. In particular:
- Every expression/function, all scenario route-selection semantics, all track-index rules, and every legacy encoding edge case still need implementation and validation.
- Main-track curve/gradient interpretation is an initial adapter. `Curve.SetGauge` is supported as a piecewise-constant gauge profile, but curve center offsets, other-track positioning/cant, switches, branches, vertical/horizontal transition-function variants, and route-specific edge cases need further work.
- `Station.Load()` reads BVE Station List 2.00 files relative to the Map file, including UTF-8 / Shift-JIS text, quoted CSV fields, station keys and display names, arrival/departure time strings, standard stoppage seconds, signal flag, alighting time, passenger ratio, sound keys and door-related fields. Arrival `p` is interpreted as a pass-through marker and departure `t` as a terminal marker; ordinary `HH:mm:ss` values are parsed into seconds since midnight, while malformed time strings generate diagnostics. `Station[key].Put(door, margin1, margin2)` markers are joined to this metadata and the HUD shows the display name, approach distance, door side, timetable values and standard stoppage duration. Timetable clock progression, arrival/departure scheduling, actual dwell countdown, automatic stopping, signal interlocking and door operation are not implemented. Signals, sections, beacons and sounds are parsed as events but are not yet fully interpreted by runtime systems.
- `.x` models and DDS textures need dedicated import/conversion support; this folder does not yet render the route package's complete asset set.
- BVE Vehicle 2.00 manifests and Vehicle Parameters 2.01 files are parsed for vehicle dependencies, consist mass, motor/trailer counts and weights, inertia factors, cab notch counts, brake-system settings and door close time. Power/Brake Force tables are loaded and speed-interpolated as an initial traction/electric-brake model; exact notch-to-curve selection, current tables, pneumatic brake blending and inertia effects remain future work.
- BVE Instrument Panel 2.01 files are parsed into platform-neutral `This`, `PilotLamp`, `Needle`, `DigitalGauge` and `DigitalNumber` element descriptions. The parser resolves and checks referenced day/night images and reports missing assets. A panel runtime evaluator now maps the currently modelled speed, power notch, brake notch, all-doors-closed state and elapsed time to BVE subjects; it also calculates needle angles, digital-gauge angles and digital-number frame indices, including digit suffixes such as `kmphd0`–`kmphd2`. Unmodelled subjects (for example pressure, current and ATS plugin values) intentionally return unsupported rather than fabricated values. A first-pass Unity OnGUI renderer now draws the daytime base image, pilot lamps, rotating needle images, radial DigitalGauge indicators and vertical digital-number strips. It loads uncompressed 24/32-bit BMP plus PNG/JPEG, applies BVE transparent-color keys, resolves panel images relative to the panel file, and can be attached to the route preview. DigitalNumber frames outside the source image's available range are hidden instead of clamped. Its state adapter reads speed, handle notches and door state from the train-dynamics object when bound. The preview bootstrap now creates a starter dynamics instance from the parsed vehicle performance configuration (or fallback values), applies the controller router each frame, and advances the prototype physics. The runtime profile samples the parsed route gradient at the train's current chainage and applies the latest `SpeedLimit.Begin` / `SpeedLimit.End` event; speed-limit events are precomputed for efficient runtime lookup. Inspector grade and speed-limit values remain fallbacks when route data is unavailable. Train-length-based speed-limit release, signal-derived limits and full BVE route simulation are not yet implemented. Night image switching, perspective/Tilt, natural needle damping, and fully modelled pressure/current/ATS subjects are not yet supported; DigitalGauge rendering remains a first-pass radial indicator, not a complete BVE cab perspective renderer.
- Signal aspects, block occupancy, ATS/ATC/other protection systems, station stop offsets, door sides and door timing need BVE-specific implementations.
- Windows ATS/BveEx DLL plugins cannot execute directly on Android; equivalent native implementations are required.
- JC-PS101U and Densha de GO! controller compatibility on the target Android device remains unverified until tested with the actual hardware.
- The procedural track renderer currently builds rail/ballast ribbons and basic cant-aligned sleeper boxes. Railhead/web/foot profiles, fasteners, switches, structures, scenery and catenary are next-stage work.

## Migration rule

Keep the Kotlin prototype available until the Unity runtime has:
1. Parsed the same scenario and included map files.
2. Produced matching route event distances and diagnostics.
3. Matched track centerline, gradient, cant and transition profiles.
4. Matched vehicle performance and braking against test cases.
5. Passed station, door, signal and protection-system tests.
6. Built and run on a real Android device with a measured frame-time and memory budget.

Never commit third-party route/vehicle packages without redistribution permission.


Station runtime preview: `Station.Load()` loads Station List 2.00 metadata and `Station[key].Put(door, margin1, margin2)` markers are joined by station key. The HUD shows the station display name, stop distance, door direction, formatted arrival/departure times (including pass-through and terminal markers) and configured standard stop duration. These timetable values are informational only: timetable clock progression, schedule enforcement, dwell countdown, automatic stopping, signal interlocking and door operation are not implemented.


Station approach HUD: the next station remains visible before the train enters its stop window, and is cleared after passing the configured stop boundary. The display is advisory only and does not command the brakes or doors.
