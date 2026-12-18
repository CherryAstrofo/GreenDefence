using UnityEngine;

/// <summary>
/// Idle "breathing" for a planted model: a slow squash-and-stretch plus a light sway, so a
/// row of plants never looks frozen while the zombies are still far away.
///
/// This is the same idea the Chomper uses for its idle pose, extracted so every plant can
/// share it. Only rotation and scale are written, never position: <see cref="PlantHealth"/>
/// shakes the plant by moving localPosition on every bite, and two systems writing the same
/// channel would fight each other once per frame.
///
/// The rest pose is captured in Start, so the component keeps working whatever scale,
/// rotation or ground offset <see cref="PlantPlacer"/> gave the prefab.
/// </summary>
[DefaultExecutionOrder(20)]
public class PlantIdle : MonoBehaviour
{
    [Header("Breathing")]
    [Tooltip("How much the plant shortens at the top of a breath, as a fraction of its " +
             "height (0.02 = 2 %). It widens by half as much, so the volume stays put.")]
    [SerializeField, Range(0f, 0.15f)] private float breatheAmount = 0.02f;

    [Tooltip("How fast the plant breathes. Lower = calmer.")]
    [SerializeField] private float breatheSpeed = 1.4f;

    [Header("Sway")]
    [Tooltip("Sideways lean at the peak of the sway, in degrees.")]
    [SerializeField] private float swayAngle = 2.5f;

    [Tooltip("How fast the plant sways.")]
    [SerializeField] private float swaySpeed = 1.1f;

    [Tooltip("Gentle yaw twist layered on the sway, in degrees. 0 keeps the sway purely " +
             "side to side.")]
    [SerializeField] private float twistAngle = 1.2f;

    [Header("Variation")]
    [Tooltip("Give every instance its own phase so a row does not breathe in lockstep. The " +
             "phase is derived from the plant's position, so UnityEngine.Random is untouched.")]
    [SerializeField] private bool offsetPhasePerPlant = true;

    private Quaternion baseLocalRotation;
    private Vector3 baseLocalScale;
    private float phase;

    private void Start()
    {
        // A skeletal sway clip (PlantAnimator) replaces this procedural squash-and-sway;
        // running both would double the motion and fight over the root transform.
        if (TryGetComponent(out PlantAnimator _))
        {
            enabled = false;
            return;
        }

        // The Chomper runs its own pose machine (idle, bite, digest); adding this on top
        // would make the two scripts overwrite each other every frame.
        if (TryGetComponent(out Chomper _))
        {
            enabled = false;
            return;
        }

        // Captured in Start: the placer has grounded, rotated and scaled the plant by now.
        baseLocalRotation = transform.localRotation;
        baseLocalScale = transform.localScale;
        phase = offsetPhasePerPlant ? ComputePhase() : 0f;
    }

    private void Update()
    {
        float breath = Mathf.Sin((Time.time + phase) * breatheSpeed);
        float sway = Mathf.Sin((Time.time + phase * 1.31f) * swaySpeed) * swayAngle;
        float twist = Mathf.Sin((Time.time + phase * 0.73f) * swaySpeed * 0.8f) * twistAngle;

        float squash = 1f - breath * breatheAmount;
        float widen = 1f + breath * breatheAmount * 0.5f;

        transform.localRotation = baseLocalRotation * Quaternion.Euler(0f, twist, sway);
        transform.localScale = new Vector3(
            baseLocalScale.x * widen,
            baseLocalScale.y * squash,
            baseLocalScale.z * widen);
    }

    /// <summary>
    /// Deterministic 0..10 s phase from the plant's position. Cheaper and side effect free
    /// compared with Random.Range, which would also shift the global random sequence used
    /// by the zombie speed jitter.
    /// </summary>
    private float ComputePhase()
    {
        Vector3 position = transform.position;
        float hash = position.x * 12.9898f + position.z * 78.233f;
        return Mathf.Repeat(Mathf.Sin(hash) * 43758.5453f, 1f) * 10f;
    }
}
