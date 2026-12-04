# DirectX .x model import foundation

## Inspected Osaka Monorail assets

The supplied Osaka Monorail Main Line Ver. 1.2 archive contains 409 `.x` files. All 409 are text-encoded DirectX X files: 395 use the `xof 0302txt 0064` header and 14 use `xof 0303txt 0032`. The inspected files use the standard Mesh, MeshMaterialList, Material, TextureFilename, MeshNormals, and MeshTextureCoords templates. Each file has one mesh object in this archive sample.

## Implemented

- Tokenizes text-encoded `.x` data, skipping whitespace and comments.
- Reads mesh vertex arrays and polygon face indices.
- Reads UV coordinates, normal arrays and per-face normal indices.
- Reads material diffuse/specular/emissive values and texture filename references.
- Decodes DDS DXT1/BC1 and DXT5/BC3 base-level texture data into Unity RGBA textures.
- Shares decoded textures through a reference-counted cache so repeated structure instances do not duplicate the same texture in memory.
- Expands face corners into Unity vertices so UVs and per-corner normals can be retained, then triangulates polygons.
- Creates Unity child MeshFilter / MeshRenderer objects and material instances.

## Not yet implemented

- Additional DDS formats, DX10 headers, and mip-level upload. The inspected archive's 523 DDS files are DXT5 (467) or DXT1 (56), and both formats are supported for the first mip level.
- Binary or compressed `.x` files, animation, skinning, arbitrary custom templates, vertex colors, and Frame hierarchies/transforms.
- Full BVE-specific model positioning, span deformation, track-relative orientation, and batching/LOD/culling.
- Automated Unity Editor or Android build verification. The current environment did not have Unity or a C# compiler available, so this code is committed as an implementation stage and must be compiled/tested in Unity before use.

The archive inspection found 478 distinct texture filename references. Some referenced files are absent or misnamed in the archive (including repeated references to `2117m.dds`); those are reported as missing rather than silently substituted.

## Coordinate and geometry notes

The current reader preserves source vertex coordinates and flips the V texture coordinate (`v` becomes `1-v`). Polygon triangulation uses a fan, which is suitable for convex polygons; concave polygons may require a more advanced triangulator. The renderer uses the project's available URP/Standard shader fallback and does not yet load the referenced DDS files.
