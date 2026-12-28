using UnityEngine;

public class Trash : MonoBehaviour
{
    public Animator animator;
    public TriggerRelay anticipationRange;

    void OnEnable()
    {
        anticipationRange.TriggerEntered += HandleAnticipationEnter;
        anticipationRange.TriggerExited += HandleAnticipationExit;
    }

    void OnDisable()
    {
        anticipationRange.TriggerEntered -= HandleAnticipationEnter;
        anticipationRange.TriggerExited -= HandleAnticipationExit;
    }

    private void HandleAnticipationEnter(Collider other)
    {
        if (!other.TryGetComponent<Player>(out _)) return;
        // Clear the opposite trigger so a quick in/out doesn't leave a stale one queued
        animator.ResetTrigger("Unanticipate");
        animator.SetTrigger("Anticipate");
    }

    private void HandleAnticipationExit(Collider other)
    {
        if (!other.TryGetComponent<Player>(out _)) return;
        animator.ResetTrigger("Anticipate");
        animator.SetTrigger("Unanticipate");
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
    }
}
