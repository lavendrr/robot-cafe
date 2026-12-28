using System;
using UnityEngine;

// Forwards trigger events from a child collider to a parent script. Trigger messages only reach the
// collider's own GameObject (or its Rigidbody's), so parents without a Rigidbody need this to hear them.
[RequireComponent(typeof(Collider))]
public class TriggerRelay : MonoBehaviour
{
    public event Action<Collider> TriggerEntered;
    public event Action<Collider> TriggerExited;

    void OnTriggerEnter(Collider other) => TriggerEntered?.Invoke(other);
    void OnTriggerExit(Collider other) => TriggerExited?.Invoke(other);
}
