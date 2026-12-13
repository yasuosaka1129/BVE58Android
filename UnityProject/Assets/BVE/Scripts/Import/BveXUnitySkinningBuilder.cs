using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Converts DirectX .x SkinWeights into Unity's four-influence skinning data.
/// The parser has already baked the source Mesh Frame transform into vertex
/// positions, so each bind pose is built in model-root coordinates:
/// inverse(meshFrameWorld) * SkinWeights offset matrix (DirectX row vectors).
/// </summary>
public static class BveXUnitySkinningBuilder
{
    private sealed class Influence
    {
        public int BoneIndex;
        public float Weight;
    }

    private const int MaximumUnityInfluences = 4;
    private const int MaximumExpandedVertices = 2000000;

    public static bool TryBuild(
        BveXModel model,
        BveXMesh source,
        IDictionary<string, Transform> boneFrameTransforms,
        Transform modelRoot,
        out BoneWeight[] vertexWeights,
        out Transform[] bones,
        out Matrix4x4[] bindPoses,
        out string diagnostic)
    {
        vertexWeights = null;
        bones = null;
        bindPoses = null;
        diagnostic = string.Empty;

        if (model == null || !model.IsValid || source == null ||
            source.Vertices == null || source.Vertices.Count == 0 ||
            source.Faces == null || source.Faces.Count == 0 ||
            source.SkinWeights == null || source.SkinWeights.Count == 0 ||
            boneFrameTransforms == null || modelRoot == null)
        {
            diagnostic = ".x スキニングに必要なMesh、SkinWeights、Frame bindingがありません。";
            return false;
        }

        int expandedVertexCount = 0;
        for (int faceIndex = 0; faceIndex < source.Faces.Count; faceIndex++)
        {
            int[] face = source.Faces[faceIndex];
            if (face == null || face.Length < 3)
            {
                diagnostic = "スキニング対象Meshに不正な面があります。";
                return false;
            }
            expandedVertexCount += face.Length;
            if (expandedVertexCount > MaximumExpandedVertices)
            {
                diagnostic = "スキニング展開後の頂点数が上限を超えています。";
                return false;
            }
            for (int corner = 0; corner < face.Length; corner++)
            {
                if (face[corner] < 0 || face[corner] >= source.Vertices.Count)
                {
                    diagnostic = "スキニング対象Meshの頂点番号が範囲外です。";
                    return false;
                }
            }
        }

        float[] meshWorld = IdentityMatrix();
        if (!string.IsNullOrEmpty(source.FramePath))
        {
            BveXFrame meshFrame;
            if (!TryFindFrame(model, source.FramePath, out meshFrame))
            {
                diagnostic = "Meshのbind Frameが見つかりません: " + source.FramePath;
                return false;
            }
            meshWorld = meshFrame.WorldTransform;
        }

        float[] inverseMeshWorld;
        if (!TryInvertAffine(meshWorld, out inverseMeshWorld))
        {
            diagnostic = "Meshのbind Frame行列を逆変換できません。";
            return false;
        }

        var resolvedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var resolvedBones = new Transform[source.SkinWeights.Count + 1];
        var matrices = new Matrix4x4[source.SkinWeights.Count + 1];
        var influences = new List<Influence>[source.Vertices.Count];
        resolvedBones[0] = modelRoot;
        matrices[0] = Matrix4x4.identity;

        for (int skinIndex = 0; skinIndex < source.SkinWeights.Count; skinIndex++)
        {
            BveXSkinWeights skin = source.SkinWeights[skinIndex];
            if (skin == null || string.IsNullOrWhiteSpace(skin.BoneName) ||
                skin.VertexIndices == null || skin.Weights == null ||
                skin.VertexIndices.Count != skin.Weights.Count)
            {
                diagnostic = "SkinWeightsのボーン名、頂点番号、ウェイト数が不正です。";
                return false;
            }

            string framePath;
            BveXFrame boneFrame;
            if (!TryResolveBoneFrame(model, skin.BoneName,
                out framePath, out boneFrame))
            {
                diagnostic = "SkinWeightsのボーンFrameを一意に解決できません: " +
                    skin.BoneName;
                return false;
            }
            if (!resolvedPaths.Add(framePath))
            {
                diagnostic = "SkinWeightsに同じボーンFrameが重複しています: " +
                    framePath;
                return false;
            }

            Transform boneTransform;
            if (!boneFrameTransforms.TryGetValue(framePath, out boneTransform) ||
                boneTransform == null)
            {
                diagnostic = "Unity側のボーンTransformがありません: " + framePath;
                return false;
            }
            resolvedBones[skinIndex + 1] = boneTransform;

            float[] offset = skin.Matrix;
            if (!IsAffine(offset))
            {
                diagnostic = "ボーン '" + skin.BoneName +
                    "' のSkinWeights offset matrixが不正です。";
                return false;
            }

            // Source vertices are already in model-root coordinates. Convert
            // the DirectX mesh-to-bone offset from mesh space to root space.
            float[] bindPoseRow = Multiply(inverseMeshWorld, offset);
            if (!IsAffine(bindPoseRow))
            {
                diagnostic = "ボーン '" + skin.BoneName +
                    "' のbind pose変換が不正です。";
                return false;
            }
            matrices[skinIndex + 1] = ToUnityMatrix(bindPoseRow);

            for (int weightIndex = 0;
                weightIndex < skin.VertexIndices.Count; weightIndex++)
            {
                int vertexIndex = skin.VertexIndices[weightIndex];
                float weight = skin.Weights[weightIndex];
                if (vertexIndex < 0 || vertexIndex >= source.Vertices.Count ||
                    !IsFinite(weight) || weight < 0f || weight > 1f)
                {
                    diagnostic = "SkinWeightsの頂点番号またはウェイトが範囲外です。";
                    return false;
                }
                if (weight <= 0f) continue;
                if (influences[vertexIndex] == null)
                    influences[vertexIndex] = new List<Influence>();
                influences[vertexIndex].Add(new Influence
                {
                    BoneIndex = skinIndex + 1,
                    Weight = weight
                });
                if (influences[vertexIndex].Count > MaximumUnityInfluences)
                {
                    diagnostic = "頂点 " + vertexIndex +
                        " はUnityの4ボーン影響上限を超えています。ウェイトを切り捨てず読み込みを中止しました。";
                    return false;
                }
            }
        }

        var bySourceVertex = new BoneWeight[source.Vertices.Count];
        for (int vertexIndex = 0; vertexIndex < bySourceVertex.Length; vertexIndex++)
        {
            List<Influence> values = influences[vertexIndex];
            if (values == null || values.Count == 0)
            {
                // Unweighted source vertices remain rigid in model-root space.
                bySourceVertex[vertexIndex] = new BoneWeight
                {
                    boneIndex0 = 0,
                    weight0 = 1f
                };
                continue;
            }

            double total = 0.0;
            for (int i = 0; i < values.Count; i++) total += values[i].Weight;
            if (!IsFinite(total) || total <= 1e-8)
            {
                diagnostic = "頂点 " + vertexIndex +
                    " のSkinWeights合計が0または数値範囲外です。";
                return false;
            }

            var value = new BoneWeight();
            for (int i = 0; i < values.Count; i++)
            {
                int boneIndex = values[i].BoneIndex;
                float normalized = (float)(values[i].Weight / total);
                switch (i)
                {
                    case 0: value.boneIndex0 = boneIndex; value.weight0 = normalized; break;
                    case 1: value.boneIndex1 = boneIndex; value.weight1 = normalized; break;
                    case 2: value.boneIndex2 = boneIndex; value.weight2 = normalized; break;
                    case 3: value.boneIndex3 = boneIndex; value.weight3 = normalized; break;
                }
            }
            bySourceVertex[vertexIndex] = value;
        }

        var expandedWeights = new BoneWeight[expandedVertexCount];
        int outputIndex = 0;
        for (int faceIndex = 0; faceIndex < source.Faces.Count; faceIndex++)
        {
            int[] face = source.Faces[faceIndex];
            for (int corner = 0; corner < face.Length; corner++)
                expandedWeights[outputIndex++] = bySourceVertex[face[corner]];
        }

        vertexWeights = expandedWeights;
        bones = resolvedBones;
        bindPoses = matrices;
        return true;
    }

    /// <summary>
    /// Creates a hierarchy of Unity bone Transforms from the source .x Frame
    /// local matrices. Callers own the supplied root and should destroy it if
    /// this method fails.
    /// </summary>
    public static bool TryCreateBoneHierarchy(
        BveXModel model,
        Transform modelRoot,
        out Dictionary<string, Transform> boneFrameTransforms,
        out string diagnostic)
    {
        boneFrameTransforms = new Dictionary<string, Transform>(
            StringComparer.OrdinalIgnoreCase);
        diagnostic = string.Empty;
        if (model == null || model.Frames == null ||
            model.Frames.Count == 0 || modelRoot == null)
        {
            diagnostic = "ボーン階層を生成するFrameまたはモデルルートがありません。";
            return false;
        }

        var created = new List<GameObject>(model.Frames.Count);
        for (int i = 0; i < model.Frames.Count; i++)
        {
            BveXFrame frame = model.Frames[i];
            if (frame == null || string.IsNullOrWhiteSpace(frame.Name))
            {
                diagnostic = "ボーン階層に名前のないFrameがあります。";
                boneFrameTransforms.Clear();
                return false;
            }

            string framePath = string.IsNullOrEmpty(frame.ParentName)
                ? frame.Name : frame.ParentName + "/" + frame.Name;
            if (boneFrameTransforms.ContainsKey(framePath))
            {
                diagnostic = "ボーンFrameパスが重複しています: " + framePath;
                boneFrameTransforms.Clear();
                return false;
            }

            Transform parent = modelRoot;
            if (!string.IsNullOrEmpty(frame.ParentName) &&
                !boneFrameTransforms.TryGetValue(frame.ParentName, out parent))
            {
                diagnostic = "ボーン親Frameが先行して定義されていません: " +
                    frame.ParentName;
                boneFrameTransforms.Clear();
                return false;
            }

            float[] scale, rotation, position;
            if (!BveXAnimationTransformBuilder.TryDecomposeDirectXMatrix(
                frame.LocalTransform, out scale, out rotation, out position))
            {
                diagnostic = "ボーンFrameのbind poseをTRSへ変換できません: " +
                    framePath;
                boneFrameTransforms.Clear();
                return false;
            }

            var bone = new GameObject(frame.Name + " Bone");
            bone.transform.SetParent(parent, false);
            bone.transform.localPosition = new Vector3(
                position[0], position[1], position[2]);
            bone.transform.localRotation = new Quaternion(
                rotation[0], rotation[1], rotation[2], rotation[3]);
            bone.transform.localScale = new Vector3(
                scale[0], scale[1], scale[2]);
            boneFrameTransforms.Add(framePath, bone.transform);
            created.Add(bone);
        }
        return true;
    }

    private static bool TryResolveBoneFrame(
        BveXModel model, string boneName,
        out string framePath, out BveXFrame resolved)
    {
        framePath = null;
        resolved = null;
        if (string.IsNullOrWhiteSpace(boneName) ||
            model == null || model.Frames == null)
            return false;

        string requested = boneName.Trim().Replace('\\', '/');
        if (requested.IndexOf('/') >= 0)
            return TryFindFrame(model, requested, out resolved) &&
                (framePath = requested) != null;

        int matches = 0;
        for (int i = 0; i < model.Frames.Count; i++)
        {
            BveXFrame candidate = model.Frames[i];
            if (candidate == null || !string.Equals(
                candidate.Name, requested, StringComparison.OrdinalIgnoreCase))
                continue;
            matches++;
            resolved = candidate;
            framePath = string.IsNullOrEmpty(candidate.ParentName)
                ? candidate.Name : candidate.ParentName + "/" + candidate.Name;
        }
        if (matches == 1) return true;
        framePath = null;
        resolved = null;
        return false;
    }

    private static bool TryFindFrame(
        BveXModel model, string path, out BveXFrame frame)
    {
        frame = null;
        int matches = 0;
        if (model == null || model.Frames == null) return false;
        for (int i = 0; i < model.Frames.Count; i++)
        {
            BveXFrame candidate = model.Frames[i];
            if (candidate == null || string.IsNullOrEmpty(candidate.Name)) continue;
            string candidatePath = string.IsNullOrEmpty(candidate.ParentName)
                ? candidate.Name : candidate.ParentName + "/" + candidate.Name;
            if (!string.Equals(candidatePath, path,
                StringComparison.OrdinalIgnoreCase)) continue;
            frame = candidate;
            matches++;
        }
        if (matches == 1) return true;
        frame = null;
        return false;
    }

    private static Matrix4x4 ToUnityMatrix(float[] directXRowMatrix)
    {
        Matrix4x4 result = new Matrix4x4();
        result.m00 = directXRowMatrix[0];
        result.m01 = directXRowMatrix[4];
        result.m02 = directXRowMatrix[8];
        result.m03 = directXRowMatrix[12];
        result.m10 = directXRowMatrix[1];
        result.m11 = directXRowMatrix[5];
        result.m12 = directXRowMatrix[9];
        result.m13 = directXRowMatrix[13];
        result.m20 = directXRowMatrix[2];
        result.m21 = directXRowMatrix[6];
        result.m22 = directXRowMatrix[10];
        result.m23 = directXRowMatrix[14];
        result.m30 = directXRowMatrix[3];
        result.m31 = directXRowMatrix[7];
        result.m32 = directXRowMatrix[11];
        result.m33 = directXRowMatrix[15];
        return result;
    }

    private static float[] Multiply(float[] left, float[] right)
    {
        var result = new float[16];
        for (int row = 0; row < 4; row++)
            for (int column = 0; column < 4; column++)
            {
                double value = 0.0;
                for (int k = 0; k < 4; k++)
                    value += (double)left[row * 4 + k] * right[k * 4 + column];
                result[row * 4 + column] = (float)value;
            }
        return result;
    }

    private static bool TryInvertAffine(float[] matrix, out float[] inverse)
    {
        inverse = null;
        if (!IsAffine(matrix)) return false;
        double a00 = matrix[0], a01 = matrix[1], a02 = matrix[2];
        double a10 = matrix[4], a11 = matrix[5], a12 = matrix[6];
        double a20 = matrix[8], a21 = matrix[9], a22 = matrix[10];
        double c00 = a11 * a22 - a12 * a21;
        double c01 = a02 * a21 - a01 * a22;
        double c02 = a01 * a12 - a02 * a11;
        double c10 = a12 * a20 - a10 * a22;
        double c11 = a00 * a22 - a02 * a20;
        double c12 = a02 * a10 - a00 * a12;
        double c20 = a10 * a21 - a11 * a20;
        double c21 = a01 * a20 - a00 * a21;
        double c22 = a00 * a11 - a01 * a10;
        double determinant = a00 * c00 + a01 * c10 + a02 * c20;
        if (!IsFinite(determinant) || Math.Abs(determinant) < 1e-12)
            return false;

        double reciprocal = 1.0 / determinant;
        float[] result = IdentityMatrix();
        result[0] = (float)(c00 * reciprocal);
        result[1] = (float)(c01 * reciprocal);
        result[2] = (float)(c02 * reciprocal);
        result[4] = (float)(c10 * reciprocal);
        result[5] = (float)(c11 * reciprocal);
        result[6] = (float)(c12 * reciprocal);
        result[8] = (float)(c20 * reciprocal);
        result[9] = (float)(c21 * reciprocal);
        result[10] = (float)(c22 * reciprocal);
        result[12] = -(float)(matrix[12] * result[0] +
            matrix[13] * result[4] + matrix[14] * result[8]);
        result[13] = -(float)(matrix[12] * result[1] +
            matrix[13] * result[5] + matrix[14] * result[9]);
        result[14] = -(float)(matrix[12] * result[2] +
            matrix[13] * result[6] + matrix[14] * result[10]);
        if (!IsAffine(result)) return false;
        inverse = result;
        return true;
    }

    private static bool IsAffine(float[] matrix)
    {
        if (matrix == null || matrix.Length != 16) return false;
        for (int i = 0; i < matrix.Length; i++)
            if (!IsFinite(matrix[i])) return false;
        return Math.Abs(matrix[3]) <= 1e-5f &&
            Math.Abs(matrix[7]) <= 1e-5f &&
            Math.Abs(matrix[11]) <= 1e-5f &&
            Math.Abs(matrix[15] - 1f) <= 1e-5f;
    }

    private static float[] IdentityMatrix()
    {
        return new[]
        {
            1f,0f,0f,0f, 0f,1f,0f,0f,
            0f,0f,1f,0f, 0f,0f,0f,1f
        };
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
