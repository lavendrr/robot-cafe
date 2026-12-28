using System;
using DG.Tweening;
using UnityEngine;

// One machine with several spouts sharing a single cup holder. Pulling a spout's lever snaps the
// holder under that spout and starts pouring; pulling the same lever again stops. While a lever
// is held, pulling a different one only half-pulls and springs back; release the held one first.
// Levers forward their use here through FuelDispenserLever, so this class must NOT define OnUse
// (PlayerInteractions uses SendMessageUpwards, which would call it too).
public class FuelDispenser : MonoBehaviour
{
    [Tooltip("Discovered from children. Kept in sync by the inspector in the editor, and re-collected on Awake.")]
    [SerializeField]
    private FuelDispenserLever[] levers = Array.Empty<FuelDispenserLever>();
    [Tooltip("Lever the holder starts under.")]
    [SerializeField]
    private FuelDispenserLever startingLever;
    [Tooltip("Moves along its local X to sit under the pulled lever; Y and Z are left as authored.")]
    [SerializeField]
    private Transform cupHolder;
    [SerializeField]
    private Slot slot;
    [Tooltip("The Slottable collider; disabled while a cup is slotted so the cup itself can be raycast.")]
    [SerializeField]
    private Collider slotCollider;

    [Header("Holder Snap")]
    [SerializeField]
    private float snapDuration = 0.12f;
    [SerializeField]
    private Ease snapEase = Ease.OutBack;

    [Header("Levers")]
    [Tooltip("Local rotation applied on top of each lever's rest rotation when fully pulled.")]
    [SerializeField]
    private Vector3 leverPullEuler = new Vector3(-35f, 0f, 0f);
    [SerializeField]
    private float leverPullDuration = 0.15f;
    [SerializeField]
    private Ease leverPullEase = Ease.OutQuad;
    [Tooltip("How far (0..1) a lever travels when pulled with no cup, before springing back.")]
    [Range(0f, 1f)]
    [SerializeField]
    private float nullPullFraction = 0.35f;

    // Per-lever runtime state, parallel to levers
    private Quaternion[] leverRests;
    private Tween[] leverTweens;

    // Lever currently held (snapping toward it or pouring), or -1
    private int activeLever = -1;
    // Lever the holder is under, or heading toward if holderTween is running
    private int holderLever;
    private Tween holderTween;
    private Cup pouringCup;

    private bool referencesValid;

    public FuelDispenserLever[] Levers => levers;

    // Single source of truth for which levers belong to this dispenser; the editor uses it too
    public FuelDispenserLever[] FindLevers()
    {
        return GetComponentsInChildren<FuelDispenserLever>(true);
    }

    private void Awake()
    {
        // Re-collect so runtime never depends on the serialized copy being up to date
        levers = FindLevers();

        referencesValid = ValidateReferences();
        if (!referencesValid) return;

        leverRests = new Quaternion[levers.Length];
        leverTweens = new Tween[levers.Length];
        for (int i = 0; i < levers.Length; i++)
        {
            leverRests[i] = levers[i].transform.localRotation;
        }

        holderLever = Array.IndexOf(levers, startingLever);
        if (holderLever < 0)
        {
            Debug.LogWarning($"{nameof(FuelDispenser)}: {nameof(startingLever)} is not one of this dispenser's levers; starting under {levers[0].name}.", this);
            holderLever = 0;
        }
        Vector3 holderPos = cupHolder.localPosition;
        holderPos.x = HolderXFor(holderLever);
        cupHolder.localPosition = holderPos;
    }

    // Logs a clear error for any serialized reference left unassigned, so misconfiguration shows
    // up at scene load instead of as a NullReferenceException on first use.
    private bool ValidateReferences()
    {
        bool valid = true;

        if (levers.Length == 0)
        {
            Debug.LogError($"{nameof(FuelDispenser)}: no {nameof(FuelDispenserLever)} found in children.", this);
            valid = false;
        }
        foreach (var lever in levers)
        {
            if (lever.Fuel == null)
            {
                Debug.LogError($"{nameof(FuelDispenser)}: lever {lever.name} has no fuel assigned.", lever);
                valid = false;
            }
            if (lever.Stream == null)
            {
                Debug.LogError($"{nameof(FuelDispenser)}: lever {lever.name} has no PourStream driver.", lever);
                valid = false;
            }
        }
        if (cupHolder == null)
        {
            Debug.LogError($"{nameof(FuelDispenser)}: {nameof(cupHolder)} is not assigned.", this);
            valid = false;
        }
        if (slot == null)
        {
            Debug.LogError($"{nameof(FuelDispenser)}: {nameof(slot)} is not assigned.", this);
            valid = false;
        }
        if (slotCollider == null)
        {
            Debug.LogError($"{nameof(FuelDispenser)}: {nameof(slotCollider)} is not assigned.", this);
            valid = false;
        }

        return valid;
    }

    public void UseLever(FuelDispenserLever lever)
    {
        if (!referencesValid) return;
        int index = Array.IndexOf(levers, lever);
        if (index < 0) return;

        // Pulling the held lever again releases it (and cancels a pour still waiting on the snap)
        if (activeLever == index)
        {
            Release();
            return;
        }

        // Only one lever at a time: another lever must be released before this one will engage
        if (activeLever != -1)
        {
            NullPull(index);
            return;
        }

        Cup cup = GetSlottedCup();
        if (cup == null)
        {
            NullPull(index);
            return;
        }

        activeLever = index;
        TweenLever(index, 1f);
        SnapHolderTo(index, () => BeginPour(index, cup));
    }

    private Cup GetSlottedCup()
    {
        GameObject obj = slot.GetSlottedObj();
        return obj != null ? obj.GetComponent<Cup>() : null;
    }

    // The lever's X in the holder's parent space, so the snap stays correct however the
    // dispenser is rotated in the cafe
    private float HolderXFor(int index)
    {
        Vector3 leverPos = levers[index].transform.position;
        return cupHolder.parent != null ? cupHolder.parent.InverseTransformPoint(leverPos).x : leverPos.x;
    }

    private void SnapHolderTo(int index, Action onArrive)
    {
        bool alreadyThere = holderLever == index && (holderTween == null || !holderTween.IsActive());
        if (alreadyThere)
        {
            onArrive();
            return;
        }

        // Retarget from wherever the holder currently is, even mid-snap
        holderTween?.Kill();
        holderLever = index;
        holderTween = cupHolder.DOLocalMoveX(HolderXFor(index), snapDuration)
            .SetEase(snapEase)
            .SetLink(gameObject)
            .OnComplete(() => onArrive());
    }

    private void BeginPour(int index, Cup cup)
    {
        // The lever may have been released, or the cup taken, while the holder was snapping over
        if (activeLever != index || GetSlottedCup() != cup) return;

        pouringCup = cup;
        cup.StartFill(levers[index].Fuel);
        PourStream stream = levers[index].Stream;
        if (stream != null && cup.Liquid != null)
        {
            stream.Begin(cup.Liquid, levers[index].Fuel);
        }
        AudioManager.Instance.PlaySFX(AudioManager.Instance.pourCoffee, cup.transform.position);
    }

    private void Release()
    {
        if (activeLever == -1) return;

        if (pouringCup != null)
        {
            pouringCup.StopFill();
            PourStream stream = levers[activeLever].Stream;
            if (stream != null)
            {
                stream.End();
            }
            pouringCup = null;
        }
        TweenLever(activeLever, 0f);
        activeLever = -1;
    }

    private void TweenLever(int index, float pullFraction)
    {
        leverTweens[index]?.Kill();
        leverTweens[index] = levers[index].transform
            .DOLocalRotateQuaternion(LeverRotation(index, pullFraction), leverPullDuration)
            .SetEase(leverPullEase)
            .SetLink(gameObject);
    }

    // Lever twitches partway and springs back, so pulling with no cup still feels responsive
    private void NullPull(int index)
    {
        Transform lever = levers[index].transform;
        float halfDuration = leverPullDuration * 0.5f;
        leverTweens[index]?.Kill();
        leverTweens[index] = DOTween.Sequence()
            .Append(lever.DOLocalRotateQuaternion(LeverRotation(index, nullPullFraction), halfDuration).SetEase(Ease.OutQuad))
            .Append(lever.DOLocalRotateQuaternion(leverRests[index], halfDuration).SetEase(Ease.InQuad))
            .SetLink(gameObject);
    }

    private Quaternion LeverRotation(int index, float pullFraction)
    {
        return leverRests[index] * Quaternion.Euler(leverPullEuler * pullFraction);
    }

    /* SLOT MESSAGES */
    private void OnSlotInsert()
    {
        slotCollider.enabled = false;
    }

    private void OnSlotRemove()
    {
        slotCollider.enabled = true;
        // Cup was taken mid-snap; drop the lever so the dispenser doesn't sit "held" with nothing to fill
        Release();
    }
}
