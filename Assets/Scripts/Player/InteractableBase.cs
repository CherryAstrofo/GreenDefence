using UnityEngine;

/// <summary>
/// Base class for every world object the player can look at and use.
///
/// The interactor stays generic: it only asks for a prompt, a distance and one
/// Interact call, so new pickups (shovel, watering can, ...) never require a
/// change inside <see cref="PlayerInteractor"/>.
/// </summary>
public abstract class InteractableBase : MonoBehaviour
{
    [Header("Interaction")]
    [Tooltip("Verb shown next to the key in the HUD, e.g. TAKE SHOVEL.")]
    [SerializeField] protected string prompt = "USE";

    [Tooltip("Maximum distance at which the player may interact, in meters.")]
    [SerializeField] protected float interactDistance = 3f;

    /// <summary>Text shown in the centre prompt while the player aims at this object.</summary>
    public virtual string Prompt => prompt;

    /// <summary>
    /// Whether <see cref="PlayerInteractor"/> should draw the generic "[E] Prompt" pill.
    /// Rich interactables (the shop stand) return false and draw their own panel.
    /// </summary>
    public virtual bool ShowsDefaultPrompt => true;

    /// <summary>Per-object reach. The interactor also has its own global cap.</summary>
    public virtual float InteractDistance => interactDistance;

    /// <summary>Extra gate, e.g. refuse once the item has already been taken.</summary>
    public virtual bool CanInteract(GameObject interactor)
    {
        return isActiveAndEnabled;
    }

    /// <summary>Runs when the player presses the interact key while aiming here.</summary>
    public abstract void Interact(GameObject interactor);

    /// <summary>Tints the object while it is under the crosshair. Optional.</summary>
    public virtual void SetHighlighted(bool highlighted)
    {
    }
}
