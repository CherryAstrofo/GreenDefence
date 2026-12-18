using UnityEngine;

/// <summary>
/// A flowerpot placed on a <see cref="RoofGrid"/> slot.
///
/// The pot owns exactly one plant: <see cref="TryPlant"/> claims it and the plant is
/// parented to <see cref="PlantAnchor"/>, so the plant inherits the roof tilt and is
/// destroyed with the pot. A destroyed plant reads as null through Unity's fake-null,
/// which is what frees the slot again without listening to PlantHealth.
/// </summary>
public class RoofPot : MonoBehaviour
{
    [Tooltip("Where the plant is spawned. Built at run time, just under the rim.")]
    [SerializeField] private Transform plantAnchor;

    private GameObject plant;
    private RoofGrid grid;
    private int cellIndex = -1;

    /// <summary>True while no living plant sits in the pot.</summary>
    public bool IsFree => plant == null;

    /// <summary>The plant currently growing here, or null.</summary>
    public GameObject Plant => plant;

    /// <summary>Anchor the plant is parented to.</summary>
    public Transform PlantAnchor => plantAnchor != null ? plantAnchor : transform;

    /// <summary>Slot this pot occupies, or -1 when it was not created by the placer.</summary>
    public int CellIndex => cellIndex;

    /// <summary>Called right after the placer builds the pot and its anchor.</summary>
    public void Bind(RoofGrid owner, int index, Transform anchor)
    {
        grid = owner;
        cellIndex = index;

        if (anchor != null) plantAnchor = anchor;
    }

    /// <summary>Claims the pot for a plant. Fails when something already grows here.</summary>
    public bool TryPlant(GameObject target)
    {
        if (target == null || plant != null) return false;

        plant = target;
        return true;
    }

    /// <summary>Frees the pot when its plant dies or is dug up.</summary>
    public void ClearPlant(GameObject target)
    {
        if (plant == target) plant = null;
    }

    private void OnDestroy()
    {
        if (grid != null) grid.ClearPot(cellIndex, this);
    }
}
