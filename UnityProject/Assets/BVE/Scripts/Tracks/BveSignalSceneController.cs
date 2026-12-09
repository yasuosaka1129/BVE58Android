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
        public int SectionIndex;
        public int ActiveAspectIndex = int.MinValue;
        public readonly Dictionary<int, GameObject> AspectObjects =
            new Dictionary<int, GameObject>();
    }

    private readonly Dictionary<string, SignalHead> heads =
        new Dictionary<string, SignalHead>();
    // Reused every frame: ApplyStates is called from the driving update loop.
    private readonly Dictionary<int, int> activeAspectsBySection =
        new Dictionary<int, int>();

    public GameObject GetOrCreateAspectRoot(
        string signalKey, int sectionIndex, int aspectIndex)
    {
        if (string.IsNullOrEmpty(signalKey) || sectionIndex < 0 || aspectIndex < 0)
            return null;

        SignalHead head;
        if (!heads.TryGetValue(signalKey, out head))
        {
            head = new SignalHead { SectionIndex = sectionIndex };
            heads.Add(signalKey, head);
        }
        else if (head.SectionIndex != sectionIndex)
        {
            return null;
        }

        GameObject aspectRoot;
        if (head.AspectObjects.TryGetValue(aspectIndex, out aspectRoot))
            return aspectRoot;

        aspectRoot = new GameObject(
            "Signal Section " + sectionIndex + " Aspect " + aspectIndex);
        aspectRoot.transform.SetParent(transform, false);
        aspectRoot.SetActive(head.ActiveAspectIndex == aspectIndex);
        head.AspectObjects.Add(aspectIndex, aspectRoot);
        return aspectRoot;
    }

    public void ApplyStates(IList<BveRouteSignalState> states)
    {
        activeAspectsBySection.Clear();
        if (states != null)
        {
            for (int i = 0; i < states.Count; i++)
            {
                BveRouteSignalState state = states[i];
                if (state != null)
                    activeAspectsBySection[state.SectionIndex] = state.AspectIndex;
            }
        }

        foreach (KeyValuePair<string, SignalHead> pair in heads)
        {
            SignalHead head = pair.Value;
            int activeAspect;
            bool hasState = activeAspectsBySection.TryGetValue(
                head.SectionIndex, out activeAspect);
            int nextActiveAspect = hasState ? activeAspect : -1;
            if (head.ActiveAspectIndex == nextActiveAspect)
                continue;

            head.ActiveAspectIndex = nextActiveAspect;
            foreach (KeyValuePair<int, GameObject> aspectPair in head.AspectObjects)
            {
                if (aspectPair.Value != null)
                    aspectPair.Value.SetActive(
                        aspectPair.Key == nextActiveAspect);
            }
        }
    }

    public void Clear()
    {
        heads.Clear();
        activeAspectsBySection.Clear();
    }
}
