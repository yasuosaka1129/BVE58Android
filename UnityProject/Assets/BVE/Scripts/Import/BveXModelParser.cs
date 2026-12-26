using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;

/// <summary>Clean-room reader for the text DirectX .x mesh subset used by scenery.</summary>
[Serializable]
public sealed class BveXVector3
{
    public float X, Y, Z;
}

[Serializable]
public sealed class BveXVector2
{
    public float U, V;
}

[Serializable]
public sealed class BveXColor
{
    public float Red, Green, Blue, Alpha;
}

[Serializable]
public sealed class BveXMaterial
{
    public string Name;
    public float Red, Green, Blue, Alpha;
    public float Power;
    public float SpecularRed, SpecularGreen, SpecularBlue;
    public float EmissiveRed, EmissiveGreen, EmissiveBlue;
    public string TextureFilename;
    // True only when the decoder (or a conservative legacy-cache fallback)
    // has established the alpha capability of this referenced texture.
    public bool TextureHasTransparency;
    public bool TextureTransparencyKnown;
}

[Serializable]
public sealed class BveXSkinWeights
{
    public string BoneName;
    public List<int> VertexIndices = new List<int>();
    public List<float> Weights = new List<float>();
    // DirectX row-major offset matrix, retained for the skinning stage.
    public float[] Matrix = new float[16];
}

[Serializable]
public sealed class BveXMesh
{
    public string Name;
    public string FramePath;
    public List<BveXVector3> Vertices = new List<BveXVector3>();
    public List<int[]> Faces = new List<int[]>();
    public List<int[]> Triangles = new List<int[]>();
    public List<BveXVector3> Normals = new List<BveXVector3>();
    public List<int[]> FaceNormals = new List<int[]>();
    public List<BveXVector2> TextureCoordinates = new List<BveXVector2>();
    // DirectX MeshVertexColors are indexed by source vertex, not face corner.
    public List<BveXColor> VertexColors = new List<BveXColor>();
    public List<int> FaceMaterialIndices = new List<int>();
    public List<BveXMaterial> Materials = new List<BveXMaterial>();
    public List<BveXSkinWeights> SkinWeights = new List<BveXSkinWeights>();
    public int SkinMaxVertexWeights;
    public int SkinMaxFaceWeights;
    public int SkinBoneCount;
    public bool HasSkinMeshHeader;
}

[Serializable]
public sealed class BveXFrame
{
    public string Name;
    public string ParentName;
    // Row-major local and accumulated transforms from the DirectX Frame tree.
    public float[] LocalTransform = new float[16];
    public float[] WorldTransform = new float[16];
}

[Serializable]
public sealed class BveXAnimationKey
{
    public int Time;
    public float[] Values = new float[0];
}

[Serializable]
public sealed class BveXAnimationTrack
{
    public string FrameName;
    public string BoundFramePath;
    // DirectX key types: 0 rotation, 1 scale, 2 position, 3 matrix.
    public int KeyType;
    public List<BveXAnimationKey> Keys = new List<BveXAnimationKey>();
}

[Serializable]
public sealed class BveXAnimationSet
{
    public string Name;
    public List<BveXAnimationTrack> Tracks = new List<BveXAnimationTrack>();
}

[Serializable]
public sealed class BveXModel
{
    public string Header;
    public int AnimationTicksPerSecond;
    public List<BveXMesh> Meshes = new List<BveXMesh>();
    public List<BveXFrame> Frames = new List<BveXFrame>();
    public List<BveXAnimationSet> AnimationSets = new List<BveXAnimationSet>();
    public List<string> Diagnostics = new List<string>();
    public bool IsValid;
}

/// <summary>
/// Samples retained DirectX AnimationKey tracks. Quaternion tracks use
/// shortest-path spherical interpolation; vector and matrix tracks use
/// component interpolation. This is a CPU sampling stage, not yet a scene
/// playback controller.
/// </summary>
public static class BveXAnimationSampler
{
    public static bool TrySample(BveXAnimationTrack track, double time, out float[] values)
    {
        values = null;
        if (track == null || track.Keys == null || track.Keys.Count == 0 || double.IsNaN(time) || double.IsInfinity(time) || track.KeyType < 0 || track.KeyType > 3) return false;
        int components = track.KeyType == 0 ? 4 : (track.KeyType == 3 ? 16 : 3);
        BveXAnimationKey first = track.Keys[0];
        if (!IsValidKey(first, components)) return false;
        if (time <= first.Time) return CopySample(first, track.KeyType, components, out values);
        BveXAnimationKey last = track.Keys[track.Keys.Count - 1];
        if (!IsValidKey(last, components)) return false;
        if (time >= last.Time) return CopySample(last, track.KeyType, components, out values);
        for (int i = 0; i + 1 < track.Keys.Count; i++)
        {
            BveXAnimationKey a = track.Keys[i], b = track.Keys[i + 1];
            if (!IsValidKey(a, components) || !IsValidKey(b, components) || b.Time <= a.Time) return false;
            if (time > b.Time) continue;
            float amount = (float)((time - a.Time) / (b.Time - a.Time));
            values = new float[components];
            if (track.KeyType == 0) return TrySlerpQuaternion(a.Values, b.Values, amount, values);
            for (int c = 0; c < components; c++) { double value = a.Values[c] + ((double)b.Values[c] - a.Values[c]) * amount; if (double.IsNaN(value) || double.IsInfinity(value) || Math.Abs(value) > float.MaxValue) { values = null; return false; } values[c] = (float)value; }
            return true;
        }
        return CopySample(last, track.KeyType, components, out values);
    }
    private static bool CopySample(BveXAnimationKey key, int keyType, int components, out float[] values)
    {
        values = null;
        if (!IsValidKey(key, components)) return false;
        if (keyType == 0)
        {
            values = new float[4];
            if (!TrySlerpQuaternion(key.Values, key.Values, 0f, values)) { values = null; return false; }
            return true;
        }
        values = (float[])key.Values.Clone();
        return true;
    }
    private static bool IsValidKey(BveXAnimationKey key, int components)
    {
        if (key == null || key.Values == null || key.Values.Length != components) return false;
        for (int i = 0; i < components; i++) if (float.IsNaN(key.Values[i]) || float.IsInfinity(key.Values[i])) return false;
        return true;
    }
    private static bool TrySlerpQuaternion(float[] a, float[] b, float amount, float[] output)
    {
        double ax=a[0], ay=a[1], az=a[2], aw=a[3], bx=b[0], by=b[1], bz=b[2], bw=b[3];
        double la=Math.Sqrt(ax*ax+ay*ay+az*az+aw*aw), lb=Math.Sqrt(bx*bx+by*by+bz*bz+bw*bw);
        if (la < 1e-12 || lb < 1e-12 || double.IsNaN(la) || double.IsNaN(lb) || double.IsInfinity(la) || double.IsInfinity(lb)) return false;
        ax/=la; ay/=la; az/=la; aw/=la; bx/=lb; by/=lb; bz/=lb; bw/=lb;
        double dot=ax*bx+ay*by+az*bz+aw*bw;
        if (dot < 0) { dot=-dot; bx=-bx; by=-by; bz=-bz; bw=-bw; }
        dot=Math.Max(-1.0, Math.Min(1.0, dot));
        double wa, wb;
        if (dot > 0.9995) { wa=1.0-amount; wb=amount; }
        else { double angle=Math.Acos(dot), sinAngle=Math.Sin(angle); if (Math.Abs(sinAngle)<1e-12) return false; wa=Math.Sin((1.0-amount)*angle)/sinAngle; wb=Math.Sin(amount*angle)/sinAngle; }
        double x=wa*ax+wb*bx, y=wa*ay+wb*by, z=wa*az+wb*bz, w=wa*aw+wb*bw, length=Math.Sqrt(x*x+y*y+z*z+w*w);
        if (length < 1e-12 || double.IsNaN(length) || double.IsInfinity(length)) return false;
        output[0]=(float)(x/length); output[1]=(float)(y/length); output[2]=(float)(z/length); output[3]=(float)(w/length); return true;
    }
}
[Serializable]
public sealed class BveXAnimationFramePose
{
    public string FramePath;
    public float[] Rotation;
    public float[] Scale;
    public float[] Position;
    public float[] Matrix;
}

/// <summary>Evaluates all channels in one DirectX AnimationSet at a shared time.</summary>
/// <summary>
/// Builds DirectX row-vector local matrices from sampled animation channels and
/// converts them to Unity's column-vector matrix storage convention.
/// </summary>
public static class BveXAnimationTransformBuilder
{
    public static bool TryBuildDirectXMatrix(
        BveXAnimationFramePose pose, out float[] matrix)
    {
        matrix = null;
        if (pose == null) return false;
        if (pose.Matrix != null)
        {
            if (!IsFiniteMatrix(pose.Matrix)) return false;
            matrix = (float[])pose.Matrix.Clone();
            return true;
        }

        float[] scale = Identity();
        float[] rotation = Identity();
        float[] translation = Identity();
        if (pose.Scale != null)
        {
            if (pose.Scale.Length != 3 ||
                !Finite(pose.Scale[0]) || !Finite(pose.Scale[1]) ||
                !Finite(pose.Scale[2])) return false;
            scale[0] = pose.Scale[0];
            scale[5] = pose.Scale[1];
            scale[10] = pose.Scale[2];
        }
        if (pose.Position != null)
        {
            if (pose.Position.Length != 3 ||
                !Finite(pose.Position[0]) || !Finite(pose.Position[1]) ||
                !Finite(pose.Position[2])) return false;
            translation[12] = pose.Position[0];
            translation[13] = pose.Position[1];
            translation[14] = pose.Position[2];
        }
        if (pose.Rotation != null)
        {
            if (pose.Rotation.Length != 4) return false;
            double x = pose.Rotation[0], y = pose.Rotation[1];
            double z = pose.Rotation[2], w = pose.Rotation[3];
            double length = Math.Sqrt(x*x + y*y + z*z + w*w);
            if (!IsFinite(length) || length < 1e-12) return false;
            x /= length; y /= length; z /= length; w /= length;
            // Transposed quaternion matrix: DirectX row-vector convention.
            rotation[0] = (float)(1 - 2*(y*y + z*z));
            rotation[1] = (float)(2*(x*y + z*w));
            rotation[2] = (float)(2*(x*z - y*w));
            rotation[4] = (float)(2*(x*y - z*w));
            rotation[5] = (float)(1 - 2*(x*x + z*z));
            rotation[6] = (float)(2*(y*z + x*w));
            rotation[8] = (float)(2*(x*z + y*w));
            rotation[9] = (float)(2*(y*z - x*w));
            rotation[10] = (float)(1 - 2*(x*x + y*y));
        }
        matrix = Multiply(Multiply(scale, rotation), translation);
        return IsFiniteMatrix(matrix);
    }

    // Output is row-major storage for the transposed matrix expected by
    // Unity's column-vector convention: M_Unity = transpose(M_DirectX).
    public static bool TryConvertToUnityMatrix(
        float[] directXRowMajor, out float[] unityRowMajor)
    {
        unityRowMajor = null;
        if (!IsFiniteMatrix(directXRowMajor)) return false;
        unityRowMajor = new float[16];
        for (int row = 0; row < 4; row++)
            for (int column = 0; column < 4; column++)
                unityRowMajor[row * 4 + column] =
                    directXRowMajor[column * 4 + row];
        return true;
    }

    /// <summary>
    /// Builds a sampled frame-local matrix while preserving bind-pose channels
    /// that are absent from the AnimationSet. DirectX FrameTransformMatrix
    /// values use row-vector convention and must be affine TRS when only some
    /// channels are animated.
    /// </summary>
    public static bool TryBuildDirectXMatrix(
        BveXAnimationFramePose pose,
        float[] bindLocalTransform,
        out float[] matrix)
    {
        matrix = null;
        if (!IsFiniteMatrix(bindLocalTransform)) return false;
        if (pose == null)
        {
            matrix = (float[])bindLocalTransform.Clone();
            return true;
        }
        if (pose.Matrix != null)
            return TryBuildDirectXMatrix(pose, out matrix);

        float[] bindScale, bindRotation, bindPosition;
        if (!TryDecomposeDirectXMatrix(
            bindLocalTransform, out bindScale, out bindRotation, out bindPosition))
            return false;

        var mergedPose = new BveXAnimationFramePose
        {
            FramePath = pose.FramePath,
            Scale = pose.Scale ?? bindScale,
            Rotation = pose.Rotation ?? bindRotation,
            Position = pose.Position ?? bindPosition
        };
        return TryBuildDirectXMatrix(mergedPose, out matrix);
    }

    /// <summary>
    /// Decomposes an affine DirectX row-vector TRS matrix into scale,
    /// quaternion and translation. Sheared matrices are rejected because
    /// Unity Transform cannot represent shear exactly.
    /// </summary>
    public static bool TryDecomposeDirectXMatrix(
        float[] matrix,
        out float[] scale,
        out float[] rotation,
        out float[] position)
    {
        scale = null;
        rotation = null;
        position = null;
        if (!IsFiniteMatrix(matrix) ||
            Math.Abs(matrix[3]) > 1e-5f ||
            Math.Abs(matrix[7]) > 1e-5f ||
            Math.Abs(matrix[11]) > 1e-5f ||
            Math.Abs(matrix[15] - 1f) > 1e-5f)
            return false;

        double sx = Math.Sqrt((double)matrix[0] * matrix[0] +
            (double)matrix[1] * matrix[1] + (double)matrix[2] * matrix[2]);
        double sy = Math.Sqrt((double)matrix[4] * matrix[4] +
            (double)matrix[5] * matrix[5] + (double)matrix[6] * matrix[6]);
        double sz = Math.Sqrt((double)matrix[8] * matrix[8] +
            (double)matrix[9] * matrix[9] + (double)matrix[10] * matrix[10]);
        if (!IsFinite(sx) || !IsFinite(sy) || !IsFinite(sz) ||
            sx < 1e-10 || sy < 1e-10 || sz < 1e-10)
            return false;

        double r00 = matrix[0] / sx, r01 = matrix[1] / sx, r02 = matrix[2] / sx;
        double r10 = matrix[4] / sy, r11 = matrix[5] / sy, r12 = matrix[6] / sy;
        double r20 = matrix[8] / sz, r21 = matrix[9] / sz, r22 = matrix[10] / sz;
        double dot01 = r00 * r10 + r01 * r11 + r02 * r12;
        double dot02 = r00 * r20 + r01 * r21 + r02 * r22;
        double dot12 = r10 * r20 + r11 * r21 + r12 * r22;
        if (Math.Abs(dot01) > 1e-4 || Math.Abs(dot02) > 1e-4 ||
            Math.Abs(dot12) > 1e-4)
            return false;

        double determinant =
            r00 * (r11 * r22 - r12 * r21) -
            r01 * (r10 * r22 - r12 * r20) +
            r02 * (r10 * r21 - r11 * r20);
        if (!IsFinite(determinant) || Math.Abs(Math.Abs(determinant) - 1.0) > 1e-4)
            return false;
        if (determinant < 0.0)
        {
            sx = -sx;
            r00 = -r00; r01 = -r01; r02 = -r02;
        }

        // Quaternion extraction uses the conventional column-vector rotation
        // matrix, which is the transpose of the DirectX row-vector matrix.
        double c00 = r00, c01 = r10, c02 = r20;
        double c10 = r01, c11 = r11, c12 = r21;
        double c20 = r02, c21 = r12, c22 = r22;
        double x, y, z, w;
        double trace = c00 + c11 + c22;
        if (trace > 0.0)
        {
            double s = Math.Sqrt(trace + 1.0) * 2.0;
            if (s < 1e-12) return false;
            w = 0.25 * s;
            x = (c21 - c12) / s;
            y = (c02 - c20) / s;
            z = (c10 - c01) / s;
        }
        else if (c00 > c11 && c00 > c22)
        {
            double s = Math.Sqrt(Math.Max(0.0, 1.0 + c00 - c11 - c22)) * 2.0;
            if (s < 1e-12) return false;
            w = (c21 - c12) / s;
            x = 0.25 * s;
            y = (c01 + c10) / s;
            z = (c02 + c20) / s;
        }
        else if (c11 > c22)
        {
            double s = Math.Sqrt(Math.Max(0.0, 1.0 + c11 - c00 - c22)) * 2.0;
            if (s < 1e-12) return false;
            w = (c02 - c20) / s;
            x = (c01 + c10) / s;
            y = 0.25 * s;
            z = (c12 + c21) / s;
        }
        else
        {
            double s = Math.Sqrt(Math.Max(0.0, 1.0 + c22 - c00 - c11)) * 2.0;
            if (s < 1e-12) return false;
            w = (c10 - c01) / s;
            x = (c02 + c20) / s;
            y = (c12 + c21) / s;
            z = 0.25 * s;
        }
        double qLength = Math.Sqrt(x*x + y*y + z*z + w*w);
        if (!IsFinite(qLength) || qLength < 1e-12) return false;
        scale = new[] { (float)sx, (float)sy, (float)sz };
        rotation = new[] { (float)(x/qLength), (float)(y/qLength),
            (float)(z/qLength), (float)(w/qLength) };
        position = new[] { matrix[12], matrix[13], matrix[14] };
        return true;
    }

    private static float[] Identity()
    {
        return new[] { 1f,0f,0f,0f, 0f,1f,0f,0f,
            0f,0f,1f,0f, 0f,0f,0f,1f };
    }

    private static float[] Multiply(float[] a, float[] b)
    {
        var result = new float[16];
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 4; c++)
                for (int k = 0; k < 4; k++)
                    result[r*4+c] += a[r*4+k] * b[k*4+c];
        return result;
    }

    private static bool Finite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static bool IsFiniteMatrix(float[] values)
    {
        if (values == null || values.Length != 16) return false;
        for (int i = 0; i < values.Length; i++)
            if (!Finite(values[i])) return false;
        return true;
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }
}

public static class BveXAnimationPoseSampler
{
    public static bool TrySample(BveXAnimationSet set, double time, out List<BveXAnimationFramePose> poses, out string diagnostic)
    {
        poses = new List<BveXAnimationFramePose>();
        diagnostic = string.Empty;
        if (set == null || set.Tracks == null || set.Tracks.Count == 0 || double.IsNaN(time) || double.IsInfinity(time))
        { diagnostic = "AnimationSet またはサンプル時刻が不正です。"; return false; }
        var byFrame = new Dictionary<string, BveXAnimationFramePose>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < set.Tracks.Count; i++)
        {
            BveXAnimationTrack track = set.Tracks[i];
            if (track == null || string.IsNullOrEmpty(track.BoundFramePath))
            { diagnostic = "AnimationSet のFrame参照が解決されていません。"; poses.Clear(); return false; }
            BveXAnimationFramePose pose;
            if (!byFrame.TryGetValue(track.BoundFramePath, out pose))
            { pose = new BveXAnimationFramePose { FramePath = track.BoundFramePath }; byFrame.Add(track.BoundFramePath, pose); }
            float[] values;
            if (!BveXAnimationSampler.TrySample(track, time, out values))
            { diagnostic = "Frame '" + track.BoundFramePath + "' のAnimationKeyを評価できません。"; poses.Clear(); return false; }
            switch (track.KeyType)
            {
                case 0: if (pose.Rotation != null || pose.Matrix != null) { diagnostic = "Frame '" + track.BoundFramePath + "' の回転キーが重複または行列キーと競合しています。"; poses.Clear(); return false; } pose.Rotation = values; break;
                case 1: if (pose.Scale != null || pose.Matrix != null) { diagnostic = "Frame '" + track.BoundFramePath + "' の拡大縮小キーが重複または行列キーと競合しています。"; poses.Clear(); return false; } pose.Scale = values; break;
                case 2: if (pose.Position != null || pose.Matrix != null) { diagnostic = "Frame '" + track.BoundFramePath + "' の位置キーが重複または行列キーと競合しています。"; poses.Clear(); return false; } pose.Position = values; break;
                case 3: if (pose.Matrix != null || pose.Rotation != null || pose.Scale != null || pose.Position != null) { diagnostic = "Frame '" + track.BoundFramePath + "' の行列キーが他の変換キーと競合しています。"; poses.Clear(); return false; } pose.Matrix = values; break;
                default: diagnostic = "未対応のAnimationKey種別です。"; poses.Clear(); return false;
            }
        }
        foreach (KeyValuePair<string, BveXAnimationFramePose> pair in byFrame) poses.Add(pair.Value);
        return true;
    }
}
[Serializable]
public sealed class BveXAnimationFrameTransform
{
    public string FramePath;
    public string ParentFramePath;
    public float[] LocalTransform;
    public float[] WorldTransform;
    // Deltas are relative to the parser's bind-pose baked geometry. The local
    // delta is suitable for identity Frame nodes in the current Unity importer.
    public float[] WorldDeltaTransform;
    public float[] LocalDeltaTransform;
}

/// <summary>
/// Evaluates a complete animation pose through the DirectX Frame hierarchy.
/// Unanimated frames retain their bind transforms; partial S/R/T tracks keep
/// the corresponding unanimated bind-pose channels.
/// </summary>
public static class BveXAnimationHierarchySampler
{
    public static bool TrySample(
        BveXModel model,
        BveXAnimationSet animationSet,
        double time,
        out List<BveXAnimationFrameTransform> transforms,
        out string diagnostic)
    {
        transforms = new List<BveXAnimationFrameTransform>();
        diagnostic = string.Empty;
        if (model == null || model.Frames == null || model.Frames.Count == 0)
        {
            diagnostic = "XモデルにFrame階層がありません。";
            return false;
        }

        List<BveXAnimationFramePose> poses;
        if (!BveXAnimationPoseSampler.TrySample(
            animationSet, time, out poses, out diagnostic))
            return false;

        var posesByPath = new Dictionary<string, BveXAnimationFramePose>(
            StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < poses.Count; i++)
        {
            BveXAnimationFramePose pose = poses[i];
            if (pose == null || string.IsNullOrEmpty(pose.FramePath) ||
                posesByPath.ContainsKey(pose.FramePath))
            {
                diagnostic = "AnimationSetに空または重複したFrameパスがあります。";
                return false;
            }
            posesByPath.Add(pose.FramePath, pose);
        }

        var byPath = new Dictionary<string, BveXAnimationFrameTransform>(
            StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < model.Frames.Count; i++)
        {
            BveXFrame frame = model.Frames[i];
            if (frame == null || string.IsNullOrEmpty(frame.Name))
            {
                diagnostic = "Frame階層に名前のないFrameがあります。";
                transforms.Clear();
                return false;
            }
            string framePath = string.IsNullOrEmpty(frame.ParentName)
                ? frame.Name : frame.ParentName + "/" + frame.Name;
            if (byPath.ContainsKey(framePath))
            {
                diagnostic = "Frameパスが重複しています: " + framePath;
                transforms.Clear();
                return false;
            }

            BveXAnimationFramePose pose;
            posesByPath.TryGetValue(framePath, out pose);
            float[] local;
            if (!BveXAnimationTransformBuilder.TryBuildDirectXMatrix(
                pose, frame.LocalTransform, out local))
            {
                diagnostic = "Frame '" + framePath +
                    "' のbind poseまたはAnimationKey変換を合成できません。";
                transforms.Clear();
                return false;
            }

            BveXAnimationFrameTransform parent = null;
            if (!string.IsNullOrEmpty(frame.ParentName) &&
                !byPath.TryGetValue(frame.ParentName, out parent))
            {
                diagnostic = "Frame '" + framePath +
                    "' の親Frameが先行して定義されていません: " +
                    frame.ParentName;
                transforms.Clear();
                return false;
            }

            float[] parentWorld = parent == null ? null : parent.WorldTransform;
            float[] world = parentWorld == null
                ? (float[])local.Clone()
                : MultiplyDirectXMatrices(local, parentWorld);
            if (!IsFiniteMatrix(world))
            {
                diagnostic = "Frame '" + framePath +
                    "' のworld transformが有限範囲を超えました。";
                transforms.Clear();
                return false;
            }

            float[] bindWorldInverse;
            if (!TryInvertDirectXAffine(frame.WorldTransform, out bindWorldInverse))
            {
                diagnostic = "Frame '" + framePath +
                    "' のbind world transformが特異行列です。";
                transforms.Clear();
                return false;
            }
            // The existing importer bakes bind-world transforms into Mesh
            // vertices. Convert the sampled pose to a delta so identity Frame
            // GameObjects can move those already-baked vertices without
            // applying the original static transform a second time.
            float[] worldDelta = MultiplyDirectXMatrices(
                bindWorldInverse, world);
            float[] localDelta = worldDelta;
            if (parent != null)
            {
                float[] parentDeltaInverse;
                if (!TryInvertDirectXAffine(
                    parent.WorldDeltaTransform, out parentDeltaInverse))
                {
                    diagnostic = "Frame '" + framePath +
                        "' の親Frameアニメーション変換が特異行列です。";
                    transforms.Clear();
                    return false;
                }
                // DirectX uses row vectors: child-local is applied
                // before the parent delta (L * P = W), so L = W * P^-1.
                localDelta = MultiplyDirectXMatrices(
                    worldDelta, parentDeltaInverse);
            }
            if (!IsFiniteMatrix(worldDelta) || !IsFiniteMatrix(localDelta))
            {
                diagnostic = "Frame '" + framePath +
                    "' のアニメーション差分行列が有限範囲を超えました。";
                transforms.Clear();
                return false;
            }

            var sampled = new BveXAnimationFrameTransform
            {
                FramePath = framePath,
                ParentFramePath = frame.ParentName ?? string.Empty,
                LocalTransform = local,
                WorldTransform = world,
                WorldDeltaTransform = worldDelta,
                LocalDeltaTransform = localDelta
            };
            transforms.Add(sampled);
            byPath.Add(framePath, sampled);
        }

        foreach (KeyValuePair<string, BveXAnimationFramePose> pair in posesByPath)
        {
            if (!byPath.ContainsKey(pair.Key))
            {
                diagnostic = "AnimationSetが参照するFrameがモデル階層にありません: " +
                    pair.Key;
                transforms.Clear();
                return false;
            }
        }
        return true;
    }

    private static bool TryInvertDirectXAffine(
        float[] matrix, out float[] inverse)
    {
        inverse = null;
        if (!IsFiniteMatrix(matrix) ||
            Math.Abs(matrix[3]) > 1e-5f ||
            Math.Abs(matrix[7]) > 1e-5f ||
            Math.Abs(matrix[11]) > 1e-5f ||
            Math.Abs(matrix[15] - 1f) > 1e-5f)
            return false;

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
        if (double.IsNaN(determinant) || double.IsInfinity(determinant) ||
            Math.Abs(determinant) < 1e-12)
            return false;
        double reciprocal = 1.0 / determinant;
        var result = IdentityMatrix();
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
        if (!IsFiniteMatrix(result)) return false;
        inverse = result;
        return true;
    }

    private static float[] IdentityMatrix()
    {
        return new[] { 1f,0f,0f,0f, 0f,1f,0f,0f,
            0f,0f,1f,0f, 0f,0f,0f,1f };
    }

    private static float[] MultiplyDirectXMatrices(float[] left, float[] right)
    {
        var result = new float[16];
        for (int row = 0; row < 4; row++)
            for (int column = 0; column < 4; column++)
            {
                double value = 0.0;
                for (int k = 0; k < 4; k++)
                    value += (double)left[row * 4 + k] *
                        right[k * 4 + column];
                result[row * 4 + column] = (float)value;
            }
        return result;
    }

    private static bool IsFiniteMatrix(float[] values)
    {
        if (values == null || values.Length != 16) return false;
        for (int i = 0; i < values.Length; i++)
            if (float.IsNaN(values[i]) || float.IsInfinity(values[i]))
                return false;
        return true;
    }
}

public static class BveXModelParser
{
    private const int MaxTokens = 2000000;
    private const int MaxVertices = 1000000;
    private const int MaxFaces = 1000000;
    private const int MaxFaceVertices = 4096;

    private sealed class Token
    {
        public string Value;
        public int Line;
    }

    /// <summary>
    /// Parses text, uncompressed binary and MSZip-compressed DirectX .x files.
    /// Compressed blocks are bounded to 32 KiB and retain the previous-block
    /// 32 KiB history required by the MSZIP DEFLATE stream.
    /// </summary>
    public static BveXModel Parse(byte[] data)
    {
        if (data == null || data.Length == 0)
        {
            var empty = new BveXModel();
            empty.Diagnostics.Add("Xモデルファイルが空です。");
            return empty;
        }
        if (data.Length < 16)
        {
            var shortHeader = new BveXModel();
            shortHeader.Diagnostics.Add("DirectX .x ヘッダーが16バイト未満です。");
            return shortHeader;
        }

        string header = System.Text.Encoding.ASCII.GetString(data, 0, 16);
        if (!header.StartsWith("xof ", StringComparison.OrdinalIgnoreCase))
        {
            var invalid = new BveXModel();
            invalid.Diagnostics.Add("DirectX .x ヘッダーがありません。");
            return invalid;
        }
        if (header.IndexOf("txt", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            string text;
            try
            {
                text = BveTextEncodingDecoder.DecodeAuto(data, "windows-31j");
            }
            catch (Exception ex)
            {
                var decodeError = new BveXModel();
                decodeError.Diagnostics.Add("テキスト .x の文字コードを変換できません: " + ex.Message);
                return decodeError;
            }
            return Parse(text);
        }
        if (header.IndexOf("tzip", StringComparison.OrdinalIgnoreCase) >= 0 ||
            header.IndexOf("bzip", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            byte[] expanded;
            string compressionDiagnostic;
            if (!TryDecompressMsZip(data, header, out expanded,
                out compressionDiagnostic))
            {
                var compressedError = new BveXModel();
                compressedError.Header = header.Trim();
                compressedError.Diagnostics.Add(compressionDiagnostic);
                return compressedError;
            }
            return Parse(expanded);
        }
        if (header.IndexOf("bin", StringComparison.OrdinalIgnoreCase) < 0)
        {
            var unsupported = new BveXModel();
            unsupported.Diagnostics.Add("未対応のDirectX .x形式です: " + header.Trim());
            return unsupported;
        }

        bool doublePrecision;
        string floatWidth = header.Substring(12, 4);
        if (floatWidth == "0032") doublePrecision = false;
        else if (floatWidth == "0064") doublePrecision = true;
        else
        {
            var widthError = new BveXModel();
            widthError.Diagnostics.Add("バイナリ .x の浮動小数点幅が0032/0064ではありません。");
            return widthError;
        }

        string decoded;
        string diagnostic;
        if (!TryDecodeBinaryTokens(data, 16, doublePrecision,
            out decoded, out diagnostic))
        {
            var binaryError = new BveXModel();
            binaryError.Header = header.Trim();
            binaryError.Diagnostics.Add(diagnostic);
            return binaryError;
        }
        return Parse("xof 0303txt " + floatWidth + "\n" + decoded);
    }

    private const int MaximumCompressedXBytes = 256 * 1024 * 1024;
    private const int MsZipBlockBytes = 32768;

    private static bool TryDecompressMsZip(
        byte[] data, string header, out byte[] expanded, out string diagnostic)
    {
        expanded = null;
        diagnostic = string.Empty;
        if (data.Length < 20)
        {
            diagnostic = "圧縮 .x のMSZIPサイズヘッダーがありません。";
            return false;
        }

        int position = 16;
        uint declaredSize = ReadUInt32(data, ref position);
        if (declaredSize < 16 || declaredSize > MaximumCompressedXBytes)
        {
            diagnostic = "圧縮 .x の展開後サイズが許容範囲外です。";
            return false;
        }

        int expectedBodyBytes = (int)declaredSize - 16;
        using (var output = new MemoryStream(expectedBodyBytes))
        {
            byte[] history = new byte[0];
            int blockCount = 0;
            while (position < data.Length)
            {
                blockCount++;
                if (blockCount > 1000000)
                {
                    diagnostic = "MSZIPブロック数が上限を超えています。";
                    return false;
                }
                if (data.Length - position < 4)
                {
                    diagnostic = "MSZIPブロックヘッダーが途中で切れています。";
                    return false;
                }

                int uncompressedSize = ReadUInt16(data, ref position);
                int compressedSize = ReadUInt16(data, ref position);
                if (uncompressedSize <= 0 || uncompressedSize > MsZipBlockBytes ||
                    compressedSize < 3 || compressedSize > data.Length - position)
                {
                    diagnostic = "MSZIPブロックの圧縮サイズまたは展開サイズが不正です。";
                    return false;
                }
                if (data[position] != (byte)'C' || data[position + 1] != (byte)'K')
                {
                    diagnostic = "MSZIPブロックのCKシグネチャがありません。";
                    return false;
                }

                byte[] block;
                string blockDiagnostic;
                if (!TryInflateMsZipBlock(data, position + 2,
                    compressedSize - 2, history, uncompressedSize,
                    out block, out blockDiagnostic))
                {
                    diagnostic = "MSZIPブロックの展開に失敗しました: " + blockDiagnostic;
                    return false;
                }
                position += compressedSize;

                if (output.Length + block.Length > expectedBodyBytes)
                {
                    diagnostic = "MSZIPの展開データが宣言サイズを超えています。";
                    return false;
                }
                output.Write(block, 0, block.Length);

                int keep = Math.Min(MsZipBlockBytes, history.Length + block.Length);
                byte[] nextHistory = new byte[keep];
                if (keep > block.Length)
                {
                    int historyCount = keep - block.Length;
                    Buffer.BlockCopy(history, history.Length - historyCount,
                        nextHistory, 0, historyCount);
                    Buffer.BlockCopy(block, 0, nextHistory, historyCount, block.Length);
                }
                else
                {
                    Buffer.BlockCopy(block, block.Length - keep, nextHistory, 0, keep);
                }
                history = nextHistory;
            }

            if (output.Length != expectedBodyBytes)
            {
                diagnostic = "MSZIPの展開サイズがヘッダーの宣言と一致しません。";
                return false;
            }

            expanded = new byte[(int)declaredSize];
            Buffer.BlockCopy(data, 0, expanded, 0, 16);
            byte[] plainFormat = System.Text.Encoding.ASCII.GetBytes(
                header.IndexOf("tzip", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "txt " : "bin ");
            Buffer.BlockCopy(plainFormat, 0, expanded, 8, 4);
            Buffer.BlockCopy(output.ToArray(), 0, expanded, 16, expectedBodyBytes);
            return true;
        }
    }

    private static bool TryInflateMsZipBlock(
        byte[] data, int offset, int compressedLength,
        byte[] history, int expectedLength,
        out byte[] block, out string diagnostic)
    {
        block = null;
        diagnostic = string.Empty;
        try
        {
            using (var raw = new MemoryStream())
            {
                if (history != null && history.Length > 0)
                {
                    // MSZIP uses the preceding 32 KiB as the DEFLATE dictionary.
                    // A non-final stored block seeds that history for runtimes
                    // whose DeflateStream API does not expose preset dictionaries.
                    raw.WriteByte(0x00);
                    ushort length = (ushort)history.Length;
                    ushort inverseLength = (ushort)~length;
                    raw.WriteByte((byte)length);
                    raw.WriteByte((byte)(length >> 8));
                    raw.WriteByte((byte)inverseLength);
                    raw.WriteByte((byte)(inverseLength >> 8));
                    raw.Write(history, 0, history.Length);
                }
                raw.Write(data, offset, compressedLength);
                raw.Position = 0;

                using (var inflater = new DeflateStream(
                    raw, CompressionMode.Decompress, true))
                using (var decoded = new MemoryStream(history == null
                    ? expectedLength : history.Length + expectedLength))
                {
                    byte[] buffer = new byte[8192];
                    int read;
                    int maximumOutput = (history == null ? 0 : history.Length) +
                        expectedLength;
                    while ((read = inflater.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (decoded.Length + read > maximumOutput)
                        {
                            diagnostic = "展開ブロックが宣言サイズを超えています。";
                            return false;
                        }
                        decoded.Write(buffer, 0, read);
                    }

                    byte[] all = decoded.ToArray();
                    int prefixLength = history == null ? 0 : history.Length;
                    if (all.Length != prefixLength + expectedLength)
                    {
                        diagnostic = "展開ブロックのサイズが一致しません。";
                        return false;
                    }
                    if (prefixLength > 0)
                    {
                        for (int i = 0; i < prefixLength; i++)
                        {
                            if (all[i] != history[i])
                            {
                                diagnostic = "MSZIP辞書の復元に失敗しました。";
                                return false;
                            }
                        }
                    }
                    block = new byte[expectedLength];
                    Buffer.BlockCopy(all, prefixLength, block, 0, expectedLength);
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            diagnostic = ex.Message;
            return false;
        }
    }

    private static uint ReadUInt32(byte[] data, ref int position)
    {
        uint value = (uint)(data[position] |
            (data[position + 1] << 8) |
            (data[position + 2] << 16) |
            (data[position + 3] << 24));
        position += 4;
        return value;
    }

    private static bool TryDecodeBinaryTokens(
        byte[] data, int offset, bool doublePrecision,
        out string text, out string diagnostic)
    {
        text = string.Empty;
        diagnostic = string.Empty;
        var output = new System.Text.StringBuilder();
        int position = offset;
        int tokenCount = 0;
        const int maximumTokens = 2000000;
        const int maximumListValues = 2000000;
        const int maximumStringBytes = 1024 * 1024;

        while (position < data.Length)
        {
            if (position + 2 > data.Length)
            {
                diagnostic = "バイナリ .x のトークンIDが途中で切れています。";
                return false;
            }
            ushort token = ReadUInt16(data, ref position);
            tokenCount++;
            if (tokenCount > maximumTokens)
            {
                diagnostic = "バイナリ .x のトークン数が上限を超えています。";
                return false;
            }

            switch (token)
            {
                case 1: // NAME
                case 2: // STRING
                {
                    uint length;
                    if (!TryReadUInt32(data, ref position, out length) ||
                        length > maximumStringBytes || length > data.Length - position)
                    {
                        diagnostic = "バイナリ .x の文字列長が不正です。";
                        return false;
                    }
                    byte[] stringBytes = new byte[(int)length];
                    Buffer.BlockCopy(data, position, stringBytes, 0, (int)length);
                    position += (int)length;
                    string value;
                    try
                    {
                        // Binary .x strings are commonly UTF-8, but legacy
                        // DirectX exporters may store Windows-31J names. Prefer
                        // strict UTF-8 and fall back only for invalid sequences.
                        value = new System.Text.UTF8Encoding(false, true)
                            .GetString(stringBytes).TrimEnd('\0');
                    }
                    catch (System.Text.DecoderFallbackException)
                    {
                        try
                        {
                            value = BveTextEncodingDecoder.Decode(
                                stringBytes, "windows-31j").TrimEnd('\0');
                        }
                        catch (Exception ex)
                        {
                            diagnostic = "バイナリ .x の文字列をUTF-8/Windows-31Jとして変換できません: " +
                                ex.Message;
                            return false;
                        }
                    }
                    if (value.IndexOf('"') >= 0 || value.IndexOf('\n') >= 0 ||
                        value.IndexOf('\r') >= 0)
                    {
                        diagnostic = "バイナリ .x の名前または文字列に未対応の引用符・改行があります。";
                        return false;
                    }
                    if (token == 2) output.Append('"').Append(value).Append('"');
                    else output.Append(value);
                    output.Append(' ');
                    break;
                }
                case 3: // INTEGER
                {
                    int value;
                    if (!TryReadInt32(data, ref position, out value))
                    {
                        diagnostic = "バイナリ .x の整数値が途中で切れています。";
                        return false;
                    }
                    output.Append(value.ToString(CultureInfo.InvariantCulture)).Append(' ');
                    break;
                }
                case 5: // GUID
                {
                    if (position + 16 > data.Length)
                    {
                        diagnostic = "バイナリ .x のGUIDが途中で切れています。";
                        return false;
                    }
                    byte[] guidBytes = new byte[16];
                    Buffer.BlockCopy(data, position, guidBytes, 0, 16);
                    position += 16;
                    output.Append(new Guid(guidBytes).ToString("D")).Append(' ');
                    break;
                }
                case 6: // INTEGER_LIST
                {
                    uint count;
                    if (!TryReadUInt32(data, ref position, out count) ||
                        count > maximumListValues || count > (data.Length - position) / 4)
                    {
                        diagnostic = "バイナリ .x の整数配列長が不正です。";
                        return false;
                    }
                    for (uint i = 0; i < count; i++)
                    {
                        int value;
                        if (!TryReadInt32(data, ref position, out value))
                        {
                            diagnostic = "バイナリ .x の整数配列が途中で切れています。";
                            return false;
                        }
                        output.Append(value.ToString(CultureInfo.InvariantCulture)).Append(' ');
                    }
                    break;
                }
                case 7: // FLOAT_LIST
                {
                    uint count;
                    int width = doublePrecision ? 8 : 4;
                    if (!TryReadUInt32(data, ref position, out count) ||
                        count > maximumListValues ||
                        count > (uint)((data.Length - position) / width))
                    {
                        diagnostic = "バイナリ .x の浮動小数点配列長が不正です。";
                        return false;
                    }
                    for (uint i = 0; i < count; i++)
                    {
                        double value;
                        if (doublePrecision)
                        {
                            if (position + 8 > data.Length)
                            {
                                diagnostic = "バイナリ .x の倍精度配列が途中で切れています。";
                                return false;
                            }
                            value = BitConverter.ToDouble(data, position);
                            position += 8;
                        }
                        else
                        {
                            if (position + 4 > data.Length)
                            {
                                diagnostic = "バイナリ .x の単精度配列が途中で切れています。";
                                return false;
                            }
                            value = BitConverter.ToSingle(data, position);
                            position += 4;
                        }
                        if (double.IsNaN(value) || double.IsInfinity(value))
                        {
                            diagnostic = "バイナリ .x に有限でない座標値があります。";
                            return false;
                        }
                        output.Append(value.ToString("R", CultureInfo.InvariantCulture)).Append(' ');
                    }
                    break;
                }
                case 10: output.Append("{ "); break;
                case 11: output.Append("} "); break;
                case 12: output.Append("( "); break;
                case 13: output.Append(") "); break;
                case 14: output.Append("[ "); break;
                case 15: output.Append("] "); break;
                case 16: output.Append("< "); break;
                case 17: output.Append("> "); break;
                case 18: output.Append(". "); break;
                case 19: output.Append(", "); break;
                case 20: output.Append("; "); break;
                case 31: output.Append("template "); break;
                case 40: output.Append("WORD "); break;
                case 41: output.Append("DWORD "); break;
                case 42: output.Append("FLOAT "); break;
                case 43: output.Append("DOUBLE "); break;
                case 44: output.Append("CHAR "); break;
                case 45: output.Append("UCHAR "); break;
                case 46: output.Append("SWORD "); break;
                case 47: output.Append("SDWORD "); break;
                case 48: output.Append("VOID "); break;
                case 49: output.Append("LPSTR "); break;
                case 50: output.Append("UNICODE "); break;
                case 51: output.Append("CSTRING "); break;
                case 52: output.Append("array "); break;
                default:
                    diagnostic = "未対応のバイナリ .x トークンIDです: " + token;
                    return false;
            }
        }

        text = output.ToString();
        return true;
    }

    private static ushort ReadUInt16(byte[] data, ref int position)
    {
        ushort value = (ushort)(data[position] | (data[position + 1] << 8));
        position += 2;
        return value;
    }

    private static bool TryReadUInt32(byte[] data, ref int position, out uint value)
    {
        value = 0;
        if (position + 4 > data.Length) return false;
        value = (uint)(data[position] |
            (data[position + 1] << 8) |
            (data[position + 2] << 16) |
            (data[position + 3] << 24));
        position += 4;
        return true;
    }

    private static bool TryReadInt32(byte[] data, ref int position, out int value)
    {
        uint raw;
        if (!TryReadUInt32(data, ref position, out raw))
        {
            value = 0;
            return false;
        }
        value = unchecked((int)raw);
        return true;
    }

    public static BveXModel Parse(string text)
    {
        var model = new BveXModel();
        if (string.IsNullOrEmpty(text))
        {
            model.Diagnostics.Add("Xモデルファイルが空です。");
            return model;
        }

        string trimmed = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (!trimmed.StartsWith("xof ", StringComparison.OrdinalIgnoreCase))
        {
            model.Diagnostics.Add("DirectX .x ヘッダーがありません。");
            return model;
        }

        int headerEnd = trimmed.IndexOfAny(new[] { '\r', '\n' });
        model.Header = headerEnd < 0 ? trimmed : trimmed.Substring(0, headerEnd).Trim();
        if (model.Header.IndexOf("txt", StringComparison.OrdinalIgnoreCase) < 0)
        {
            model.Diagnostics.Add("バイナリまたは圧縮形式の .x は未対応です。テキスト形式のみ読み込めます。");
            return model;
        }

        List<Token> tokens;
        string tokenError;
        if (!TryTokenize(trimmed, out tokens, out tokenError))
        {
            model.Diagnostics.Add(tokenError);
            return model;
        }

        Dictionary<string, BveXMaterial> namedMaterials =
            CollectNamedMaterials(tokens);

        // DirectX .x scenery commonly stores meshes below nested Frame
        // objects. FrameTransformMatrix is inherited through the hierarchy;
        // dropping it places otherwise valid platform/building meshes at the
        // model origin. Parse only actual frame children and top-level meshes,
        // skipping template declarations and unrelated animation payloads.
        float[] identity = CreateIdentityMatrix();
        for (int i = 0; i < tokens.Count;)
        {
            if (Is(tokens[i], "template"))
            {
                int templateOpen = FindNext(tokens, i + 1, "{");
                if (templateOpen < 0)
                {
                    model.Diagnostics.Add(At(tokens, i, "template 宣言の開始括弧がありません。"));
                    return model;
                }
                int afterTemplate = SkipBlock(tokens, templateOpen);
                if (afterTemplate < 0)
                {
                    model.Diagnostics.Add(At(tokens, templateOpen, "template 宣言が閉じていません。"));
                    return model;
                }
                i = afterTemplate;
                continue;
            }

            if (Is(tokens[i], "Material"))
            {
                // Root-level shared material declarations are also part of
                // the file grammar. Consume them as a complete block so a
                // texture filename such as "Mesh" or "Frame" cannot be
                // mistaken for a top-level geometry object.
                int next = i;
                BveXMaterial ignoredMaterial;
                string diagnostic;
                if (!ParseMaterial(tokens, ref next,
                    out ignoredMaterial, out diagnostic))
                {
                    model.Diagnostics.Add(diagnostic);
                    return model;
                }
                i = next;
                continue;
            }

            if (Is(tokens[i], "AnimTicksPerSecond"))
            {
                int next;
                int ticksPerSecond;
                string diagnostic = string.Empty;
                if (model.AnimationTicksPerSecond != 0 ||
                    !TryParseAnimTicksPerSecond(tokens, i,
                        out ticksPerSecond, out next, out diagnostic))
                {
                    model.Diagnostics.Add(string.IsNullOrEmpty(diagnostic)
                        ? At(tokens, i, "AnimTicksPerSecond が重複しています。")
                        : diagnostic);
                    return model;
                }
                model.AnimationTicksPerSecond = ticksPerSecond;
                i = next;
                continue;
            }

            if (Is(tokens[i], "AnimationSet"))
            {
                BveXAnimationSet animationSet;
                int next;
                string diagnostic;
                if (!TryParseAnimationSet(tokens, i, out animationSet,
                    out next, out diagnostic))
                {
                    model.Diagnostics.Add(diagnostic);
                    return model;
                }
                model.AnimationSets.Add(animationSet);
                i = next;
                continue;
            }

            if (Is(tokens[i], "Frame"))
            {
                int next;
                string diagnostic;
                if (!ParseFrame(tokens, i, identity, string.Empty, model, namedMaterials,
                    out next, out diagnostic))
                {
                    model.Diagnostics.Add(diagnostic);
                    return model;
                }
                i = next;
                continue;
            }

            if (Is(tokens[i], "Mesh"))
            {
                BveXMesh mesh;
                int next;
                string diagnostic;
                if (!TryParseMesh(tokens, i, namedMaterials,
                    out mesh, out next, out diagnostic) ||
                    !TryApplyFrameTransform(mesh, identity, out diagnostic))
                {
                    model.Diagnostics.Add(diagnostic);
                    return model;
                }
                model.Meshes.Add(mesh);
                i = next;
                continue;
            }

            // Unrecognized top-level tokens may be binary-decoder header
            // fields (for example the 0032 float-width marker) immediately
            // before a Mesh block. Advance one token rather than guessing that
            // two arbitrary tokens followed by '{' form an object to skip.
            i++;
        }

        // Resolve animation references only after all Frames have been read;
        // AnimationSet blocks are permitted before or after the Frame tree.
        for (int setIndex = 0; setIndex < model.AnimationSets.Count; setIndex++)
        {
            BveXAnimationSet set = model.AnimationSets[setIndex];
            for (int trackIndex = 0; trackIndex < set.Tracks.Count; trackIndex++)
            {
                BveXAnimationTrack track = set.Tracks[trackIndex];
                BveXFrame match = null;
                int matchCount = 0;
                bool hasExplicitFramePath =
                    !string.IsNullOrEmpty(track.FrameName) &&
                    track.FrameName.IndexOf('/') >= 0;
                for (int frameIndex = 0; frameIndex < model.Frames.Count; frameIndex++)
                {
                    BveXFrame candidate = model.Frames[frameIndex];
                    string candidatePath = FindFramePath(model.Frames, candidate);
                    bool matches = hasExplicitFramePath
                        ? string.Equals(candidatePath, track.FrameName,
                            StringComparison.OrdinalIgnoreCase)
                        : string.Equals(candidate.Name, track.FrameName,
                            StringComparison.OrdinalIgnoreCase);
                    if (matches)
                    {
                        match = candidate;
                        matchCount++;
                    }
                }
                if (matchCount == 1)
                    track.BoundFramePath = match.Name == null
                        ? string.Empty : FindFramePath(model.Frames, match);
                else
                    model.Diagnostics.Add("AnimationSet '" + set.Name +
                        "' のFrame参照 '" + track.FrameName +
                        (matchCount == 0 ? "' が見つかりません。" : "' が複数あり一意に解決できません。"));
            }
        }

        if (model.Meshes.Count == 0)
            model.Diagnostics.Add("対応する Mesh ブロックが見つかりません。");
        model.IsValid = model.Meshes.Count > 0 && model.Diagnostics.Count == 0;
        return model;
    }

    private static string FindFramePath(List<BveXFrame> frames, BveXFrame target)
    {
        // ParentName stores the parent path, so the full path is stable even
        // when a model contains nested frames with the same local name.
        return string.IsNullOrEmpty(target.ParentName)
            ? target.Name : target.ParentName + "/" + target.Name;
    }

    private static bool TryParseAnimationSet(
        List<Token> tokens, int start, out BveXAnimationSet set,
        out int next, out string diagnostic)
    {
        set = new BveXAnimationSet();
        next = start + 1;
        diagnostic = string.Empty;
        int open;
        if (!TryFindObjectBlock(tokens, start, out open))
        {
            diagnostic = At(tokens, start, "AnimationSet の開始括弧がありません。");
            return false;
        }
        set.Name = open > start + 1 ? tokens[start + 1].Value : string.Empty;
        next = SkipBlock(tokens, open);
        if (next < 0)
        {
            diagnostic = At(tokens, open, "AnimationSet の括弧が閉じていません。");
            return false;
        }
        int close = next - 1;
        for (int i = open + 1; i < close;)
        {
            if (!Is(tokens[i], "Animation")) { i++; continue; }
            int animationOpen;
            if (!TryFindObjectBlock(tokens, i, out animationOpen))
            {
                diagnostic = At(tokens, i, "Animation の開始括弧がありません。");
                return false;
            }
            int animationAfter = SkipBlock(tokens, animationOpen);
            if (animationAfter < 0 || animationAfter > close)
            {
                diagnostic = At(tokens, animationOpen, "Animation の括弧が閉じていません。");
                return false;
            }
            var track = new BveXAnimationTrack();
            bool hasFrameReference = false;
            for (int j = animationOpen + 1; j < animationAfter - 1;)
            {
                if (Is(tokens[j], "AnimationKey"))
                {
                    int keyOpen;
                    if (!TryFindObjectBlock(tokens, j, out keyOpen))
                    {
                        diagnostic = At(tokens, j, "AnimationKey の開始括弧がありません。");
                        return false;
                    }
                    int keyAfter = SkipBlock(tokens, keyOpen);
                    if (keyAfter < 0 || keyAfter > animationAfter - 1 ||
                        !TryParseAnimationKey(tokens, keyOpen, keyAfter - 1,
                            track, out diagnostic))
                    {
                        if (string.IsNullOrEmpty(diagnostic))
                            diagnostic = At(tokens, keyOpen, "AnimationKey の範囲が不正です。");
                        return false;
                    }
                    j = keyAfter;
                }
                else if (Is(tokens[j], "{"))
                {
                    int referenceAfter = SkipBlock(tokens, j);
                    if (referenceAfter < 0 || referenceAfter > animationAfter - 1 ||
                        j + 1 >= referenceAfter - 1)
                    {
                        diagnostic = At(tokens, j, "Animation のFrame参照が不正です。");
                        return false;
                    }
                    if (!hasFrameReference)
                    {
                        track.FrameName = tokens[j + 1].Value;
                        hasFrameReference = true;
                    }
                    j = referenceAfter;
                }
                else
                {
                    int childOpen;
                    if (TryFindObjectBlock(tokens, j, out childOpen))
                    {
                        int childAfter = SkipBlock(tokens, childOpen);
                        if (childAfter < 0 || childAfter > animationAfter - 1)
                        {
                            diagnostic = At(tokens, childOpen, "Animation 内の子ブロックが不正です。");
                            return false;
                        }
                        j = childAfter;
                    }
                    else j++;
                }
            }
            if (!hasFrameReference || track.Keys.Count == 0)
            {
                diagnostic = At(tokens, i,
                    "Animation にFrame参照または有効なAnimationKeyがありません。");
                return false;
            }
            set.Tracks.Add(track);
            i = animationAfter;
        }
        if (set.Tracks.Count == 0)
        {
            diagnostic = At(tokens, start, "AnimationSet に有効なAnimationがありません。");
            return false;
        }
        return true;
    }

    private static bool TryParseAnimTicksPerSecond(
        List<Token> tokens, int start,
        out int ticksPerSecond, out int next, out string diagnostic)
    {
        ticksPerSecond = 0;
        next = start + 1;
        diagnostic = string.Empty;
        int open;
        if (!TryFindObjectBlock(tokens, start, out open))
        {
            diagnostic = At(tokens, start,
                "AnimTicksPerSecond の開始括弧がありません。");
            return false;
        }
        int after = SkipBlock(tokens, open);
        if (after < 0)
        {
            diagnostic = At(tokens, open,
                "AnimTicksPerSecond の括弧が閉じていません。");
            return false;
        }
        int p = open + 1;
        if (!ReadInteger(tokens, ref p, out ticksPerSecond) ||
            ticksPerSecond < 1 || ticksPerSecond > 1000000 ||
            p != after - 1)
        {
            diagnostic = At(tokens, p,
                "AnimTicksPerSecond は1～1000000の整数を1個指定してください。");
            return false;
        }
        next = after;
        return true;
    }

    private static bool TryParseAnimationKey(
        List<Token> tokens, int open, int close,
        BveXAnimationTrack track, out string diagnostic)
    {
        diagnostic = string.Empty;
        int p = open + 1;
        int keyType;
        int keyCount;
        if (!ReadInteger(tokens, ref p, out keyType) || keyType < 0 || keyType > 3 ||
            !ReadCount(tokens, ref p, 100000, out keyCount) || keyCount == 0)
        {
            diagnostic = At(tokens, open,
                "AnimationKey の種類またはキー数が不正です。");
            return false;
        }
        if (track.Keys.Count > 0 && track.KeyType != keyType)
        {
            diagnostic = At(tokens, open,
                "同じAnimationに異なる種類のAnimationKeyが混在しています。");
            return false;
        }
        track.KeyType = keyType;
        int expectedValues = keyType == 0 ? 4 :
            (keyType == 3 ? 16 : 3);
        int previousTime = -1;
        for (int keyIndex = 0; keyIndex < keyCount; keyIndex++)
        {
            int time;
            int valueCount;
            if (!ReadInteger(tokens, ref p, out time) || time < 0 ||
                time <= previousTime ||
                !ReadCount(tokens, ref p, 16, out valueCount) ||
                valueCount != expectedValues || p + valueCount > close)
            {
                diagnostic = At(tokens, p,
                    "AnimationKey の時刻または値の個数が不正です。");
                return false;
            }
            var values = new float[valueCount];
            for (int valueIndex = 0; valueIndex < valueCount; valueIndex++)
            {
                if (!ReadFloat(tokens, ref p, out values[valueIndex]))
                {
                    diagnostic = At(tokens, p,
                        "AnimationKey に不正な数値があります。");
                    return false;
                }
            }
            track.Keys.Add(new BveXAnimationKey { Time = time, Values = values });
            previousTime = time;
        }
        return true;
    }

    private static bool ParseFrame(
        List<Token> tokens,
        int start,
        float[] parentTransform,
        string parentFramePath,
        BveXModel model,
        Dictionary<string, BveXMaterial> namedMaterials,
        out int next,
        out string diagnostic)
    {
        next = start + 1;
        diagnostic = string.Empty;
        int frameOpen;
        if (!TryFindObjectBlock(tokens, start, out frameOpen))
        {
            diagnostic = At(tokens, start, "Frame の開始括弧がありません。");
            return false;
        }

        int afterFrame = SkipBlock(tokens, frameOpen);
        if (afterFrame < 0)
        {
            diagnostic = At(tokens, frameOpen, "Frame の括弧が閉じていません。");
            return false;
        }
        int frameClose = afterFrame - 1;

        // Find a transform that belongs directly to this Frame. Child Frame
        // blocks are skipped here so their matrices are not accidentally
        // applied to their parent or sibling meshes.
        float[] localTransform = CreateIdentityMatrix();
        bool hasLocalTransform = false;
        for (int i = frameOpen + 1; i < frameClose;)
        {
            if (Is(tokens[i], "FrameTransformMatrix"))
            {
                if (hasLocalTransform)
                {
                    diagnostic = At(tokens, i,
                        "Frame に FrameTransformMatrix が複数あります。");
                    return false;
                }
                int matrixOpen;
                int matrixAfter;
                float[] matrix;
                if (!TryParseFrameTransformMatrix(
                    tokens, i, out matrixOpen, out matrixAfter,
                    out matrix, out diagnostic))
                    return false;
                localTransform = matrix;
                hasLocalTransform = true;
                i = matrixAfter;
                continue;
            }

            int childOpen;
            if (TryFindObjectBlock(tokens, i, out childOpen))
            {
                int childAfter = SkipBlock(tokens, childOpen);
                if (childAfter < 0 || childAfter > frameClose)
                {
                    diagnostic = At(tokens, childOpen,
                        "Frame 内オブジェクトの括弧が閉じていません。");
                    return false;
                }
                i = childAfter;
            }
            else
            {
                i++;
            }
        }

        float[] effectiveTransform = MultiplyMatrices(
            localTransform, parentTransform);
        string frameName = start + 1 < frameOpen &&
            !string.IsNullOrEmpty(tokens[start + 1].Value)
            ? tokens[start + 1].Value : "Frame_" + model.Frames.Count;
        string framePath = string.IsNullOrEmpty(parentFramePath)
            ? frameName : parentFramePath + "/" + frameName;
        model.Frames.Add(new BveXFrame
        {
            Name = frameName,
            ParentName = parentFramePath,
            LocalTransform = (float[])localTransform.Clone(),
            WorldTransform = (float[])effectiveTransform.Clone()
        });

        // Process direct Frame and Mesh children in source order. Unknown
        // object blocks (for example animation data) are kept out of the
        // static scenery mesh list.
        for (int i = frameOpen + 1; i < frameClose;)
        {
            if (Is(tokens[i], "FrameTransformMatrix"))
            {
                int matrixOpen;
                int matrixAfter;
                float[] ignoredMatrix;
                if (!TryParseFrameTransformMatrix(
                    tokens, i, out matrixOpen, out matrixAfter,
                    out ignoredMatrix, out diagnostic))
                    return false;
                i = matrixAfter;
            }
            else if (Is(tokens[i], "Frame"))
            {
                int childNext;
                if (!ParseFrame(tokens, i, effectiveTransform, framePath,
                    model, namedMaterials, out childNext, out diagnostic))
                    return false;
                i = childNext;
            }
            else if (Is(tokens[i], "Mesh"))
            {
                BveXMesh mesh;
                int meshNext;
                if (!TryParseMesh(tokens, i, namedMaterials,
                    out mesh, out meshNext, out diagnostic))
                    return false;
                if (!TryApplyFrameTransform(mesh, effectiveTransform, out diagnostic))
                    return false;
                mesh.FramePath = framePath;
                model.Meshes.Add(mesh);
                i = meshNext;
            }
            else
            {
                int ignoredOpen;
                if (TryFindObjectBlock(tokens, i, out ignoredOpen))
                {
                    int ignoredAfter = SkipBlock(tokens, ignoredOpen);
                    if (ignoredAfter < 0 || ignoredAfter > frameClose)
                    {
                        diagnostic = At(tokens, ignoredOpen,
                            "Frame 内の未対応オブジェクトを読み飛ばせません。");
                        return false;
                    }
                    i = ignoredAfter;
                }
                else
                {
                    i++;
                }
            }
        }

        next = afterFrame;
        return true;
    }

    private static bool TryParseFrameTransformMatrix(
        List<Token> tokens,
        int start,
        out int open,
        out int next,
        out float[] matrix,
        out string diagnostic)
    {
        open = -1;
        next = start + 1;
        matrix = null;
        diagnostic = string.Empty;
        if (!TryFindObjectBlock(tokens, start, out open))
        {
            diagnostic = At(tokens, start,
                "FrameTransformMatrix の開始括弧がありません。");
            return false;
        }

        int after = SkipBlock(tokens, open);
        if (after < 0)
        {
            diagnostic = At(tokens, open,
                "FrameTransformMatrix の括弧が閉じていません。");
            return false;
        }

        int p = open + 1;
        var values = new float[16];
        for (int i = 0; i < values.Length; i++)
        {
            if (!ReadFloat(tokens, ref p, out values[i]))
            {
                diagnostic = At(tokens, p,
                    "FrameTransformMatrix は有限な数値を16個必要とします。");
                return false;
            }
        }
        if (p != after - 1 || !Is(tokens[p], "}"))
        {
            diagnostic = At(tokens, p,
                "FrameTransformMatrix の数値は16個である必要があります。");
            return false;
        }
        if (Math.Abs(values[3]) > 1e-6f ||
            Math.Abs(values[7]) > 1e-6f ||
            Math.Abs(values[11]) > 1e-6f ||
            Math.Abs(values[15] - 1f) > 1e-6f)
        {
            diagnostic = At(tokens, start,
                "透視変換を含む FrameTransformMatrix は未対応です。");
            return false;
        }

        matrix = values;
        next = after;
        return true;
    }

    private static bool TryFindObjectBlock(
        List<Token> tokens, int start, out int open)
    {
        open = -1;
        if (tokens == null || start < 0 || start >= tokens.Count)
            return false;
        int candidate = start + 1;
        if (candidate < tokens.Count && !Is(tokens[candidate], "{"))
            candidate++;
        if (candidate >= tokens.Count || !Is(tokens[candidate], "{"))
            return false;
        open = candidate;
        return true;
    }

    private static float[] CreateIdentityMatrix()
    {
        return new float[]
        {
            1f, 0f, 0f, 0f,
            0f, 1f, 0f, 0f,
            0f, 0f, 1f, 0f,
            0f, 0f, 0f, 1f
        };
    }

    // DirectX .x matrices use row-major storage and row-vector transforms.
    // A child-local point is transformed by its own matrix, then by its
    // parent matrix, hence child * parent for the accumulated world matrix.
    private static float[] MultiplyMatrices(float[] left, float[] right)
    {
        var result = new float[16];
        for (int row = 0; row < 4; row++)
        {
            for (int column = 0; column < 4; column++)
            {
                double value = 0.0;
                for (int k = 0; k < 4; k++)
                    value += (double)left[row * 4 + k] *
                        right[k * 4 + column];
                result[row * 4 + column] = (float)value;
            }
        }
        return result;
    }

    private static bool TryApplyFrameTransform(
        BveXMesh mesh, float[] matrix, out string diagnostic)
    {
        diagnostic = string.Empty;
        if (mesh == null || matrix == null || matrix.Length != 16)
        {
            diagnostic = "FrameTransformMatrix の変換対象または行列がありません。";
            return false;
        }

        double a00 = matrix[0], a01 = matrix[1], a02 = matrix[2];
        double a10 = matrix[4], a11 = matrix[5], a12 = matrix[6];
        double a20 = matrix[8], a21 = matrix[9], a22 = matrix[10];
        double determinant =
            a00 * (a11 * a22 - a12 * a21) -
            a01 * (a10 * a22 - a12 * a20) +
            a02 * (a10 * a21 - a11 * a20);
        if (!IsFinite(determinant) || Math.Abs(determinant) < 1e-12)
        {
            diagnostic = "FrameTransformMatrix の回転・拡大縮小行列が特異です。";
            return false;
        }

        // Normals use the inverse-transpose matrix so non-uniform frame scale
        // does not skew lighting. For row-vector coordinates this is
        // equivalent to multiplying the normal by inverse(matrix)^T.
        double inverseDeterminant = 1.0 / determinant;
        if (determinant < 0.0 && mesh.Faces != null)
        {
            // A mirrored frame reverses triangle winding. Reverse each face
            // (keeping its first corner stable) and its parallel normal-index
            // list so Unity back-face culling and the explicit normals agree.
            for (int faceIndex = 0; faceIndex < mesh.Faces.Count; faceIndex++)
            {
                int[] face = mesh.Faces[faceIndex];
                if (face == null || face.Length < 3) continue;
                Array.Reverse(face, 1, face.Length - 1);
                if (mesh.FaceNormals != null &&
                    faceIndex < mesh.FaceNormals.Count)
                {
                    int[] normalFace = mesh.FaceNormals[faceIndex];
                    if (normalFace != null && normalFace.Length == face.Length)
                        Array.Reverse(normalFace, 1, normalFace.Length - 1);
                }
            }

            // Keep the public triangulation cache synchronized with the faces.
            mesh.Triangles.Clear();
            for (int faceIndex = 0; faceIndex < mesh.Faces.Count; faceIndex++)
            {
                int[] face = mesh.Faces[faceIndex];
                if (face == null || face.Length < 3) continue;
                for (int corner = 1; corner + 1 < face.Length; corner++)
                    mesh.Triangles.Add(new[] { face[0], face[corner], face[corner + 1] });
            }
        }

        double inv00 = (a11 * a22 - a12 * a21) * inverseDeterminant;
        double inv01 = (a02 * a21 - a01 * a22) * inverseDeterminant;
        double inv02 = (a01 * a12 - a02 * a11) * inverseDeterminant;
        double inv10 = (a12 * a20 - a10 * a22) * inverseDeterminant;
        double inv11 = (a00 * a22 - a02 * a20) * inverseDeterminant;
        double inv12 = (a02 * a10 - a00 * a12) * inverseDeterminant;
        double inv20 = (a10 * a21 - a11 * a20) * inverseDeterminant;
        double inv21 = (a01 * a20 - a00 * a21) * inverseDeterminant;
        double inv22 = (a00 * a11 - a01 * a10) * inverseDeterminant;

        if (mesh.Vertices != null)
        {
            for (int i = 0; i < mesh.Vertices.Count; i++)
            {
                BveXVector3 vertex = mesh.Vertices[i];
                double x = vertex.X * matrix[0] + vertex.Y * matrix[4] +
                    vertex.Z * matrix[8] + matrix[12];
                double y = vertex.X * matrix[1] + vertex.Y * matrix[5] +
                    vertex.Z * matrix[9] + matrix[13];
                double z = vertex.X * matrix[2] + vertex.Y * matrix[6] +
                    vertex.Z * matrix[10] + matrix[14];
                if (!IsFinite(x) || !IsFinite(y) || !IsFinite(z) ||
                    Math.Abs(x) > float.MaxValue ||
                    Math.Abs(y) > float.MaxValue ||
                    Math.Abs(z) > float.MaxValue)
                {
                    diagnostic = "FrameTransformMatrix 適用後の頂点が数値範囲外です。";
                    return false;
                }
                vertex.X = (float)x;
                vertex.Y = (float)y;
                vertex.Z = (float)z;
            }
        }

        if (mesh.Normals != null)
        {
            for (int i = 0; i < mesh.Normals.Count; i++)
            {
                BveXVector3 normal = mesh.Normals[i];
                double x = normal.X * inv00 + normal.Y * inv01 + normal.Z * inv02;
                double y = normal.X * inv10 + normal.Y * inv11 + normal.Z * inv12;
                double z = normal.X * inv20 + normal.Y * inv21 + normal.Z * inv22;
                double length = Math.Sqrt(x * x + y * y + z * z);
                if (!IsFinite(length) || length < 1e-12)
                {
                    diagnostic = "FrameTransformMatrix 適用後の法線が不正です。";
                    return false;
                }
                normal.X = (float)(x / length);
                normal.Y = (float)(y / length);
                normal.Z = (float)(z / length);
            }
        }

        return true;
    }

    private static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    private static bool TryParseMesh(
        List<Token> t, int start,
        Dictionary<string, BveXMaterial> namedMaterials,
        out BveXMesh mesh, out int next, out string diagnostic)
    {
        mesh = new BveXMesh();
        next = start + 1;
        diagnostic = string.Empty;
        int p = start + 1;
        if (p < t.Count && !Is(t[p], "{")) mesh.Name = t[p++].Value;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, start, "Mesh の開始括弧がありません。");
            return false;
        }

        int vertexCount;
        if (!ReadCount(t, ref p, MaxVertices, out vertexCount))
        {
            diagnostic = At(t, p, "Mesh の頂点数が不正です。");
            return false;
        }

        for (int i = 0; i < vertexCount; i++)
        {
            float x, y, z;
            if (!ReadFloat(t, ref p, out x) || !ReadFloat(t, ref p, out y) ||
                !ReadFloat(t, ref p, out z))
            {
                diagnostic = At(t, p, "Mesh の頂点座標が不足または不正です。");
                return false;
            }
            mesh.Vertices.Add(new BveXVector3 { X = x, Y = y, Z = z });
        }

        int faceCount;
        if (!ReadCount(t, ref p, MaxFaces, out faceCount))
        {
            diagnostic = At(t, p, "Mesh の面数が不正です。");
            return false;
        }

        for (int i = 0; i < faceCount; i++)
        {
            int count;
            if (!ReadCount(t, ref p, MaxFaceVertices, out count) || count < 3)
            {
                diagnostic = At(t, p, "Mesh の面頂点数が不正です。");
                return false;
            }
            var face = new int[count];
            for (int j = 0; j < count; j++)
            {
                int index;
                if (!ReadInteger(t, ref p, out index) ||
                    index < 0 || index >= mesh.Vertices.Count)
                {
                    diagnostic = At(t, p, "Mesh の頂点インデックスが範囲外です。");
                    return false;
                }
                face[j] = index;
            }
            mesh.Faces.Add(face);
            for (int j = 1; j + 1 < count; j++)
                mesh.Triangles.Add(new[] { face[0], face[j], face[j + 1] });
        }

        bool closed = false;
        while (p < t.Count)
        {
            SkipSeparators(t, ref p);
            if (Consume(t, ref p, "}"))
            {
                closed = true;
                break;
            }
            if (Is(t[p], "MeshNormals"))
            {
                if (!ParseNormals(t, ref p, mesh, out diagnostic)) return false;
            }
            else if (Is(t[p], "MeshTextureCoords"))
            {
                if (!ParseTextureCoordinates(t, ref p, mesh, out diagnostic)) return false;
            }
            else if (Is(t[p], "MeshVertexColors"))
            {
                if (!ParseVertexColors(t, ref p, mesh, out diagnostic)) return false;
            }
            else if (Is(t[p], "MeshMaterialList"))
            {
                if (!ParseMaterialList(
                    t, ref p, mesh, namedMaterials, out diagnostic)) return false;
            }
            else if (Is(t[p], "SkinWeights"))
            {
                if (!ParseSkinWeights(t, ref p, mesh, out diagnostic)) return false;
            }
            else if (Is(t[p], "XSkinMeshHeader"))
            {
                if (!ParseXSkinMeshHeader(t, ref p, mesh, out diagnostic)) return false;
            }
            else
            {
                // Skip a balanced template/object block without interpreting it.
                int open = FindNext(t, p, "{");
                if (open < 0)
                {
                    diagnostic = At(t, p, "Mesh 内の未対応ブロックを読み飛ばせません。");
                    return false;
                }
                p = SkipBlock(t, open);
                if (p < 0)
                {
                    diagnostic = At(t, open, "Mesh 内ブロックの括弧が閉じていません。");
                    return false;
                }
            }
        }

        if (!closed)
        {
            diagnostic = At(t, p, "Mesh ブロックが閉じていません。");
            return false;
        }
        if (mesh.HasSkinMeshHeader &&
            mesh.SkinBoneCount != mesh.SkinWeights.Count)
        {
            diagnostic = At(t, p,
                "XSkinMeshHeader のボーン数と SkinWeights ブロック数が一致しません。");
            return false;
        }
        if (mesh.HasSkinMeshHeader)
        {
            var influencesPerVertex = new int[mesh.Vertices.Count];
            for (int skinIndex = 0; skinIndex < mesh.SkinWeights.Count; skinIndex++)
            {
                BveXSkinWeights skin = mesh.SkinWeights[skinIndex];
                for (int weightIndex = 0; weightIndex < skin.VertexIndices.Count; weightIndex++)
                    influencesPerVertex[skin.VertexIndices[weightIndex]]++;
            }
            for (int vertexIndex = 0; vertexIndex < influencesPerVertex.Length; vertexIndex++)
            {
                if (influencesPerVertex[vertexIndex] > mesh.SkinMaxVertexWeights)
                {
                    diagnostic = At(t, p,
                        "頂点 " + vertexIndex +
                        " のボーン影響数がXSkinMeshHeaderの上限を超えています。");
                    return false;
                }
            }
            for (int faceIndex = 0; faceIndex < mesh.Faces.Count; faceIndex++)
            {
                int[] face = mesh.Faces[faceIndex];
                int faceInfluenceCount = 0;
                for (int corner = 0; corner < face.Length; corner++)
                    faceInfluenceCount += influencesPerVertex[face[corner]];
                if (faceInfluenceCount > mesh.SkinMaxFaceWeights)
                {
                    diagnostic = At(t, p,
                        "面 " + faceIndex +
                        " のボーン影響数がXSkinMeshHeaderの上限を超えています。");
                    return false;
                }
            }
        }
        if (mesh.Normals.Count > 0 && mesh.FaceNormals.Count != mesh.Faces.Count)
        {
            diagnostic = At(t, p, "MeshNormals の面数が Mesh と一致しません。");
            return false;
        }
        if (mesh.FaceNormals.Count > 0)
        {
            for (int i = 0; i < mesh.Faces.Count; i++)
            {
                if (mesh.FaceNormals[i].Length != mesh.Faces[i].Length)
                {
                    diagnostic = At(t, p, "MeshNormals の面頂点数が Mesh と一致しません。");
                    return false;
                }
            }
        }
        if (mesh.TextureCoordinates.Count > 0 &&
            mesh.TextureCoordinates.Count != mesh.Vertices.Count)
        {
            diagnostic = At(t, p, "MeshTextureCoords の数が頂点数と一致しません。");
            return false;
        }
        if (mesh.VertexColors.Count > 0 &&
            mesh.VertexColors.Count != mesh.Vertices.Count)
        {
            diagnostic = At(t, p, "MeshVertexColors の有効色数が頂点数と一致しません。");
            return false;
        }
        next = p;
        return true;
    }

    private static bool ParseXSkinMeshHeader(
        List<Token> t, ref int p, BveXMesh mesh, out string diagnostic)
    {
        diagnostic = string.Empty;
        int start = p++;
        if (p < t.Count && !Is(t[p], "{")) p++;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, start, "XSkinMeshHeader の開始括弧がありません。");
            return false;
        }
        if (mesh.HasSkinMeshHeader)
        {
            diagnostic = At(t, start, "XSkinMeshHeader が重複しています。");
            return false;
        }

        int maxVertexWeights, maxFaceWeights, boneCount;
        if (!ReadCount(t, ref p, 64, out maxVertexWeights) ||
            !ReadCount(t, ref p, 64, out maxFaceWeights) ||
            !ReadCount(t, ref p, MaxVertices, out boneCount) ||
            !Consume(t, ref p, "}"))
        {
            diagnostic = At(t, p, "XSkinMeshHeader の3つの整数値が不正です。");
            return false;
        }
        mesh.SkinMaxVertexWeights = maxVertexWeights;
        mesh.SkinMaxFaceWeights = maxFaceWeights;
        mesh.SkinBoneCount = boneCount;
        mesh.HasSkinMeshHeader = true;
        return true;
    }

    private static bool ParseSkinWeights(
        List<Token> t, ref int p, BveXMesh mesh, out string diagnostic)
    {
        diagnostic = string.Empty;
        int start = p++;
        if (p < t.Count && !Is(t[p], "{")) p++;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, start, "SkinWeights の開始括弧がありません。");
            return false;
        }

        if (p >= t.Count || string.IsNullOrEmpty(t[p].Value))
        {
            diagnostic = At(t, p, "SkinWeights のボーン名がありません。");
            return false;
        }
        var skin = new BveXSkinWeights
        {
            BoneName = t[p++].Value
        };
        int count;
        if (string.IsNullOrEmpty(skin.BoneName) ||
            !ReadCount(t, ref p, MaxVertices, out count) ||
            count > mesh.Vertices.Count)
        {
            diagnostic = At(t, p, "SkinWeights の頂点数またはボーン名が不正です。");
            return false;
        }

        var seen = new HashSet<int>();
        for (int i = 0; i < count; i++)
        {
            int index;
            if (!ReadInteger(t, ref p, out index) ||
                index < 0 || index >= mesh.Vertices.Count || !seen.Add(index))
            {
                diagnostic = At(t, p, "SkinWeights の頂点インデックスが不正または重複しています。");
                return false;
            }
            skin.VertexIndices.Add(index);
        }

        for (int i = 0; i < count; i++)
        {
            float weight;
            if (!ReadFloat(t, ref p, out weight) || weight < 0f || weight > 1f)
            {
                diagnostic = At(t, p, "SkinWeights のウェイト値が0から1の範囲外です。");
                return false;
            }
            skin.Weights.Add(weight);
        }

        for (int i = 0; i < 16; i++)
        {
            if (!ReadFloat(t, ref p, out skin.Matrix[i]))
            {
                diagnostic = At(t, p, "SkinWeights のオフセット行列が不正です。");
                return false;
            }
        }
        if (!Consume(t, ref p, "}"))
        {
            diagnostic = At(t, p, "SkinWeights が閉じていません。");
            return false;
        }
        mesh.SkinWeights.Add(skin);
        return true;
    }

    private static bool ParseNormals(List<Token> t, ref int p,
        BveXMesh mesh, out string diagnostic)
    {
        diagnostic = string.Empty;
        p++;
        if (p < t.Count && !Is(t[p], "{")) p++;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, p, "MeshNormals の開始括弧がありません。");
            return false;
        }
        int count;
        if (!ReadCount(t, ref p, MaxVertices, out count))
        {
            diagnostic = At(t, p, "法線数が不正です。");
            return false;
        }
        for (int i = 0; i < count; i++)
        {
            float x, y, z;
            if (!ReadFloat(t, ref p, out x) || !ReadFloat(t, ref p, out y) ||
                !ReadFloat(t, ref p, out z))
            {
                diagnostic = At(t, p, "法線ベクトルが不正です。");
                return false;
            }
            mesh.Normals.Add(new BveXVector3 { X = x, Y = y, Z = z });
        }
        int faceCount;
        if (!ReadCount(t, ref p, MaxFaces, out faceCount))
        {
            diagnostic = At(t, p, "法線面数が不正です。");
            return false;
        }
        for (int i = 0; i < faceCount; i++)
        {
            int n;
            if (!ReadCount(t, ref p, MaxFaceVertices, out n) || n < 3)
            {
                diagnostic = At(t, p, "法線面の頂点数が不正です。");
                return false;
            }
            var face = new int[n];
            for (int j = 0; j < n; j++)
            {
                int index;
                if (!ReadInteger(t, ref p, out index) || index < 0 || index >= count)
                {
                    diagnostic = At(t, p, "法線インデックスが範囲外です。");
                    return false;
                }
                face[j] = index;
            }
            mesh.FaceNormals.Add(face);
        }
        if (!Consume(t, ref p, "}"))
        {
            diagnostic = At(t, p, "MeshNormals が閉じていません。");
            return false;
        }
        return true;
    }

    private static bool ParseTextureCoordinates(List<Token> t, ref int p,
        BveXMesh mesh, out string diagnostic)
    {
        diagnostic = string.Empty;
        p++;
        if (p < t.Count && !Is(t[p], "{")) p++;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, p, "MeshTextureCoords の開始括弧がありません。");
            return false;
        }
        int count;
        if (!ReadCount(t, ref p, MaxVertices, out count))
        {
            diagnostic = At(t, p, "テクスチャ座標数が不正です。");
            return false;
        }
        for (int i = 0; i < count; i++)
        {
            float u, v;
            if (!ReadFloat(t, ref p, out u) || !ReadFloat(t, ref p, out v))
            {
                diagnostic = At(t, p, "テクスチャ座標が不正です。");
                return false;
            }
            mesh.TextureCoordinates.Add(new BveXVector2 { U = u, V = v });
        }
        if (!Consume(t, ref p, "}"))
        {
            diagnostic = At(t, p, "MeshTextureCoords が閉じていません。");
            return false;
        }
        return true;
    }

    private static bool ParseVertexColors(List<Token> t, ref int p,
        BveXMesh mesh, out string diagnostic)
    {
        diagnostic = string.Empty;
        p++;
        if (p < t.Count && !Is(t[p], "{")) p++;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, p, "MeshVertexColors の開始括弧がありません。");
            return false;
        }
        int count;
        if (!ReadCount(t, ref p, MaxVertices, out count) ||
            count > mesh.Vertices.Count)
        {
            diagnostic = At(t, p, "頂点カラー数が不正です。");
            return false;
        }

        var colors = new BveXColor[mesh.Vertices.Count];
        for (int i = 0; i < colors.Length; i++)
            colors[i] = new BveXColor { Red = 1f, Green = 1f, Blue = 1f, Alpha = 1f };
        var assigned = new bool[mesh.Vertices.Count];
        for (int i = 0; i < count; i++)
        {
            int vertexIndex;
            float red, green, blue, alpha;
            if (!ReadInteger(t, ref p, out vertexIndex) ||
                vertexIndex < 0 || vertexIndex >= mesh.Vertices.Count ||
                assigned[vertexIndex] ||
                !ReadFloat(t, ref p, out red) ||
                !ReadFloat(t, ref p, out green) ||
                !ReadFloat(t, ref p, out blue) ||
                !ReadFloat(t, ref p, out alpha))
            {
                diagnostic = At(t, p, "MeshVertexColors の頂点番号またはRGBA値が不正です。");
                return false;
            }
            colors[vertexIndex] = new BveXColor
            {
                Red = red, Green = green, Blue = blue, Alpha = alpha
            };
            assigned[vertexIndex] = true;
        }
        if (!Consume(t, ref p, "}"))
        {
            diagnostic = At(t, p, "MeshVertexColors が閉じていません。");
            return false;
        }
        // Some exporters write an unused vertex alpha as 0 for every
        // vertex; taken literally the transparent shader would make
        // the whole model invisible. Only the all-zero case is read
        // back as opaque: a partial zero (intentional fade) and a
        // material diffuse alpha of 0 (intentional invisibility)
        // keep their meaning. No model in the Hankyu/Osaka-monorail
        // packs has alpha-0 vertices (0 of 11,193 .x files), so this
        // is purely defensive for other packs.
        bool anyAssigned = false;
        bool allAssignedAlphaZero = true;
        for (int i = 0; i < colors.Length; i++)
        {
            if (!assigned[i]) continue;
            anyAssigned = true;
            if (colors[i].Alpha != 0f) allAssignedAlphaZero = false;
        }
        if (anyAssigned && allAssignedAlphaZero)
            for (int i = 0; i < colors.Length; i++)
                if (assigned[i]) colors[i].Alpha = 1f;
        mesh.VertexColors.AddRange(colors);
        return true;
    }

    private static bool ParseMaterialList(
        List<Token> t, ref int p, BveXMesh mesh,
        Dictionary<string, BveXMaterial> namedMaterials,
        out string diagnostic)
    {
        diagnostic = string.Empty;
        p++;
        if (p < t.Count && !Is(t[p], "{")) p++;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, p, "MeshMaterialList の開始括弧がありません。");
            return false;
        }
        int materialCount, faceCount;
        if (!ReadCount(t, ref p, 65536, out materialCount) ||
            !ReadCount(t, ref p, MaxFaces, out faceCount))
        {
            diagnostic = At(t, p, "材質数または面材質数が不正です。");
            return false;
        }
        for (int i = 0; i < faceCount; i++)
        {
            int index;
            if (!ReadInteger(t, ref p, out index) || index < 0 || index >= materialCount)
            {
                diagnostic = At(t, p, "面材質インデックスが範囲外です。");
                return false;
            }
            mesh.FaceMaterialIndices.Add(index);
        }

        while (mesh.Materials.Count < materialCount)
        {
            SkipSeparators(t, ref p);
            if (p >= t.Count)
            {
                diagnostic = At(t, p, "材質定義が不足しています。");
                return false;
            }

            BveXMaterial material;
            if (Is(t[p], "Material"))
            {
                if (!ParseMaterial(t, ref p, out material, out diagnostic))
                    return false;
            }
            else if (Consume(t, ref p, "{"))
            {
                if (p >= t.Count || Is(t[p], "}") ||
                    Is(t[p], "{") || Is(t[p], ";") || Is(t[p], ","))
                {
                    diagnostic = At(t, p,
                        "共有Material参照の名前がありません。");
                    return false;
                }

                string materialName = t[p++].Value;
                if (!Consume(t, ref p, "}"))
                {
                    diagnostic = At(t, p,
                        "共有Material参照の閉じ括弧がありません。");
                    return false;
                }

                BveXMaterial sharedMaterial;
                if (namedMaterials == null ||
                    !namedMaterials.TryGetValue(materialName, out sharedMaterial))
                {
                    diagnostic = At(t, p,
                        "共有Material参照を解決できません: " + materialName);
                    return false;
                }
                material = CloneMaterial(sharedMaterial);
            }
            else
            {
                diagnostic = At(t, p,
                    "Material定義または共有Material参照が必要です。");
                return false;
            }
            mesh.Materials.Add(material);
        }
        if (!Consume(t, ref p, "}"))
        {
            diagnostic = At(t, p, "MeshMaterialList が閉じていません。");
            return false;
        }
        if (faceCount != mesh.Faces.Count)
        {
            diagnostic = At(t, p, "面材質数が Mesh の面数と一致しません。");
            return false;
        }
        return true;
    }

    private static Dictionary<string, BveXMaterial> CollectNamedMaterials(
        List<Token> tokens)
    {
        var result = new Dictionary<string, BveXMaterial>(
            StringComparer.OrdinalIgnoreCase);
        if (tokens == null) return result;

        // A shared Material may be declared at the root or inside a Frame,
        // while MeshMaterialList can reference it from a later mesh. Scan the
        // token stream once and retain only successful named declarations.
        // Inline MeshMaterialList materials are harmlessly indexed as well.
        for (int i = 0; i < tokens.Count; i++)
        {
            if (!Is(tokens[i], "Material")) continue;
            int cursor = i;
            BveXMaterial material;
            string ignoredDiagnostic;
            if (!ParseMaterial(tokens, ref cursor,
                out material, out ignoredDiagnostic) ||
                material == null || string.IsNullOrWhiteSpace(material.Name))
                continue;

            if (!result.ContainsKey(material.Name))
                result.Add(material.Name, material);
        }
        return result;
    }

    private static BveXMaterial CloneMaterial(BveXMaterial source)
    {
        if (source == null) return new BveXMaterial();
        return new BveXMaterial
        {
            Name = source.Name,
            Red = source.Red,
            Green = source.Green,
            Blue = source.Blue,
            Alpha = source.Alpha,
            Power = source.Power,
            SpecularRed = source.SpecularRed,
            SpecularGreen = source.SpecularGreen,
            SpecularBlue = source.SpecularBlue,
            EmissiveRed = source.EmissiveRed,
            EmissiveGreen = source.EmissiveGreen,
            EmissiveBlue = source.EmissiveBlue,
            TextureFilename = source.TextureFilename,
            TextureHasTransparency = source.TextureHasTransparency,
            TextureTransparencyKnown = source.TextureTransparencyKnown
        };
    }

    private static bool ParseMaterial(List<Token> t, ref int p,
        out BveXMaterial material, out string diagnostic)
    {
        material = new BveXMaterial();
        diagnostic = string.Empty;
        p++;
        if (p < t.Count && !Is(t[p], "{")) material.Name = t[p++].Value;
        if (!Consume(t, ref p, "{"))
        {
            diagnostic = At(t, p, "Material の開始括弧がありません。");
            return false;
        }
        float[] values = new float[11];
        for (int i = 0; i < values.Length; i++)
        {
            if (!ReadFloat(t, ref p, out values[i]))
            {
                diagnostic = At(t, p, "Material の数値定義が不足しています。");
                return false;
            }
        }
        material.Red = values[0]; material.Green = values[1];
        material.Blue = values[2]; material.Alpha = values[3];
        material.Power = values[4];
        material.SpecularRed = values[5]; material.SpecularGreen = values[6];
        material.SpecularBlue = values[7];
        material.EmissiveRed = values[8]; material.EmissiveGreen = values[9];
        material.EmissiveBlue = values[10];

        SkipSeparators(t, ref p);
        if (p < t.Count &&
            (Is(t[p], "TextureFilename") || Is(t[p], "TextureFileName")))
        {
            p++;
            if (p < t.Count && !Is(t[p], "{")) p++;
            if (!Consume(t, ref p, "{") || p >= t.Count)
            {
                diagnostic = At(t, p, "TextureFilename/TextureFileName の定義が不正です。");
                return false;
            }
            material.TextureFilename = t[p++].Value;
            if (!Consume(t, ref p, "}"))
            {
                diagnostic = At(t, p, "TextureFilename/TextureFileName が閉じていません。");
                return false;
            }
        }
        if (!Consume(t, ref p, "}"))
        {
            diagnostic = At(t, p, "Material が閉じていません。");
            return false;
        }
        return true;
    }

    private static bool TryTokenize(string text, out List<Token> tokens, out string diagnostic)
    {
        tokens = new List<Token>();
        diagnostic = string.Empty;
        int line = 1;
        for (int i = 0; i < text.Length;)
        {
            char c = text[i];
            if (c == '\n') { line++; i++; continue; }
            if (char.IsWhiteSpace(c) || c == ';' || c == ',') { i++; continue; }
            if (c == '#')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                i += 2;
                bool closed = false;
                while (i + 1 < text.Length)
                {
                    if (text[i] == '\n') line++;
                    if (text[i] == '*' && text[i + 1] == '/') { i += 2; closed = true; break; }
                    i++;
                }
                if (!closed) { diagnostic = "行 " + line + ": コメントが閉じていません。"; return false; }
                continue;
            }
            if (c == '{' || c == '}')
            {
                tokens.Add(new Token { Value = c.ToString(), Line = line });
                i++;
            }
            else if (c == '"')
            {
                int tokenLine = line;
                i++;
                var value = new System.Text.StringBuilder();
                bool closed = false;
                while (i < text.Length)
                {
                    if (text[i] == '\n') line++;
                    if (text[i] == '"') { i++; closed = true; break; }
                    value.Append(text[i++]);
                }
                if (!closed) { diagnostic = "行 " + tokenLine + ": 文字列が閉じていません。"; return false; }
                tokens.Add(new Token { Value = value.ToString(), Line = tokenLine });
            }
            else
            {
                int tokenLine = line;
                int begin = i;
                while (i < text.Length && !char.IsWhiteSpace(text[i]) &&
                    text[i] != ';' && text[i] != ',' && text[i] != '{' && text[i] != '}' &&
                    text[i] != '"')
                {
                    if (text[i] == '/' && i + 1 < text.Length &&
                        (text[i + 1] == '/' || text[i + 1] == '*')) break;
                    i++;
                }
                if (i == begin) { diagnostic = "行 " + line + ": 不明なトークンです。"; return false; }
                tokens.Add(new Token { Value = text.Substring(begin, i - begin), Line = tokenLine });
            }
            if (tokens.Count > MaxTokens)
            {
                diagnostic = "Xモデルのトークン数が上限を超えています。";
                return false;
            }
        }
        return true;
    }

    private static bool ReadCount(List<Token> t, ref int p, int maximum, out int value)
    {
        value = 0;
        int parsed;
        if (!ReadInteger(t, ref p, out parsed) || parsed < 0 || parsed > maximum) return false;
        value = parsed;
        return true;
    }

    private static bool ReadInteger(List<Token> t, ref int p, out int value)
    {
        value = 0;
        SkipSeparators(t, ref p);
        if (p >= t.Count || !int.TryParse(t[p].Value, NumberStyles.Integer,
            CultureInfo.InvariantCulture, out value)) return false;
        p++;
        return true;
    }

    private static bool ReadFloat(List<Token> t, ref int p, out float value)
    {
        value = 0f;
        SkipSeparators(t, ref p);
        if (p >= t.Count || !float.TryParse(t[p].Value, NumberStyles.Float,
            CultureInfo.InvariantCulture, out value) ||
            float.IsNaN(value) || float.IsInfinity(value)) return false;
        p++;
        return true;
    }

    private static void SkipSeparators(List<Token> t, ref int p)
    {
        // Delimiters are removed by tokenizer; this method documents intentional no-op.
    }

    private static bool Consume(List<Token> t, ref int p, string value)
    {
        if (p >= t.Count || !Is(t[p], value)) return false;
        p++;
        return true;
    }

    private static bool Is(Token token, string value)
    {
        return token != null && string.Equals(token.Value, value,
            StringComparison.OrdinalIgnoreCase);
    }

    private static int FindNext(List<Token> t, int p, string value)
    {
        for (int i = p; i < t.Count; i++) if (Is(t[i], value)) return i;
        return -1;
    }

    private static int SkipBlock(List<Token> t, int open)
    {
        int depth = 0;
        for (int i = open; i < t.Count; i++)
        {
            if (Is(t[i], "{")) depth++;
            else if (Is(t[i], "}"))
            {
                depth--;
                if (depth == 0) return i + 1;
            }
        }
        return -1;
    }

    private static string At(List<Token> t, int index, string message)
    {
        int line = index >= 0 && index < t.Count ? t[index].Line : 0;
        return (line > 0 ? "行 " + line + ": " : string.Empty) + message;
    }
}
