using UnityEngine;

// Swaps between a wall-mounted and a freestanding version of a piece of furniture (e.g. pipes that
// run into the wall vs. up to the ceiling). CafeLayoutManager calls Apply right after spawning,
// based on whether the furniture's back (+Z) faces an outer wall. Until then, or when placed by
// hand, the inspector's preview value is used.
public class PlacementVariants : MonoBehaviour
{
    [Tooltip("Shown when the furniture's back is against a wall.")]
    [SerializeField]
    private GameObject[] wallObjects;
    [Tooltip("Shown when the furniture is freestanding.")]
    [SerializeField]
    private GameObject[] centerObjects;
    [Tooltip("Variant shown in the editor and before the layout system applies one.")]
    [SerializeField]
    private bool previewAgainstWall;

    private void Awake()
    {
        Apply(previewAgainstWall);
    }

    public void Apply(bool againstWall)
    {
        SetAllActive(wallObjects, againstWall);
        SetAllActive(centerObjects, !againstWall);
    }

    private static void SetAllActive(GameObject[] objects, bool active)
    {
        if (objects == null) return;
        foreach (var obj in objects)
        {
            if (obj != null && obj.activeSelf != active)
            {
                obj.SetActive(active);
            }
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (Application.isPlaying) return;

        // SetActive isn't allowed inside OnValidate, so defer it a tick
        UnityEditor.EditorApplication.delayCall += () =>
        {
            if (this != null)
            {
                Apply(previewAgainstWall);
            }
        };
    }
#endif
}
