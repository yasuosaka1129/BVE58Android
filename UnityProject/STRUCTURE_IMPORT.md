# BVE structure command import

This stage reads Structure.Load list files and converts Structure.Put / Repeater commands into route data. It resolves model file paths (including case-only filename mismatches) but does not yet decode .x meshes, load DDS textures, or create visible Unity objects.

## Supported commands

- Structure['key'].Put(track, x, y, z, rx, ry, rz, tilt, span)
- Structure['key'].Put0(track, tilt, span)
- Repeater['key'].Begin(track, x, y, z, rx, ry, rz, tilt, span, interval, structureKey...)
- Repeater['key'].Begin0(track, tilt, span, interval, structureKey...)
- Repeater['key'].End()

The structure and repeater keys are retained as strings. Explicit placement Z is treated as an offset from the command chainage. Repeater instances are aligned to integer multiples of the interval from route chainage zero; Begin and End only define the active range. Structure list model paths are resolved relative to the list file, with case-insensitive filename matching to accommodate case-only filename differences on Android. Repeater placement generation is lazy: callers can request only a visible chainage window instead of creating thousands of objects for an entire route.

## Current limitations

- PutBetween, track-branch geometry, variable/string expansion in structure keys, and all BVE expression forms are not implemented here.
- Track identifiers are preserved, but non-main-track geometry is not yet resolved.
- Span and Tilt are retained as metadata; curved-model deformation and tilt behavior still need to be implemented in the renderer.
- Structure.Load list files are resolved into key-to-file references. Missing assets are reported, and case-only filename mismatches are resolved where the actual file can be found. .x model decoding, DDS texture import, material conversion, and Unity object instantiation remain future work.
- This parser does not execute Windows plugin DLLs.

## Osaka Monorail route inspection

The supplied Osaka Monorail Ver. 1.2 archive contains active Structure.Put, Repeater.Begin, and Repeater.End commands in its map fragments. The import layer extracts those commands into route data. `BveMapParser.LoadMapFile` now accepts a direct `BveTs Map 2.02` entry file such as the supplied `Train_1107_1.txt`. A first-pass scene renderer places supported text `.x` models along the main track and applies DXT1/DXT5 textures; branch-track placement, span deformation, and Unity/Android verification remain incomplete.
