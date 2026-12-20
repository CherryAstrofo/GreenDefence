using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// One place that answers "what did the player ask for this frame?", for both the
/// original desktop rig (keyboard + mouse) and a VR headset (OpenXR motion
/// controllers through the Input System).
///
/// Every action carries its desktop bindings and its XR bindings at the same time;
/// the device that is actually present simply drives the action. Gameplay scripts
/// read this class instead of Mouse.current / Keyboard.current directly, so the VR
/// mapping lives here and nowhere else.
///
/// VR controller mapping (right-handed Touch-style layout):
///   Left stick          move (relative to where you look)
///   Right stick X       snap turn 45 degrees
///   Right A (primary)   jump / hold while the jetpack is worn to fly
///   Right trigger       fire: plant a seed, attack a zombie with the shovel, place a pot
///   Right grip          dig with the shovel (uproot a plant)
///   Left grip           interact: pick up items, talk to shop stands, grab a ladder
///   Left trigger        restart after GAME OVER
///   Left X / Right B    previous / next hotbar slot
/// </summary>
public static class VrInput
{
    /// <summary>Prompt label shown instead of "E" while a headset is active.</summary>
    public const string VrInteractLabel = "L GRIP";

    private static bool initialized;

    private static InputAction moveAction;
    private static InputAction mouseLookAction;
    private static InputAction snapTurnAction;
    private static InputAction jumpAction;
    private static InputAction fireAction;
    private static InputAction altFireAction;
    private static InputAction interactAction;
    private static InputAction restartAction;
    private static InputAction slotPrevAction;
    private static InputAction slotNextAction;
    private static InputAction scrollAction;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        initialized = false;
        moveAction = null;
        mouseLookAction = null;
        snapTurnAction = null;
        jumpAction = null;
        fireAction = null;
        altFireAction = null;
        interactAction = null;
        restartAction = null;
        slotPrevAction = null;
        slotNextAction = null;
        scrollAction = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    public static void Initialize()
    {
        if (initialized) return;
        initialized = true;

        // --- Movement: WASD or left thumbstick ---------------------------------
        moveAction = new InputAction("Move", InputActionType.Value);
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w")
            .With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a")
            .With("Right", "<Keyboard>/d");
        moveAction.AddBinding("<XRController>{LeftHand}/primary2DAxis");

        // --- Desktop look: pointer delta (unused while a headset drives the HMD) ---
        mouseLookAction = new InputAction("Mouse Look", InputActionType.Value, "<Pointer>/delta");

        // --- VR snap turn: right thumbstick X -----------------------------------
        snapTurnAction = new InputAction("Snap Turn", InputActionType.Value,
            "<XRController>{RightHand}/primary2DAxis");

        // --- Jump / jetpack thruster -------------------------------------------
        jumpAction = new InputAction("Jump", InputActionType.Button);
        jumpAction.AddBinding("<Keyboard>/space");
        jumpAction.AddBinding("<XRController>{RightHand}/primaryButton");

        // --- Fire (desktop left click): plant, attack, place pot ----------------
        fireAction = new InputAction("Fire", InputActionType.Button);
        fireAction.AddBinding("<Mouse>/leftButton");
        fireAction.AddBinding("<XRController>{RightHand}/trigger");

        // --- Alt fire (desktop right click): dig with the shovel ----------------
        altFireAction = new InputAction("Alt Fire", InputActionType.Button);
        altFireAction.AddBinding("<Mouse>/rightButton");
        altFireAction.AddBinding("<XRController>{RightHand}/grip");

        // --- Interact (desktop E): pick up, buy, grab ladder --------------------
        interactAction = new InputAction("Interact", InputActionType.Button);
        interactAction.AddBinding("<Keyboard>/e");
        interactAction.AddBinding("<XRController>{LeftHand}/grip");

        // --- Restart after game over --------------------------------------------
        restartAction = new InputAction("Restart", InputActionType.Button);
        restartAction.AddBinding("<Keyboard>/r");
        restartAction.AddBinding("<XRController>{LeftHand}/trigger");

        // --- Hotbar previous / next on controllers ------------------------------
        slotPrevAction = new InputAction("Slot Previous", InputActionType.Button,
            "<XRController>{LeftHand}/primaryButton");
        slotNextAction = new InputAction("Slot Next", InputActionType.Button,
            "<XRController>{RightHand}/secondaryButton");

        // --- Mouse wheel (desktop hotbar switching) -----------------------------
        scrollAction = new InputAction("Scroll", InputActionType.Value, "<Mouse>/scroll");

        moveAction.Enable();
        mouseLookAction.Enable();
        snapTurnAction.Enable();
        jumpAction.Enable();
        fireAction.Enable();
        altFireAction.Enable();
        interactAction.Enable();
        restartAction.Enable();
        slotPrevAction.Enable();
        slotNextAction.Enable();
        scrollAction.Enable();
    }

    private static void EnsureInitialized()
    {
        if (!initialized) Initialize();
    }

    /// <summary>Walking / strafing input, magnitude clamped to 1. x = strafe, y = forward.</summary>
    public static Vector2 Move
    {
        get
        {
            EnsureInitialized();
            Vector2 value = moveAction.ReadValue<Vector2>();
            return value.sqrMagnitude > 1f ? value.normalized : value;
        }
    }

    /// <summary>Mouse delta in pixels since last frame (desktop only).</summary>
    public static Vector2 MouseLookDelta
    {
        get
        {
            EnsureInitialized();
            return mouseLookAction.ReadValue<Vector2>();
        }
    }

    /// <summary>Raw right-stick X, used by <see cref="FirstPersonController"/> for snap turns.</summary>
    public static float SnapTurnAxis
    {
        get
        {
            EnsureInitialized();
            return snapTurnAction.ReadValue<Vector2>().x;
        }
    }

    public static bool JumpHeld
    {
        get
        {
            EnsureInitialized();
            return jumpAction.IsPressed();
        }
    }

    public static bool JumpPressed
    {
        get
        {
            EnsureInitialized();
            return jumpAction.WasPressedThisFrame();
        }
    }

    /// <summary>Left click / right trigger pressed this frame.</summary>
    public static bool FirePressed
    {
        get
        {
            EnsureInitialized();
            return fireAction.WasPressedThisFrame();
        }
    }

    /// <summary>Right click / right grip pressed this frame.</summary>
    public static bool AltFirePressed
    {
        get
        {
            EnsureInitialized();
            return altFireAction.WasPressedThisFrame();
        }
    }

    /// <summary>E / left grip pressed this frame.</summary>
    public static bool InteractPressed
    {
        get
        {
            EnsureInitialized();
            return interactAction.WasPressedThisFrame();
        }
    }

    /// <summary>R / left trigger pressed this frame.</summary>
    public static bool RestartPressed
    {
        get
        {
            EnsureInitialized();
            return restartAction.WasPressedThisFrame();
        }
    }

    /// <summary>
    /// -1 = previous hotbar slot (wheel up, Left X), +1 = next (wheel down, Right B), 0 = nothing.
    /// </summary>
    public static int SlotStep
    {
        get
        {
            EnsureInitialized();

            if (slotPrevAction.WasPressedThisFrame()) return -1;
            if (slotNextAction.WasPressedThisFrame()) return 1;

            float scroll = scrollAction.ReadValue<Vector2>().y;
            if (scroll > 0.1f) return -1;
            if (scroll < -0.1f) return 1;
            return 0;
        }
    }

    /// <summary>Label for an interaction prompt: the desktop key name, or "L GRIP" in VR.</summary>
    public static string InteractLabel(Key desktopKey)
    {
        return VrMode.Active ? VrInteractLabel : desktopKey.ToString().ToUpperInvariant();
    }

    /// <summary>Label overload for code that already spells the desktop key as text.</summary>
    public static string InteractLabel(string desktopLabel)
    {
        return VrMode.Active ? VrInteractLabel : desktopLabel;
    }
}