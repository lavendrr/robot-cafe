using UnityEngine;

public class Trash : MonoBehaviour
{
    public Animator animator;
    public TriggerRelay anticipationRange;

    private bool playerInRange;
    private bool canTrash;
    private bool isAnticipating;

    void OnEnable()
    {
        anticipationRange.TriggerEntered += HandleAnticipationEnter;
        anticipationRange.TriggerExited += HandleAnticipationExit;
        PlayerInteractions.GrabbedObjectChanged += HandleGrabbedObjectChanged;

        // Sync with whatever the player is already holding (no player yet during Planning)
        canTrash = PlayerInteractions.Instance != null && IsTrashable(PlayerInteractions.Instance.GetGrabbedObject());
        Refresh();
    }

    void OnDisable()
    {
        anticipationRange.TriggerEntered -= HandleAnticipationEnter;
        anticipationRange.TriggerExited -= HandleAnticipationExit;
        PlayerInteractions.GrabbedObjectChanged -= HandleGrabbedObjectChanged;
    }

    private void HandleAnticipationEnter(Collider other)
    {
        if (!other.TryGetComponent<Player>(out _)) return;
        playerInRange = true;
        Refresh();
    }

    private void HandleAnticipationExit(Collider other)
    {
        if (!other.TryGetComponent<Player>(out _)) return;
        playerInRange = false;
        Refresh();
    }

    private void HandleGrabbedObjectChanged(GameObject obj)
    {
        canTrash = IsTrashable(obj);
        Refresh();
    }

    // Single place to define what the trash can accepts: currently only cups with something in them
    private bool IsTrashable(GameObject obj)
    {
        return obj != null && obj.TryGetComponent<Cup>(out var cup) && cup.GetDrinkComp().Count > 0;
    }

    private void Refresh()
    {
        // Only show as Usable when using it would actually do something
        gameObject.tag = canTrash ? "Usable" : "Untagged";

        bool shouldAnticipate = playerInRange && canTrash;
        if (shouldAnticipate == isAnticipating) return;
        isAnticipating = shouldAnticipate;

        // Clear the opposite trigger so a quick toggle doesn't leave a stale one queued
        if (isAnticipating)
        {
            animator.ResetTrigger("Unanticipate");
            animator.SetTrigger("Anticipate");
        }
        else
        {
            animator.ResetTrigger("Anticipate");
            animator.SetTrigger("Unanticipate");
        }
    }

    public void OnUse()
    {
        var cup = PlayerInteractions.Instance.GetGrabbedObject();
        if (cup != null)
        {
            if (cup.GetComponent<Cup>().Empty())
            {
                animator.SetTrigger("UseTrashCan");
                AudioManager.Instance.PlaySFX(AudioManager.Instance.trash, transform.position);
            }
        }

        // Emptying the cup changes what's trashable without a grab change, so re-check here
        canTrash = IsTrashable(cup);
        Refresh();
    }
}
