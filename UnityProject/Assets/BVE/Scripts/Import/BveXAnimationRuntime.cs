using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Applies bind-relative animation deltas to identity visual Frame nodes and
/// absolute local transforms to a separate bind-pose skeleton when supplied.
/// The parser bakes bind-pose Frame matrices into mesh vertices, so visual
/// transforms must remain deltas while skinning bones use source local poses.
/// </summary>
[DisallowMultipleComponent]
public sealed class BveXAnimationRuntime : MonoBehaviour
{
    private sealed class PendingTransform
    {
        public Transform Target;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Scale;
        public Transform BoneTarget;
        public Vector3 BonePosition;
        public Quaternion BoneRotation;
        public Vector3 BoneScale;
    }

    private BveXModel model;
    private Dictionary<string, Transform> frameTransforms =
        new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, Transform> boneFrameTransforms =
        new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
    private int playingAnimationSetIndex;
    private int playbackStartTicks;
    private int playbackEndTicks;
    private double playbackTimeTicks;
    private bool loopPlayback;

    public bool IsInitialized { get; private set; }
    public bool IsPlaying { get; private set; }
    public string LastDiagnostic { get; private set; }

    /// <summary>
    /// Resolves a source Frame path to the identity Transform used by this
    /// runtime. Exposes the binding for cab/vehicle systems that need to
    /// coordinate model-specific animation channels.
    /// </summary>
    public bool TryGetFrameTransform(string framePath, out Transform frameTransform)
    {
        frameTransform = null;
        if (!IsInitialized || string.IsNullOrWhiteSpace(framePath))
            return false;

        return frameTransforms.TryGetValue(framePath.Trim(), out frameTransform) &&
            frameTransform != null;
    }

    public bool TryGetBoneTransform(string framePath, out Transform boneTransform)
    {
        boneTransform = null;
        if (!IsInitialized || string.IsNullOrWhiteSpace(framePath))
            return false;

        return boneFrameTransforms.TryGetValue(
            framePath.Trim(), out boneTransform) && boneTransform != null;
    }

    /// <summary>
    /// Connects parsed Frame paths to the corresponding identity GameObjects.
    /// All paths are validated before the runtime becomes available.
    /// </summary>
    public bool Initialize(
        BveXModel source,
        IDictionary<string, Transform> frameBindings,
        out string diagnostic)
    {
        return Initialize(source, frameBindings, null, out diagnostic);
    }

    /// <summary>
    /// Initializes identity visual Frame nodes and an optional separate
    /// bind-pose skeleton. Visual nodes receive bind-relative deltas; bone
    /// nodes receive the sampled absolute local Frame transforms.
    /// </summary>
    public bool Initialize(
        BveXModel source,
        IDictionary<string, Transform> frameBindings,
        IDictionary<string, Transform> boneBindings,
        out string diagnostic)
    {
        diagnostic = string.Empty;
        IsInitialized = false;
        IsPlaying = false;
        LastDiagnostic = string.Empty;
        model = null;
        if (frameTransforms == null)
            frameTransforms = new Dictionary<string, Transform>(
                StringComparer.OrdinalIgnoreCase);
        if (boneFrameTransforms == null)
            boneFrameTransforms = new Dictionary<string, Transform>(
                StringComparer.OrdinalIgnoreCase);
        frameTransforms.Clear();
        boneFrameTransforms.Clear();

        if (source == null || source.Frames == null ||
            source.Frames.Count == 0 || source.AnimationSets == null ||
            source.AnimationSets.Count == 0 || frameBindings == null)
        {
            diagnostic = "アニメーション可能なXモデルまたはFrame bindingがありません。";
            return false;
        }

        var validated = new Dictionary<string, Transform>(
            StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, Transform> pair in frameBindings)
        {
            if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null ||
                validated.ContainsKey(pair.Key))
            {
                diagnostic = "Frame bindingに空のパス、null、または重複があります。";
                return false;
            }
            validated.Add(pair.Key, pair.Value);
        }

        var validatedBones = new Dictionary<string, Transform>(
            StringComparer.OrdinalIgnoreCase);
        if (boneBindings != null)
        {
            foreach (KeyValuePair<string, Transform> pair in boneBindings)
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value == null ||
                    validatedBones.ContainsKey(pair.Key))
                {
                    diagnostic = "ボーンFrame bindingに空のパス、null、または重複があります。";
                    return false;
                }
                validatedBones.Add(pair.Key, pair.Value);
            }
        }

        for (int i = 0; i < source.Frames.Count; i++)
        {
            BveXFrame frame = source.Frames[i];
            if (frame == null || string.IsNullOrEmpty(frame.Name))
            {
                diagnostic = "Frame階層に名前のないFrameがあります。";
                return false;
            }
            string framePath = string.IsNullOrEmpty(frame.ParentName)
                ? frame.Name : frame.ParentName + "/" + frame.Name;
            if (!validated.ContainsKey(framePath))
            {
                diagnostic = "Frame '" + framePath +
                    "' に対応するUnity Transformがありません。";
                return false;
            }
            if (boneBindings != null && !validatedBones.ContainsKey(framePath))
            {
                diagnostic = "Frame '" + framePath +
                    "' に対応するボーンTransformがありません。";
                return false;
            }
        }

        frameTransforms = validated;
        boneFrameTransforms = validatedBones;
        model = source;
        IsInitialized = true;
        return true;
    }

    /// <summary>
    /// Rebinds an instantiated model copy to its own visual Frame and bone
    /// Transforms. The parsed model data is shared, but the scene bindings and
    /// playback state are independent for every placed instance.
    /// </summary>
    public bool RebindFromClone(
        BveXAnimationRuntime sourceRuntime,
        GameObject clonedModelRoot,
        out string diagnostic)
    {
        diagnostic = string.Empty;
        if (sourceRuntime == null || !sourceRuntime.IsInitialized ||
            sourceRuntime.model == null || clonedModelRoot == null)
        {
            diagnostic = "複製元のXアニメーションまたは複製先モデルルートがありません。";
            return false;
        }

        Transform clonedRootTransform = clonedModelRoot.transform;
        Transform[] cloneTransforms =
            clonedModelRoot.GetComponentsInChildren<Transform>(true);
        var cloneTransformsByPath = new Dictionary<string, Transform>(
            StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < cloneTransforms.Length; i++)
        {
            string relativePath;
            if (!TryBuildRelativeTransformPath(
                clonedRootTransform, cloneTransforms[i], out relativePath))
                continue;
            if (cloneTransformsByPath.ContainsKey(relativePath))
            {
                diagnostic = "複製先モデルのTransformパスが重複しています: " +
                    relativePath;
                return false;
            }
            cloneTransformsByPath.Add(relativePath, cloneTransforms[i]);
        }

        var clonedFrames = new Dictionary<string, Transform>(
            StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, Transform> pair in sourceRuntime.frameTransforms)
        {
            string relativePath;
            Transform clonedFrame;
            if (pair.Value == null ||
                !TryBuildRelativeTransformPath(
                    sourceRuntime.transform, pair.Value, out relativePath) ||
                !cloneTransformsByPath.TryGetValue(
                    relativePath, out clonedFrame))
            {
                diagnostic = "複製先にFrame '" + pair.Key +
                    "' の対応Transformがありません。";
                return false;
            }
            clonedFrames.Add(pair.Key, clonedFrame);
        }

        var clonedBones = new Dictionary<string, Transform>(
            StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, Transform> pair
            in sourceRuntime.boneFrameTransforms)
        {
            string relativePath;
            Transform clonedBone;
            if (pair.Value == null ||
                !TryBuildRelativeTransformPath(
                    sourceRuntime.transform, pair.Value, out relativePath) ||
                !cloneTransformsByPath.TryGetValue(
                    relativePath, out clonedBone))
            {
                diagnostic = "複製先にボーンFrame '" + pair.Key +
                    "' の対応Transformがありません。";
                return false;
            }
            clonedBones.Add(pair.Key, clonedBone);
        }

        if (!Initialize(
            sourceRuntime.model, clonedFrames,
            clonedBones.Count > 0 ? clonedBones : null,
            out diagnostic))
            return false;

        // Keep the template's visible pose at the moment of instantiation.
        foreach (KeyValuePair<string, Transform> pair in frameTransforms)
        {
            Transform sourceFrame;
            if (!sourceRuntime.frameTransforms.TryGetValue(
                pair.Key, out sourceFrame) || sourceFrame == null)
                continue;
            pair.Value.localPosition = sourceFrame.localPosition;
            pair.Value.localRotation = sourceFrame.localRotation;
            pair.Value.localScale = sourceFrame.localScale;
        }
        foreach (KeyValuePair<string, Transform> pair in boneFrameTransforms)
        {
            Transform sourceBone;
            if (!sourceRuntime.boneFrameTransforms.TryGetValue(
                pair.Key, out sourceBone) || sourceBone == null)
                continue;
            pair.Value.localPosition = sourceBone.localPosition;
            pair.Value.localRotation = sourceBone.localRotation;
            pair.Value.localScale = sourceBone.localScale;
        }

        playingAnimationSetIndex = sourceRuntime.playingAnimationSetIndex;
        playbackStartTicks = sourceRuntime.playbackStartTicks;
        playbackEndTicks = sourceRuntime.playbackEndTicks;
        playbackTimeTicks = sourceRuntime.playbackTimeTicks;
        loopPlayback = sourceRuntime.loopPlayback;
        IsPlaying = sourceRuntime.IsPlaying;
        LastDiagnostic = sourceRuntime.LastDiagnostic;
        return true;
    }

    private static bool TryBuildRelativeTransformPath(
        Transform root, Transform target, out string relativePath)
    {
        relativePath = string.Empty;
        if (root == null || target == null) return false;
        if (object.ReferenceEquals(root, target)) return true;

        var segments = new List<string>();
        Transform current = target;
        while (current != null && !object.ReferenceEquals(current, root))
        {
            if (string.IsNullOrEmpty(current.name)) return false;
            segments.Add(current.name);
            current = current.parent;
        }
        if (!object.ReferenceEquals(current, root)) return false;

        segments.Reverse();
        relativePath = string.Join("/", segments.ToArray());
        return true;
    }

    /// <summary>
    /// Evaluates an AnimationSet at its source tick value and applies the
    /// resulting frame deltas atomically.
    /// </summary>
    public bool Evaluate(
        int animationSetIndex, double time, out string diagnostic)
    {
        diagnostic = string.Empty;
        if (!IsInitialized || model == null)
        {
            diagnostic = "Xアニメーションランタイムが初期化されていません。";
            return false;
        }
        if (animationSetIndex < 0 ||
            animationSetIndex >= model.AnimationSets.Count)
        {
            diagnostic = "AnimationSet番号が範囲外です。";
            return false;
        }

        List<BveXAnimationFrameTransform> sampled;
        if (!BveXAnimationHierarchySampler.TrySample(
            model, model.AnimationSets[animationSetIndex],
            time, out sampled, out diagnostic))
            return false;

        // Build the complete update first. A matrix containing shear or an
        // unresolved frame must not leave half the hierarchy at a new pose.
        var pending = new List<PendingTransform>(sampled.Count);
        for (int i = 0; i < sampled.Count; i++)
        {
            BveXAnimationFrameTransform frame = sampled[i];
            Transform target;
            if (frame == null || string.IsNullOrEmpty(frame.FramePath) ||
                !frameTransforms.TryGetValue(frame.FramePath, out target) ||
                target == null)
            {
                diagnostic = "アニメーション対象FrameがUnity階層にありません。";
                return false;
            }

            float[] scale, rotation, position;
            if (!BveXAnimationTransformBuilder.TryDecomposeDirectXMatrix(
                frame.LocalDeltaTransform, out scale, out rotation, out position))
            {
                diagnostic = "Frame '" + frame.FramePath +
                    "' の差分変換にshearまたは非対応行列が含まれています。";
                return false;
            }

            var value = new PendingTransform
            {
                Target = target,
                Position = new Vector3(position[0], position[1], position[2]),
                Rotation = new Quaternion(
                    rotation[0], rotation[1], rotation[2], rotation[3]),
                Scale = new Vector3(scale[0], scale[1], scale[2])
            };

            Transform boneTarget;
            if (boneFrameTransforms.TryGetValue(frame.FramePath, out boneTarget))
            {
                float[] boneScale, boneRotation, bonePosition;
                if (!BveXAnimationTransformBuilder.TryDecomposeDirectXMatrix(
                    frame.LocalTransform, out boneScale,
                    out boneRotation, out bonePosition))
                {
                    diagnostic = "ボーンFrame '" + frame.FramePath +
                        "' の絶対bind変換を分解できません。";
                    return false;
                }
                value.BoneTarget = boneTarget;
                value.BonePosition = new Vector3(
                    bonePosition[0], bonePosition[1], bonePosition[2]);
                value.BoneRotation = new Quaternion(
                    boneRotation[0], boneRotation[1],
                    boneRotation[2], boneRotation[3]);
                value.BoneScale = new Vector3(
                    boneScale[0], boneScale[1], boneScale[2]);
            }
            pending.Add(value);
        }

        for (int i = 0; i < pending.Count; i++)
        {
            PendingTransform value = pending[i];
            value.Target.localPosition = value.Position;
            value.Target.localRotation = value.Rotation;
            value.Target.localScale = value.Scale;
            if (value.BoneTarget != null)
            {
                value.BoneTarget.localPosition = value.BonePosition;
                value.BoneTarget.localRotation = value.BoneRotation;
                value.BoneTarget.localScale = value.BoneScale;
            }
        }
        return true;
    }

    public int AnimationSetCount
    {
        get
        {
            return !IsInitialized || model == null ||
                model.AnimationSets == null ? 0 : model.AnimationSets.Count;
        }
    }

    /// <summary>
    /// Resolves an AnimationSet by its source name. Duplicate names are
    /// rejected as ambiguous rather than silently selecting one.
    /// </summary>
    public bool TryGetAnimationSetIndex(
        string animationSetName, out int animationSetIndex)
    {
        animationSetIndex = -1;
        if (!IsInitialized || model == null ||
            string.IsNullOrWhiteSpace(animationSetName) ||
            model.AnimationSets == null)
            return false;

        int matchCount = 0;
        for (int i = 0; i < model.AnimationSets.Count; i++)
        {
            BveXAnimationSet set = model.AnimationSets[i];
            if (set != null && string.Equals(
                set.Name, animationSetName.Trim(),
                StringComparison.OrdinalIgnoreCase))
            {
                animationSetIndex = i;
                matchCount++;
            }
        }
        if (matchCount == 1) return true;
        animationSetIndex = -1;
        return false;
    }

    /// <summary>
    /// Starts playback using the file's AnimTicksPerSecond declaration.
    /// Looping is an explicit caller choice; a missing tick-rate declaration
    /// is not guessed and leaves direct Evaluate calls available.
    /// </summary>
    public bool Play(
        int animationSetIndex, bool loop, out string diagnostic)
    {
        diagnostic = string.Empty;
        if (!IsInitialized || model == null)
        {
            diagnostic = "Xアニメーションランタイムが初期化されていません。";
            return false;
        }
        if (model.AnimationTicksPerSecond <= 0)
        {
            diagnostic = "Xモデルに有効なAnimTicksPerSecondがありません。";
            return false;
        }

        int startTicks, endTicks;
        if (!TryGetRangeTicks(animationSetIndex, out startTicks, out endTicks))
        {
            diagnostic = "AnimationSetのキー時刻範囲を取得できません。";
            return false;
        }

        playingAnimationSetIndex = animationSetIndex;
        playbackStartTicks = startTicks;
        playbackEndTicks = endTicks;
        playbackTimeTicks = startTicks;
        loopPlayback = loop;
        IsPlaying = false;

        if (!Evaluate(animationSetIndex, playbackTimeTicks, out diagnostic))
        {
            LastDiagnostic = diagnostic;
            return false;
        }
        IsPlaying = playbackEndTicks > playbackStartTicks;
        LastDiagnostic = string.Empty;
        return true;
    }

    /// <summary>Stops time advancement and retains the currently applied pose.</summary>
    public void Stop()
    {
        IsPlaying = false;
    }

    /// <summary>
    /// Advances playback by elapsed seconds. Public to allow a vehicle-wide
    /// clock to drive multiple model animation components deterministically.
    /// </summary>
    public bool Advance(double deltaSeconds, out string diagnostic)
    {
        diagnostic = string.Empty;
        if (!IsPlaying) return true;
        if (double.IsNaN(deltaSeconds) || double.IsInfinity(deltaSeconds) ||
            deltaSeconds < 0.0)
        {
            diagnostic = "アニメーション経過時間が不正です。";
            LastDiagnostic = diagnostic;
            return false;
        }

        playbackTimeTicks += deltaSeconds * model.AnimationTicksPerSecond;
        bool stopAfterEvaluation = false;
        int span = playbackEndTicks - playbackStartTicks;
        if (loopPlayback && span > 0)
        {
            if (playbackTimeTicks > playbackEndTicks)
            {
                double wrapped = (playbackTimeTicks - playbackStartTicks) % span;
                playbackTimeTicks = playbackStartTicks + wrapped;
            }
        }
        else if (playbackTimeTicks >= playbackEndTicks)
        {
            playbackTimeTicks = playbackEndTicks;
            stopAfterEvaluation = true;
        }

        if (!Evaluate(playingAnimationSetIndex, playbackTimeTicks, out diagnostic))
        {
            IsPlaying = false;
            LastDiagnostic = diagnostic;
            return false;
        }
        if (stopAfterEvaluation) IsPlaying = false;
        LastDiagnostic = string.Empty;
        return true;
    }

    private void Update()
    {
        if (!IsPlaying) return;
        string diagnostic;
        if (!Advance(Time.deltaTime, out diagnostic))
            LastDiagnostic = diagnostic;
    }

    /// <summary>Returns the AnimationSet's key-time duration in source ticks.</summary>
    public bool TryGetDurationTicks(int animationSetIndex, out int durationTicks)
    {
        durationTicks = 0;
        int startTicks, endTicks;
        if (!TryGetRangeTicks(animationSetIndex, out startTicks, out endTicks))
            return false;
        durationTicks = endTicks - startTicks;
        return true;
    }

    public bool TryGetRangeTicks(
        int animationSetIndex, out int startTicks, out int endTicks)
    {
        startTicks = 0;
        endTicks = 0;
        if (!IsInitialized || model == null ||
            animationSetIndex < 0 ||
            animationSetIndex >= model.AnimationSets.Count)
            return false;

        BveXAnimationSet set = model.AnimationSets[animationSetIndex];
        if (set == null || set.Tracks == null || set.Tracks.Count == 0)
            return false;
        startTicks = int.MaxValue;
        endTicks = int.MinValue;
        for (int i = 0; i < set.Tracks.Count; i++)
        {
            BveXAnimationTrack track = set.Tracks[i];
            if (track == null || track.Keys == null || track.Keys.Count == 0)
                return false;
            int firstTime = track.Keys[0].Time;
            int lastTime = track.Keys[track.Keys.Count - 1].Time;
            if (firstTime < startTicks) startTicks = firstTime;
            if (lastTime > endTicks) endTicks = lastTime;
        }
        return startTicks != int.MaxValue && endTicks >= startTicks;
    }
}
