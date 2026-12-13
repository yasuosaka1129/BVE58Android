# BVE structure, scenery and track rendering

The Unity route preview now resolves BVE structure lists, imports supported text DirectX `.x` models and DDS textures, places models against named track geometry, and streams visible scenery as the train moves. This is a working first-pass renderer, not yet complete BVE 5.8 asset/command parity.

## Map commands and asset references

The import layer reads `Structure.Load('...')` list files relative to the Map file and resolves each structure key to its model path relative to the list file. Text lists use the shared BVE encoding reader (UTF-8 / declared encoding / CP932), and case-only path mismatches are resolved for Android filesystems. Missing list files and model paths are retained as route diagnostics.

Supported placement forms:

- `Structure['key'].Put(track, x, y, z, rx, ry, rz, tilt, span)`
- `Structure['key'].Put0(track, tilt, span)`
- `Structure['key'].PutBetween(trackKey1, trackKey2[, flag])`
- `Repeater['key'].Begin(track, x, y, z, rx, ry, rz, tilt, span, interval, structureKey...)`
- `Repeater['key'].Begin0(track, tilt, span, interval, structureKey...)`
- `Repeater['key'].End()`

Structure/repeater keys remain strings. Placement chainage and track keys are retained. Repeater instances are expanded lazily only for the requested visible chainage window, with the interval phase aligned to route chainage zero. Named-track placements sample the corresponding track geometry when that track exists. `PutBetween` places and first-pass deforms a model between two named track samples; flag 0 also interpolates vertical difference and flag 1 preserves the original vertical shape.

## DirectX .x and DDS asset loading

The current text `.x` reader supports:

- Mesh vertex arrays, polygon faces, per-corner normals, UV coordinates and material indices.
- Material diffuse/specular/emissive values, diffuse opacity and texture filename references.
- Nested `Frame` / `FrameTransformMatrix` hierarchies, with parent/child transforms composed and baked into vertices and inverse-transpose normals. Mirrored frame transforms correct triangle winding.
- Simple concave polygon triangulation through projected 2D ear clipping, with diagnostics and a fallback for unsupported/degenerate polygons.
- DDS DXT1/BC1 and DXT5/BC3 first-mip decoding, shared texture caching and alpha blending for the supported material shaders.

Parsed CPU-side `.x` model data is cached for repeated placements (up to 96 model files and 350,000 cached vertices). Each placed object still receives its own Unity Mesh/Material instances, so model deformation remains per instance. DDS textures use a separate reference-counted texture cache.

## Scene placement and visible-window streaming

`BveStructureSceneRenderer` creates Unity GameObjects for supported `Structure.Put` and `Repeater` placements and also loads ground-signal aspect/glare models. It sets track-relative position and heading, loads the referenced model, applies first-pass `PutBetween` deformation, and enables real-time shadow casting/receiving.

The preview first builds track 0 and each discovered named track. Its procedural track mesh now contains a rail-foot / rail-web / rail-head cross-section, ballast ribbon and cant-aligned sleeper meshes. Gauge and cant are sampled from the corresponding track geometry.

Scenery and signal models are streamed around the train. The scene window advances with the cab, refreshing after a 250 m chainage shift. Existing structure/repeater objects that remain in the visible window are retained; only newly visible placements are instantiated and placements outside the window are destroyed. Signal aspect models are refreshed separately so they can follow the current block/occupancy aspect. The `.x` parse cache avoids re-parsing the same source model for every repeated trackside placement.

## Stations, platforms and overhead wires

`Station.Load()` and `Station[key].Put(...)` provide station names, timetable metadata and stop markers for the driving HUD. They do not define the physical 3D platform by themselves. Physical station buildings, platforms, roofs, signs, poles, catenary and other scenery appear when the route's Map/Include files reference their model keys through `Structure.Load` and place them with `Structure.Put` or `Repeater.Begin`.

Consequently, a route whose station/platform or overhead-wire models are not listed/placed in its BVE Map data will not receive invented geometry from the station timetable file. Missing or unsupported model references are reported in the scene diagnostics.

## Current limitations

- Binary/compressed `.x`, arbitrary custom templates, vertex colors, animation, skinning and animated frame tracks are not supported.
- DDS support is currently DXT1/DXT5 base mip only. DX10 headers, other compression modes and mip-level upload are pending.
- `Tilt` and `Span` are retained in route data but are not yet applied for every placement. Full curved-span deformation, model-pivot rules, cant/curve correction, switch topology, advanced culling/LOD and batching remain incomplete.
- The generated rail cross-section is a procedural approximation. Exact route-specific rail profiles, fasteners, switches, track joints and all sleeper/ballast variants still need to be loaded or implemented.
- Full station/timetable behaviour, signals/protection, and Windows plugin DLL replacements are separate runtime work.
- Unity Editor compilation and physical Android device verification remain required. The repository's static integrity check does not replace those tests.

## Osaka Monorail route inspection

The supplied Osaka Monorail Ver. 1.2 package was previously inspected as containing 409 text `.x` files and 523 DXT1/DXT5 DDS textures. A first-pass route preview can load the supported model/texture subset when those assets are referenced by the route's Structure list and placement commands. Unsupported files and missing references remain diagnostics rather than being substituted with unrelated objects.
