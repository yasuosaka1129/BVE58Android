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
        public readonly Dictionary<int, GameObject> AspectObjects =
            new Dictionary<int, GameObject>();
    }

    private readonly Dictionary<string, SignalHead> heads =
        new Dictionary<string, SignalHead>();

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
        aspectRoot.SetActive(false);
        head.AspectObjects.Add(aspectIndex, aspectRoot);
        return aspectRoot;
    }

    public void ApplyStates(IList<BveRouteSignalState> states)
    {
        var activeAspects = new Dictionary<int, int>();
        if (states != null)
        {
            for (int i = 0; i < states.Count; i++)
            {
                BveRouteSignalState state = states[i];
                if (state != null)
                    activeAspects[state.SectionIndex] = state.AspectIndex;
            }
        }

        foreach (KeyValuePair<string, SignalHead> pair in heads)
        {
            SignalHead head = pair.Value;
            int activeAspect;
            bool hasState = activeAspects.TryGetValue(
                head.SectionIndex, out activeAspect);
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
