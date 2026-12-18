using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Classic first-person controller for Unity 6 (new Input System only).
///
/// Hierarchy assumed:
/// Player  (this script + CharacterController)
///  └─ Main Camera  (pitch/tilt happens here only)
///
/// Controls:
///   W / A / S / D  -> move forward / left / back / right
///   Space           -> jump on foot; hold to fly once the jetpack is worn
///   Mouse X         -> yaw (turn whole body left / right)
///   Mouse Y         -> pitch (tilt camera up / down, clamped so it cannot flip)
///   Esc             -> release cursor; left click -> re-lock cursor
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [Header("Movement")]
    [Tooltip("Horizontal walking speed in meters/second.")]
    [SerializeField] private float walkSpeed = 5f;

    [Tooltip("Downward gravity applied every frame (negative value).")]
    [SerializeField] private float gravity = -9.81f;

    [Header("Jump")]
    [Tooltip("Peak height of the jump in meters, measured from the ground to the highest point.")]
    [SerializeField] private float jumpHeight = 1.2f;

    [Tooltip("Extra grace period (seconds) after leaving the ground during which a jump is still " +
             "accepted. Hides the one-frame 'not grounded' gaps that CharacterController reports " +
             "on slopes and small steps.")]
    [SerializeField] private float coyoteTime = 0.1f;

    [Header("Jetpack flight")]
    [Tooltip("Vertical climb speed while the jetpack thruster is held, in m/s.")]
    [SerializeField] private float jetpackClimbSpeed = 5.5f;

    [Tooltip("How quickly the thruster reaches that speed, in m/s².")]
    [SerializeField] private float jetpackAcceleration = 26f;

    [Tooltip("Horizontal speed multiplier while flying, so the player can still steer in the air.")]
    [SerializeField, Range(1f, 2f)] private float jetpackAirControl = 1.15f;

    [Header("Look")]
    [Tooltip("Camera used as the player's eyes. Auto-filled with Camera.main if left empty.")]
    [SerializeField] private Transform cameraTransform;

    [Tooltip("Mouse sensitivity. Increase to make the view turn faster.")]
    [SerializeField] private float mouseSensitivity = 0.1f;

    [Tooltip("Camera height above the player origin (eye level) in meters.")]
    [SerializeField] private float eyeHeight = 1.6f;

    [Tooltip("Lowest pitch angle allowed when looking up (degrees).")]
    [SerializeField] private float minPitch = -89f;

    [Tooltip("Highest pitch angle allowed when looking down (degrees).")]
    [SerializeField] private float maxPitch = 89f;

    [Header("External control")]
    [Tooltip("While true, walking and gravity stop but mouse look keeps working. " +
             "Used by ladders and other scripted movements.")]
    [SerializeField] private bool movementLocked;

    // Cached controller component.
    private CharacterController controller;

    // Input actions created in code, so the script has no dependency on an .inputactions asset.
    private InputAction moveAction;
    private InputAction lookAction;
    private InputAction jumpAction;

    // Accumulated pitch (vertical look angle). Yaw is applied directly to the body transform.
    private float pitch;

    // Vertical velocity used to apply gravity while CharacterController handles ground contact.
    private Vector3 verticalVelocity;

    // Counts down from coyoteTime while a jump is still allowed after leaving the ground.
    private float coyoteTimer;

    // Worn jetpack, if any. It only reports whether it is equipped; the flight physics
    // stay in this controller, next to gravity and ground contact.
    private PlayerJetpack jetpack;

    /// <summary>True while a jetpack is worn.</summary>
    public bool HasJetpack => jetpack != null && jetpack.IsWearing;

    /// <summary>True while the thruster is firing this frame. Drives the exhaust visuals.</summary>
    public bool IsFlying { get; private set; }

    /// <summary>
    /// Called by <see cref="PlayerJetpack"/> when it is added at run time, which is
    /// after this component's Awake has already cached the (then missing) reference.
    /// </summary>
    public void BindJetpack(PlayerJetpack source)
    {
        jetpack = source;
    }

    /// <summary>
    /// Downward acceleration in m/s². Exposed so bootstraps can repair a scene where the
    /// value was set to 0 as a workaround for missing ground collision.
    /// </summary>
    public float Gravity
    {
        get => gravity;
        set => gravity = value;
    }

    /// <summary>
    /// Initial upward velocity in m/s that just reaches <see cref="jumpHeight"/>.
    /// Derived from the free-fall relation h = v² / (2|g|), rearranged to v = √(2|g|h).
    /// </summary>
    public float JumpSpeed => Mathf.Sqrt(2f * Mathf.Abs(gravity) * Mathf.Max(0f, jumpHeight));

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        jetpack = GetComponent<PlayerJetpack>();

        if (cameraTransform == null)
        {
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                cameraTransform = mainCam.transform;
            }
        }

        // Safety net: if the camera was left as a scene-level object instead of a
        // child of the player, reparent it now. Otherwise yaw rotation and body
        // movement would not move the view, and only the vertical pitch would work.
        if (cameraTransform != null && cameraTransform.parent != transform)
        {
            cameraTransform.SetParent(transform);
            cameraTransform.localPosition = new Vector3(0f, eyeHeight, 0f);
            cameraTransform.localRotation = Quaternion.identity;
        }

        // Start pitch from the camera's current local X rotation, then normalize it to [-180, 180].
        pitch = cameraTransform != null ? cameraTransform.localEulerAngles.x : 0f;
        if (pitch > 180f) pitch -= 360f;

        // --- Movement action: 2D composite bound to WASD -------------------------
        // Vector2.x = strafe (left/right), Vector2.y = forward/back.
        moveAction = new InputAction("Move", InputActionType.Value);
        moveAction.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w")
            .With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a")
            .With("Right", "<Keyboard>/d");

        // --- Look action: mouse pointer delta -----------------------------------
        // delta = pixels the pointer moved since the last frame.
        lookAction = new InputAction("Look", InputActionType.Value, "<Pointer>/delta");

        // --- Jump action: Space (button, so it fires once per press) ------------
        jumpAction = new InputAction("Jump", InputActionType.Button, "<Keyboard>/space");
    }

    private void OnEnable()
    {
        moveAction.Enable();
        lookAction.Enable();
        jumpAction.Enable();
    }

    private void OnDisable()
    {
        moveAction.Disable();
        lookAction.Disable();
        jumpAction.Disable();
    }

    private void Start()
    {
        LockCursor(true);
    }

    /// <summary>
    /// True while another system (ladder, cutscene, vehicle) owns the player position.
    /// Look input keeps running, so the player can still turn the camera.
    /// </summary>
    public bool MovementLocked
    {
        get => movementLocked;
        set
        {
            movementLocked = value;
            if (value)
            {
                verticalVelocity = Vector3.zero;
                coyoteTimer = 0f;
            }
        }
    }

    /// <summary>Convenience wrapper so interactables do not touch the field directly.</summary>
    public void SetMovementLocked(bool locked)
    {
        MovementLocked = locked;
    }

    /// <summary>
    /// Clears leftover fall speed after a scripted move, so stepping onto a roof
    /// does not inherit a large downward velocity from the climb.
    /// </summary>
    public void ResetVerticalVelocity()
    {
        verticalVelocity = Vector3.zero;
    }

    private void Update()
    {
        HandleCursorLock();

        // Ignore look/move input while the cursor is unlocked (e.g. after pressing Esc).
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            IsFlying = false;
            return;
        }

        Look();
        Move();
    }

    /// <summary>
    /// Rotate the body around world Y (yaw) and tilt only the child camera (pitch).
    /// Splitting yaw and pitch this way prevents the classic "roll over" bug.
    /// </summary>
    private void Look()
    {
        Vector2 look = lookAction.ReadValue<Vector2>();

        // Yaw: turn the whole player body left/right.
        transform.Rotate(Vector3.up, look.x * mouseSensitivity);

        // Pitch: accumulate and clamp so the camera cannot look beyond straight up/down.
        pitch -= look.y * mouseSensitivity;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        cameraTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    /// <summary>
    /// Move relative to the current body facing, and keep applying gravity so the
    /// controller stays pressed against the ground.
    /// </summary>
    private void Move()
    {
        // A ladder or cutscene currently drives the body; do not add walking or gravity on top.
        if (movementLocked)
        {
            IsFlying = false;
            return;
        }

        Vector2 move = moveAction.ReadValue<Vector2>();

        // The jetpack replaces the jump while it is worn: holding Space fires the thruster.
        bool thrusting = HasJetpack && jumpAction.IsPressed();
        IsFlying = thrusting;

        // Compose the desired horizontal direction from body forward and right.
        Vector3 desired = (transform.forward * move.y + transform.right * move.x).normalized;
        desired *= walkSpeed * (thrusting ? jetpackAirControl : 1f);

        bool grounded = controller.isGrounded;

        if (thrusting)
        {
            // Drop any leftover downward speed first, otherwise the first moments of
            // take-off would still sink a few centimetres before rising.
            if (verticalVelocity.y < 0f) verticalVelocity.y = 0f;

            // The thruster overrides gravity and eases the vertical speed up to the climb
            // speed, so taking off is smooth instead of an instant velocity jump.
            verticalVelocity.y = Mathf.MoveTowards(
                verticalVelocity.y, jetpackClimbSpeed, jetpackAcceleration * Time.deltaTime);
            coyoteTimer = 0f;
        }
        else
        {
            // While grounded, keep a small downward velocity so isGrounded stays true.
            if (grounded && verticalVelocity.y < 0f)
            {
                verticalVelocity.y = -2f;
            }

            // Remember the moment we left the ground, so a jump pressed just after walking off
            // a ledge (or one frame after landing) is not silently swallowed.
            coyoteTimer = grounded ? coyoteTime : Mathf.Max(0f, coyoteTimer - Time.deltaTime);

            // Jump: one impulse per key press. Converting the requested height into an initial
            // velocity keeps the jump height identical no matter which gravity value is used.
            if (!HasJetpack && jumpAction.WasPressedThisFrame() && (grounded || coyoteTimer > 0f))
            {
                verticalVelocity.y = JumpSpeed;
                coyoteTimer = 0f;
            }

            // Apply gravity over time.
            verticalVelocity.y += gravity * Time.deltaTime;
        }

        controller.Move((desired + verticalVelocity) * Time.deltaTime);
    }

    /// <summary>
    /// Esc releases the cursor; clicking the mouse re-locks it.
    /// </summary>
    private void HandleCursorLock()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (kb.escapeKey.wasPressedThisFrame)
        {
            LockCursor(false);
        }
        else if (Mouse.current != null
                 && Mouse.current.leftButton.wasPressedThisFrame
                 && Cursor.lockState != CursorLockMode.Locked)
        {
            LockCursor(true);
        }
    }

    private void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
