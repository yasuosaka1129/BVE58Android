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
        if (source.TextureCoordinates != null &&
            source.TextureCoordinates.Count > 0 &&
            source.TextureCoordinates.Count != source.Vertices.Count)
        {
            result.Diagnostics.Add("UV数が頂点数と一致しません。");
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

                if (source.TextureCoordinates != null &&
                    source.TextureCoordinates.Count > 0)
                {
                    BveXVector2 uv = source.TextureCoordinates[sourceIndex];
                    if (uv == null || !IsFinite(uv.U) || !IsFinite(uv.V))
                    {
                        result.Diagnostics.Add("面 " + faceIndex + " に不正なUVがあります。");
                        return result;
                    }
                    uvs.Add(new Vector2(uv.U, uv.V));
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
                    normals.Add(new Vector3(normal.X, normal.Y, normal.Z));
                }
            }

            List<int> triangles = trianglesByMaterial[materialIndex];
            for (int corner = 1; corner + 1 < face.Length; corner++)
            {
                triangles.Add(firstVertex);
                triangles.Add(firstVertex + corner);
                triangles.Add(firstVertex + corner + 1);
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

    private static bool IsFinite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
