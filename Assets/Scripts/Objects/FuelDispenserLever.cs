using UnityEngine;

// Goes on a lever's pivot (the transform that rotates when pulled), and defines which fuel that
// lever's spout pours. Its Usable collider can be on this object or a child: PlayerInteractions
// sends OnUse upwards, so it reaches here either way. The parent FuelDispenser discovers levers
// automatically, so adding or removing one needs no other wiring.
public class FuelDispenserLever : MonoBehaviour
{
    [SerializeField]
    private IngredientData fuel;
    public IngredientData Fuel => fuel;

    private FuelDispenser dispenser;

    [SerializeField]
    private PourStream stream;
    public PourStream Stream => stream;

    private void Awake()
    {
        dispenser = GetComponentInParent<FuelDispenser>();
        if (dispenser == null)
        {
            Debug.LogError($"{nameof(FuelDispenserLever)}: no {nameof(FuelDispenser)} found in parents.", this);
        }
    }

    public void OnUse()
    {
        if (dispenser != null)
        {
            dispenser.UseLever(this);
        }
    }
}
