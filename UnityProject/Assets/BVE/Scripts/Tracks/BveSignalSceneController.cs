using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Selects the one rendered model set matching each signal's live block aspect.
/// The scene builder registers one head per section/location and one child
/// object per aspect. No signal state is inferred by this component.
/// </summary>
public sealed class BveSignalSceneController : MonoBehaviour
{
    private sealed class SignalHead
    {
        public int RelativeSectionIndex;
        public double TrackPosition;
        public readonly Dictionary<int, GameObject> AspectObjects =
            new Dictionary<int, GameObject>();
    }

    private readonly Dictionary<string, SignalHead> heads =
        new Dictionary<string, SignalHead>();

    public GameObject GetOrCreateAspectRoot(
        string signalKey,
        int relativeSectionIndex,
        double trackPosition,
        int aspectIndex)
    {
        if (string.IsNullOrEmpty(signalKey) || aspectIndex < 0 ||
            double.IsNaN(trackPosition) || double.IsInfinity(trackPosition))
            return null;

        SignalHead head;
        if (!heads.TryGetValue(signalKey, out head))
        {
            head = new SignalHead
            {
                RelativeSectionIndex = relativeSectionIndex,
                TrackPosition = trackPosition
            };
            heads.Add(signalKey, head);
        }
        else if (head.RelativeSectionIndex != relativeSectionIndex ||
            System.Math.Abs(head.TrackPosition - trackPosition) > 1e-6)
        {
            return null;
        }

        GameObject aspectRoot;
        if (head.AspectObjects.TryGetValue(aspectIndex, out aspectRoot))
            return aspectRoot;

        aspectRoot = new GameObject(
            "Signal Relative Section " + relativeSectionIndex + " Aspect " + aspectIndex);
        aspectRoot.transform.SetParent(transform, false);
        aspectRoot.SetActive(false);
        head.AspectObjects.Add(aspectIndex, aspectRoot);
        return aspectRoot;
    }

    public void ApplyStates(IList<BveRouteSignalState> states)
    {
        var statesBySection = new Dictionary<int, BveRouteSignalState>();
        if (states != null)
        {
            for (int i = 0; i < states.Count; i++)
            {
                BveRouteSignalState state = states[i];
                if (state != null)
                    statesBySection[state.SectionIndex] = state;
            }
        }

        foreach (KeyValuePair<string, SignalHead> pair in heads)
        {
            SignalHead head = pair.Value;
            int baseSectionIndex = -1;
            foreach (KeyValuePair<int, BveRouteSignalState> statePair in statesBySection)
            {
                BveRouteSignalState candidate = statePair.Value;
                if (candidate.StartTrackPosition <= head.TrackPosition + 1e-7 &&
                    candidate.SectionIndex > baseSectionIndex)
                    baseSectionIndex = candidate.SectionIndex;
            }

            int associatedSectionIndex =
                baseSectionIndex + head.RelativeSectionIndex;
            BveRouteSignalState activeState;
            bool hasState = baseSectionIndex >= 0 &&
                statesBySection.TryGetValue(associatedSectionIndex, out activeState);
            int activeAspect = hasState ? activeState.AspectIndex : -1;
            foreach (KeyValuePair<int, GameObject> aspectPair in head.AspectObjects)
            {
                if (aspectPair.Value != null)
                    aspectPair.Value.SetActive(
                        hasState && aspectPair.Key == activeAspect);
            }
        }
    }

    public void Clear()
    {
        heads.Clear();
    }
}
