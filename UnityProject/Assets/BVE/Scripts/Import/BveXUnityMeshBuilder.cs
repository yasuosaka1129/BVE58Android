using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[Serializable]
public sealed class BveXUnityMeshResult
{
    public Mesh Mesh;
    public List<int> MaterialIndices = new List<int>();
    public List<string> Diagnostics = new List<string>();
    public bool IsValid;
}

/// <summary>
/// Converts the supported parsed .x mesh subset into Unity Mesh data.
/// Source coordinates are preserved; scene placement and BVE-to-Unity
/// coordinate policy must be applied by the route renderer.
/// </summary>
public static class BveXUnityMeshBuilder
{
    private const int MaxExpandedVertices = 2000000;

    public static BveXUnityMeshResult Build(BveXMesh source, string meshName)
    {
        var result = new BveXUnityMeshResult();
        if (source == null)
        {
            result.Diagnostics.Add("変換元の .x Mesh がありません。");
            return result;
        }
        if (source.Vertices == null || source.Faces == null ||
            source.Vertices.Count == 0 || source.Faces.Count == 0)
        {
            result.Diagnostics.Add("頂点または面がありません。");
            return result;
        }
        if (source.FaceNormals != null && source.FaceNormals.Count > 0 &&
            source.FaceNormals.Count != source.Faces.Count)
        {
            result.Diagnostics.Add("法線面数がMeshの面数と一致しません。");
            return result;
        }
        if (source.FaceNormals != null && source.FaceNormals.Count > 0 &&
            (source.Normals == null || source.Normals.Count == 0))
        {
            result.Diagnostics.Add(
                "面ごとの法線インデックスがありますが、法線データ本体がありません。");
            return result;
        }
        if (source.TextureCoordinates != null &&
            source.TextureCoordinates.Count > 0 &&
            source.TextureCoordinates.Count != source.Vertices.Count)
        {
            result.Diagnostics.Add("UV数が頂点数と一致しません。");
            return result;
        }
        if (source.VertexColors != null && source.VertexColors.Count > 0 &&
            source.VertexColors.Count != source.Vertices.Count)
        {
            result.Diagnostics.Add("頂点カラー数が頂点数と一致しません。");
            return result;
        }
        if (source.FaceMaterialIndices != null &&
            source.FaceMaterialIndices.Count > 0 &&
            source.FaceMaterialIndices.Count != source.Faces.Count)
        {
            result.Diagnostics.Add("面材質インデックス数が面数と一致しません。");
            return result;
        }

        int materialCount = source.Materials == null || source.Materials.Count == 0
            ? 1 : source.Materials.Count;
        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        var normals = new List<Vector3>();
        var colors = new List<Color>();
        bool hasVertexColors = source.VertexColors != null &&
            source.VertexColors.Count > 0;
        var trianglesByMaterial = new List<List<int>>();
        for (int i = 0; i < materialCount; i++)
            trianglesByMaterial.Add(new List<int>());

        for (int faceIndex = 0; faceIndex < source.Faces.Count; faceIndex++)
        {
            int[] face = source.Faces[faceIndex];
            if (face == null || face.Length < 3)
            {
                result.Diagnostics.Add("面 " + faceIndex + " の頂点数が3未満です。");
                return result;
            }

            int materialIndex = 0;
            if (source.FaceMaterialIndices != null &&
                source.FaceMaterialIndices.Count > 0)
                materialIndex = source.FaceMaterialIndices[faceIndex];
            if (materialIndex < 0 || materialIndex >= materialCount)
            {
                result.Diagnostics.Add("面 " + faceIndex + " の材質番号が範囲外です。");
                return result;
            }

            int[] faceNormalIndices = null;
            if (source.FaceNormals != null && source.FaceNormals.Count > 0)
            {
                faceNormalIndices = source.FaceNormals[faceIndex];
                if (faceNormalIndices == null || faceNormalIndices.Length != face.Length)
                {
                    result.Diagnostics.Add("面 " + faceIndex + " の法線頂点数が一致しません。");
                    return result;
                }
            }

            if ((long)vertices.Count + face.Length > MaxExpandedVertices)
            {
                result.Diagnostics.Add("展開後の頂点数が上限を超えています。");
                return result;
            }

            int firstVertex = vertices.Count;
            for (int corner = 0; corner < face.Length; corner++)
            {
                int sourceIndex = face[corner];
                if (sourceIndex < 0 || sourceIndex >= source.Vertices.Count)
                {
                    result.Diagnostics.Add("面 " + faceIndex + " の頂点番号が範囲外です。");
                    return result;
                }

                BveXVector3 position = source.Vertices[sourceIndex];
                if (position == null || !IsFinite(position.X) ||
                    !IsFinite(position.Y) || !IsFinite(position.Z))
                {
                    result.Diagnostics.Add("面 " + faceIndex + " に不正な頂点座標があります。");
                    return result;
                }
                vertices.Add(new Vector3(position.X, position.Y, position.Z));

                if (hasVertexColors)
                {
                    BveXColor color = source.VertexColors[sourceIndex];
                    if (color == null || !IsFinite(color.Red) ||
                        !IsFinite(color.Green) || !IsFinite(color.Blue) ||
                        !IsFinite(color.Alpha))
                    {
                        result.Diagnostics.Add("面 " + faceIndex +
                            " に不正な頂点カラーがあります。");
                        return result;
                    }
                    colors.Add(new Color(
                        Mathf.Clamp01(color.Red), Mathf.Clamp01(color.Green),
                        Mathf.Clamp01(color.Blue), Mathf.Clamp01(color.Alpha)));
                }
                else
                {
                    colors.Add(Color.white);
                }

                if (source.TextureCoordinates != null &&
                    source.TextureCoordinates.Count > 0)
                {
                    BveXVector2 uv = source.TextureCoordinates[sourceIndex];
                    if (uv == null || !IsFinite(uv.U) || !IsFinite(uv.V))
                    {
                        result.Diagnostics.Add("面 " + faceIndex + " に不正なUVがあります。");
                        return result;
                    }
                    // Direct3D .x MeshTextureCoords use a top-left origin
                    // (V grows downward). Unity mesh UVs use a bottom-left
                    // origin, so convert V once here for every .x material.
                    // Texture decoders already upload image rows in Unity's
                    // bottom-up pixel order; leaving V unchanged would invert
                    // every referenced texture vertically.
                    uvs.Add(new Vector2(uv.U, 1f - uv.V));
                }
                else
                {
                    uvs.Add(Vector2.zero);
                }

                if (faceNormalIndices != null)
                {
                    int normalIndex = faceNormalIndices[corner];
                    if (normalIndex < 0 || normalIndex >= source.Normals.Count)
                    {
                        result.Diagnostics.Add("面 " + faceIndex + " の法線番号が範囲外です。");
                        return result;
                    }
                    BveXVector3 normal = source.Normals[normalIndex];
                    if (normal == null || !IsFinite(normal.X) ||
                        !IsFinite(normal.Y) || !IsFinite(normal.Z))
                    {
                        result.Diagnostics.Add("面 " + faceIndex + " に不正な法線があります。");
                        return result;
                    }
                    double normalLength = Math.Sqrt(
                        (double)normal.X * normal.X +
                        (double)normal.Y * normal.Y +
                        (double)normal.Z * normal.Z);
                    if (!IsFinite(normalLength) || normalLength < 1e-12)
                    {
                        result.Diagnostics.Add("面 " + faceIndex +
                            " に長さゼロの法線があります。");
                        return result;
                    }
                    // DirectX exporters do not always normalize MeshNormals.
                    // Unity lighting expects unit-length vertex normals.
                    float inverseNormalLength = (float)(1.0 / normalLength);
                    normals.Add(new Vector3(
                        normal.X * inverseNormalLength,
                        normal.Y * inverseNormalLength,
                        normal.Z * inverseNormalLength));
                }
            }

            List<int[]> faceTriangles;
            string triangulationDiagnostic;
            if (!TryTriangulateFace(face, source.Vertices,
                out faceTriangles, out triangulationDiagnostic))
            {
                result.Diagnostics.Add("面 " + faceIndex +
                    " を三角形分割できません: " + triangulationDiagnostic);
                return result;
            }

            List<int> triangles = trianglesByMaterial[materialIndex];
            for (int triangleIndex = 0;
                triangleIndex < faceTriangles.Count; triangleIndex++)
            {
                int[] triangle = faceTriangles[triangleIndex];
                triangles.Add(firstVertex + triangle[0]);
                triangles.Add(firstVertex + triangle[1]);
                triangles.Add(firstVertex + triangle[2]);
            }
        }

        if (vertices.Count == 0)
        {
            result.Diagnostics.Add("有効な頂点がありません。");
            return result;
        }

        var mesh = new Mesh();
        mesh.name = string.IsNullOrEmpty(meshName) ? source.Name ?? "BVE .x Mesh" : meshName;
        if (vertices.Count > 65535)
            mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetColors(colors);
        if (normals.Count == vertices.Count)
            mesh.SetNormals(normals);
        mesh.subMeshCount = materialCount;
        for (int i = 0; i < materialCount; i++)
            mesh.SetTriangles(trianglesByMaterial[i], i, false);
        if (normals.Count != vertices.Count)
            mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        result.Mesh = mesh;
        for (int i = 0; i < materialCount; i++)
            result.MaterialIndices.Add(i);
        if (source.Normals == null || source.Normals.Count == 0)
            result.Diagnostics.Add("法線がないためUnityで自動計算しました。");
        result.IsValid = true;
        return result;
    }

    private static bool TryTriangulateFace(
        int[] face,
        List<BveXVector3> sourceVertices,
        out List<int[]> triangles,
        out string diagnostic)
    {
        triangles = new List<int[]>();
        diagnostic = string.Empty;
        if (face == null || face.Length < 3)
        {
            diagnostic = "面の頂点数が不足しています。";
            return false;
        }
        if (face.Length == 3)
        {
            triangles.Add(new[] { 0, 1, 2 });
            return true;
        }

        // Newell's method finds a stable polygon normal without assuming
        // that the face is aligned to a particular world axis.
        double nx = 0.0, ny = 0.0, nz = 0.0;
        for (int i = 0; i < face.Length; i++)
        {
            BveXVector3 a = sourceVertices[face[i]];
            BveXVector3 b = sourceVertices[face[(i + 1) % face.Length]];
            nx += ((double)a.Y - b.Y) * ((double)a.Z + b.Z);
            ny += ((double)a.Z - b.Z) * ((double)a.X + b.X);
            nz += ((double)a.X - b.X) * ((double)a.Y + b.Y);
        }
        if (!IsFinite(nx) || !IsFinite(ny) || !IsFinite(nz) ||
            nx * nx + ny * ny + nz * nz < 1e-20)
        {
            diagnostic = "面の法線または面積がゼロです。";
            return false;
        }

        int dropAxis = Math.Abs(nx) >= Math.Abs(ny) &&
            Math.Abs(nx) >= Math.Abs(nz) ? 0 :
            (Math.Abs(ny) >= Math.Abs(nz) ? 1 : 2);
        var points = new List<Vector2>(face.Length);
        for (int i = 0; i < face.Length; i++)
        {
            BveXVector3 v = sourceVertices[face[i]];
            if (dropAxis == 0) points.Add(new Vector2(v.Y, v.Z));
            else if (dropAxis == 1) points.Add(new Vector2(v.X, v.Z));
            else points.Add(new Vector2(v.X, v.Y));
        }

        double signedAreaTwice = 0.0;
        for (int i = 0; i < points.Count; i++)
        {
            Vector2 a = points[i], b = points[(i + 1) % points.Count];
            signedAreaTwice += (double)a.x * b.y - (double)b.x * a.y;
        }
        if (!IsFinite(signedAreaTwice) || Math.Abs(signedAreaTwice) < 1e-10)
        {
            diagnostic = "投影した面の面積がゼロです。";
            return false;
        }
        double winding = signedAreaTwice > 0.0 ? 1.0 : -1.0;
        var remaining = new List<int>(face.Length);
        for (int i = 0; i < face.Length; i++) remaining.Add(i);

        int attempts = 0;
        while (remaining.Count > 3 && attempts < face.Length * face.Length)
        {
            bool clipped = false;
            for (int i = 0; i < remaining.Count; i++)
            {
                int previous = remaining[(i + remaining.Count - 1) % remaining.Count];
                int current = remaining[i];
                int next = remaining[(i + 1) % remaining.Count];
                if (Cross2D(points[previous], points[current], points[next]) *
                    winding <= 1e-10)
                    continue;

                bool containsVertex = false;
                for (int j = 0; j < remaining.Count; j++)
                {
                    int candidate = remaining[j];
                    if (candidate == previous || candidate == current ||
                        candidate == next) continue;
                    if (PointInTriangle(points[candidate], points[previous],
                        points[current], points[next], winding))
                    {
                        containsVertex = true;
                        break;
                    }
                }
                if (containsVertex) continue;

                triangles.Add(new[] { previous, current, next });
                remaining.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped)
            {
                diagnostic = "自己交差、重複頂点、または退化した輪郭を検出しました。";
                triangles.Clear();
                return false;
            }
            attempts++;
        }

        if (remaining.Count != 3 ||
            Math.Abs(Cross2D(points[remaining[0]], points[remaining[1]],
                points[remaining[2]])) <= 1e-10)
        {
            diagnostic = "最後の三角形が退化しています。";
            triangles.Clear();
            return false;
        }
        triangles.Add(new[] { remaining[0], remaining[1], remaining[2] });
        return true;
    }

    private static double Cross2D(Vector2 a, Vector2 b, Vector2 c)
    {
        return ((double)b.x - a.x) * ((double)c.y - a.y) -
            ((double)b.y - a.y) * ((double)c.x - a.x);
    }

    private static bool PointInTriangle(
        Vector2 point, Vector2 a, Vector2 b, Vector2 c, double winding)
    {
        const double epsilon = 1e-10;
        return Cross2D(a, b, point) * winding >= -epsilon &&
            Cross2D(b, c, point) * winding >= -epsilon &&
            Cross2D(c, a, point) * winding >= -epsilon;
    }

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
