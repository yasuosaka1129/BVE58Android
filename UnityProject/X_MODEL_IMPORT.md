# DirectX .x model import foundation

## Inspected Osaka Monorail assets

The supplied Osaka Monorail Main Line Ver. 1.2 archive contains 409 `.x` files. All 409 are text-encoded DirectX X files: 395 use the `xof 0302txt 0064` header and 14 use `xof 0303txt 0032`. The inspected files use the standard Mesh, MeshMaterialList, Material, TextureFilename, MeshNormals, and MeshTextureCoords templates. Each file has one mesh object in this archive sample.

## Implemented

- Tokenizes text-encoded `.x` data, skipping whitespace and comments.
- Walks nested `Frame` scopes, reads `FrameTransformMatrix`, composes parent/child transforms, and bakes the resulting transforms into mesh vertices and inverse-transpose normals. Mirrored frames also correct triangle winding.
- Reads mesh vertex arrays and polygon face indices.
- Reads UV coordinates, normal arrays and per-face normal indices.
- Reads material diffuse/specular/emissive values and texture filename references.
- Decodes DDS DXT1/BC1 and DXT5/BC3 base-level texture data into Unity RGBA textures.
- Shares decoded textures through a reference-counted cache so repeated structure instances do not duplicate the same texture in memory.
- Expands face corners into Unity vertices so UVs and per-corner normals can be retained, then triangulates simple concave polygons with projected 2D ear clipping; unsupported/degenerate polygons emit a diagnostic and use a fan fallback.
- Creates Unity child MeshFilter / MeshRenderer objects and material instances.
- Applies DirectX Material diffuse opacity and decoded DDS per-pixel alpha to URP Lit and Built-in Standard blending, including transparent render queue and depth-write settings.
- Detects non-opaque pixels during DDS decode and caches the transparency flag with the reference-counted texture, avoiding a repeated pixel scan for every material instance.
- Resolves referenced DDS paths relative to the `.x` file (including case-only filename differences), then assigns decoded DXT1/DXT5 textures.
- Uses a shared reference-counted texture cache so repeated route structures reuse texture memory.
- Adds a first-pass route scene renderer and a `BveMapPreviewBootstrap` component that can load a direct BVE Map 2.02 file and display supported structures in a chosen chainage window.

## Not yet implemented

- Additional DDS formats, DX10 headers, and mip-level upload. The inspected archive's 523 DDS files are DXT5 (467) or DXT1 (56), and both formats are supported for the first mip level.
- Binary or compressed `.x` files, animation, skinning, arbitrary custom templates, and vertex colors. Frame transform support covers the standard `Frame` / `FrameTransformMatrix` hierarchy; unusual extension templates and animated frame tracks are not interpreted.
- Full BVE-specific model positioning, span deformation, track-relative orientation, and batching/LOD/culling.
- Automated Unity Editor or Android build verification. The current environment did not have Unity or a C# compiler available, so this code is committed as an implementation stage and must be compiled/tested in Unity before use.

The archive inspection found 478 distinct texture filename references. Some referenced files are absent or misnamed in the archive (including repeated references to `2117m.dds`); those are reported as missing rather than silently substituted.

## Quick preview setup

1. In a Unity scene, create an empty GameObject and add `BveMapPreviewBootstrap`.
2. Set `Map File Path` to the extracted `Train_1107_1.txt` file (or another direct `BveTs Map 2.02` entry file).
3. Set `Visible Start Meters` and `Visible End Meters` to the chainage range to preview.
4. Open the component context menu and run `Load BVE Map Preview`.

The direct Map loader expands Include files as inserted map content: each included file starts its own distance-marker state at 0 m, the parent distance state resumes after the include, and nested include paths are resolved from the entry map directory. This matches the inspected BVE Map include behavior. The preview currently renders supported structures on Track 0 only. It does not yet generate the complete route scene, resolve branch tracks, or create a final Android-ready route package. On Android, the route files must first be copied/extracted to a normal readable app file location; automatic archive import is a separate task.

## Coordinate and geometry notes

The current reader preserves source vertex coordinates and flips the V texture coordinate (`v` becomes `1-v`). Polygon triangulation projects each face onto its dominant plane and uses ear clipping for simple concave polygons. Self-intersecting or degenerate faces are not guaranteed and fall back to fan triangulation with a diagnostic. The renderer uses the project's available URP/Standard shader fallback and loads the supported DDS formats described above.
