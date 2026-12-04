# DirectX .x model import foundation

## Inspected Osaka Monorail assets

The supplied Osaka Monorail Main Line Ver. 1.2 archive contains 409 `.x` files. All 409 are text-encoded DirectX X files: 395 use the `xof 0302txt 0064` header and 14 use `xof 0303txt 0032`. The inspected files use the standard Mesh, MeshMaterialList, Material, TextureFilename, MeshNormals, and MeshTextureCoords templates. Each file has one mesh object in this archive sample.

## Implemented

- Tokenizes text-encoded `.x` data, skipping whitespace and comments.
- Reads mesh vertex arrays and polygon face indices.
- Reads UV coordinates, normal arrays and per-face normal indices.
- Reads material diffuse/specular/emissive values and texture filename references.
- Expands face corners into Unity vertices so UVs and per-corner normals can be retained, then triangulates polygons.
- Creates Unity child MeshFilter / MeshRenderer objects and material instances.

## Not yet implemented

- DDS decoding and texture assignment. Texture file names are parsed and retained, but the current renderer displays diffuse material colors only.
- Binary or compressed `.x` files, animation, skinning, arbitrary custom templates, vertex colors, and Frame hierarchies/transforms.
- Full BVE-specific model positioning, span deformation, track-relative orientation, and batching/LOD/culling.
- Automated Unity Editor or Android build verification. The current environment did not have Unity or a C# compiler available, so this code is committed as an implementation stage and must be compiled/tested in Unity before use.

## Coordinate and geometry notes

The current reader preserves source vertex coordinates and flips the V texture coordinate (`v` becomes `1-v`). Polygon triangulation uses a fan, which is suitable for convex polygons; concave polygons may require a more advanced triangulator. The renderer uses the project's available URP/Standard shader fallback and does not yet load the referenced DDS files.
