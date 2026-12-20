using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Turns the centre of the screen into an interaction ray.
///
/// Every frame it casts a short ray from the camera through the crosshair, looks for
/// an <see cref="InteractableBase"/> on the hit collider and mirrors the result into
/// two HUD widgets: the crosshair switches to its "focus" look and a prompt appears
/// next to it. Pressing E runs the interaction.
///
/// Input is ignored while the cursor is unlocked, while the game is paused and after
/// the player died, so the click that re-locks the mouse can never trigger a pickup.
/// </summary>
[DefaultExecutionOrder(30)]
public class PlayerInteractor : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Camera used as the aiming ray. Empty = Camera.main.")]
    [SerializeField] private Camera playerCamera;

    [Tooltip("Crosshair widget. Empty = searched on this object.")]
    [SerializeField] private CrosshairUI crosshair;

    [Tooltip("Prompt widget under the crosshair. Empty = searched on this object.")]
    [SerializeField] private InteractionPromptUI promptUi;

    [Header("Aim")]
    [Tooltip("Longest interaction distance, in meters. Each interactable also has its own reach.")]
    [SerializeField] private float maxDistance = 3.5f;

    [Tooltip("Layers scanned by the interaction ray.")]
    [SerializeField] private LayerMask interactMask = ~0;

    [Tooltip("Key that triggers the interaction.")]
    [SerializeField] private Key interactKey = Key.E;

    private InteractableBase current;

    /// <summary>What the player is aiming at right now, or null.</summary>
    public InteractableBase Current => current;

    /// <summary>Wires the references when the component is created from code.</summary>
    public void Configure(Camera camera, CrosshairUI crosshairUi, InteractionPromptUI prompt)
    {
        playerCamera = camera;
        crosshair = crosshairUi;
        promptUi = prompt;
    }

    private void Awake()
    {
        if (playerCamera == null) playerCamera = Camera.main;
        if (crosshair == null) crosshair = GetComponent<CrosshairUI>();
        if (promptUi == null) promptUi = GetComponent<InteractionPromptUI>();
    }

    private void OnDisable()
    {
        ClearTarget();
    }

    private void Update()
    {
        if (!CanInteractNow())
        {
            ClearTarget();
            return;
        }

        UpdateTarget();

        // E on the keyboard, or the left grip on a VR controller (VrInput merges both).
        if (current != null && VrInput.InteractPressed)
        {
            current.Interact(gameObject);
        }
    }

    /// <summary>
    /// Interaction is only allowed in real first-person gameplay: cursor locked,
    /// time running and the player still alive.
    /// </summary>
    private bool CanInteractNow()
    {
        if (playerCamera == null) return false;
        // Desktop needs the cursor locked; in VR the headset is always aiming.
        if (!VrMode.Active && Cursor.lockState != CursorLockMode.Locked) return false;
        if (Time.timeScale <= 0f) return false;

        GameState state = GameState.Instance;
        return state == null || !state.IsDead;
    }

    private void UpdateTarget()
    {
        InteractableBase found = null;

        Ray ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (Physics.Raycast(ray, out RaycastHit hit, maxDistance, interactMask, QueryTriggerInteraction.Ignore))
        {
            InteractableBase candidate = hit.collider.GetComponentInParent<InteractableBase>();

            if (candidate != null
                && hit.distance <= Mathf.Min(maxDistance, candidate.InteractDistance)
                && candidate.CanInteract(gameObject))
            {
                found = candidate;
            }
        }

        if (found != current)
        {
            if (current != null) current.SetHighlighted(false);
            current = found;
            if (current != null) current.SetHighlighted(true);

            if (crosshair != null) crosshair.SetFocus(current != null);
        }

        if (promptUi != null)
        {
            if (current != null && current.ShowsDefaultPrompt)
            {
                promptUi.Show("[" + VrInput.InteractLabel(interactKey) + "] " + current.Prompt);
            }
            else
            {
                promptUi.Hide();
            }
        }
    }

    private void ClearTarget()
    {
        if (current != null)
        {
            current.SetHighlighted(false);
            current = null;
        }

        if (crosshair != null) crosshair.SetFocus(false);
        if (promptUi != null) promptUi.Hide();
    }
}
