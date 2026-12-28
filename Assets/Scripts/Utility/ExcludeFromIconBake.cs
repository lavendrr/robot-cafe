using UnityEngine;

// Marker for FurnitureIconBaker: this GameObject and its children are hidden when rendering
// catalog and grid icons (e.g. VFX, helper meshes, anything that clutters a small sprite).
// Particle systems, VFX Graph, trails and lines are already skipped without this.
public class ExcludeFromIconBake : MonoBehaviour
{
}
