using System;
using UnityEngine;

/// <summary>
/// Data for one plant the player can select and place.
/// Pure data: no behaviour lives here, so the same definition can be edited in the
/// Inspector without touching any script.
/// </summary>
[Serializable]
public class PlantDefinition
{
    [Tooltip("Name shown on the seed packet.")]
    public string displayName = "Sunflower";

    [Tooltip("Prefab to spawn. Assign Assets/Prefabs/Sunflower.prefab (or your own model). " +
             "Leave empty only if you enable the placeholder fallback on PlantPlacer.")]
    public GameObject prefab;

    [Tooltip("Sunlight cost.")]
    public int sunlightCost = 1;

    [Tooltip("Seconds before this plant can be placed again.")]
    public float cooldown = 5f;

    [Header("Combat")]
    [Tooltip("Hit points used when the prefab has no PlantHealth component of its own. " +
             "Sunflower = 5.")]
    public int maxHealth = 5;

    [Tooltip("Tick to force Max Health onto a prefab that already carries a PlantHealth " +
             "component. Leave off so the value authored on the prefab wins (wall-nut 25).")]
    public bool overridePrefabHealth = false;

    [Tooltip("Tint used by the seed packet and by the generated placeholder.")]
    public Color iconColor = new Color(1f, 0.85f, 0.25f, 1f);

    [Header("Spawn Transform")]
    [Tooltip("Extra yaw in degrees added on top of the prefab's own Y rotation. " +
             "Use 180 to spin a model that faces backwards.")]
    public float yawOffset = 0f;

    [Tooltip("Extra yaw used only when this plant grows in a roof pot, in degrees. " +
             "Use 180 when the model's muzzle points the other way than the rest of the pack " +
             "(the pea shooter does).")]
    public float potYawOffset = 0f;

    [Tooltip("Vertical offset in metres. Raise it if the model's pivot sits in its centre " +
             "and half of it sinks into the ground.")]
    public float verticalOffset = 0f;

    [Tooltip("Uniform scale multiplier applied to the prefab (1 = keep prefab scale).")]
    public float scale = 1f;

    [Tooltip("Runtime behaviour: adds the Sunflower component so the plant drops sunlight pickups.")]
    public bool producesSunlight = true;

    [Tooltip("Runtime behaviour: adds the PeaShooter component so the plant fires peas down " +
             "its lane. Plants whose name contains \"pea\" get it automatically.")]
    public bool producesPeas = false;
}
