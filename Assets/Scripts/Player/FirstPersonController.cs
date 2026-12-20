using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Classic first-person controller for Unity 6 (new Input System only).
///
/// Hierarchy assumed:
/// Player  (this script + CharacterController)
///  └─ Main Camera  (pitch/tilt happens here only)
///
/// Controls (desktop):
///   W / A / S / D  -> move forward / left / back / right
///   Space           -> jump on foot; hold to fly once the jetpack is worn
///   Mouse X         -> yaw (turn whole body left / right)
///   Mouse Y         -> pitch (tilt camera up / down, clamped so it cannot flip)
///   Esc             -> release cursor; left click -> re-lock cursor
///
/// Controls (VR, OpenXR controllers - see VrInput for the full table):
///   Left stick      -> move relative to the direction the headset is looking
///   Right stick X   -> snap turn left / right (whole body yaws in steps)
///   Right A         -> jump on foot; hold to fly once the jetpack is worn
///   Headset pose    -> the camera is driven by TrackedPoseDriver (VrRuntime),
///                      so mouse look and pitch are skipped in VR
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

    [Header("VR (OpenXR)")]
    [Tooltip("Yaw applied by one snap turn on the right thumbstick, in degrees.")]
    [SerializeField] private float vrSnapTurnAngle = 45f;

    [Tooltip("How far the right stick must be pushed before a snap turn fires.")]
    [SerializeField, Range(0.3f, 0.95f)] private float vrSnapTurnThreshold = 0.65f;

    [Tooltip("Minimum time between two snap turns, in seconds.")]
    [SerializeField, Min(0.05f)] private float vrSnapTurnCooldown = 0.25f;

    // Cached controller component.
    private CharacterController controller;

    // Desktop mouse look is kept local; movement, jump, fire and interact all go
    // through VrInput, which also carries the XR controller bindings.
    private InputAction lookAction;

    // Accumulated pitch (vertical look angle). Yaw is applied directly to the body transform.
    private float pitch;

    // Snap-turn state: timer enforces the cooldown, armed requires the stick to
    // return to centre before the next turn so one push = one 45 degree step.
    private float snapTurnTimer;
    private bool snapTurnArmed = true;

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
            cameraTransform.localRotation = Quaternion.identity;
            cameraTransform.localPosition = VrMode.Active
                ? Vector3.zero
                : new Vector3(0f, eyeHeight, 0f);
        }

        if (VrMode.Active && cameraTransform != null)
        {
            // The headset pose now drives the camera (TrackedPoseDriver). The
            // flat-screen eye height would be added on top of the real head
            // height, so drop it and leave the camera at the player's feet pivot.
            cameraTransform.localPosition = Vector3.zero;
            cameraTransform.localRotation = Quaternion.identity;
            pitch = 0f;
        }
        else
        {
            // Start pitch from the camera's current local X rotation, then normalize it to [-180, 180].
            pitch = cameraTransform != null ? cameraTransform.localEulerAngles.x : 0f;
            if (pitch > 180f) pitch -= 360f;
        }

        // --- Look action: mouse pointer delta (desktop only) --------------------
        // delta = pixels the pointer moved since the last frame.
        lookAction = new InputAction("Look", InputActionType.Value, "<Pointer>/delta");
    }

    private void OnEnable()
    {
        lookAction.Enable();
    }

    private void OnDisable()
    {
        lookAction.Disable();
    }

    private void Start()
    {
        // In VR there is no cursor to lock; the headset is always the aiming device.
        if (VrMode.Active)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = false;
            return;
        }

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
        // VR: the headset pose drives the camera, so there is no cursor to gate
        // on and no mouse pitch to apply. Snap turn + movement only.
        if (VrMode.Active)
        {
            VrLook();
            Move();
            return;
        }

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
    /// VR look: yaw the whole body in fixed snap steps from the right stick.
    /// Pitch and roll come from the headset, so they are left to the camera's
    /// TrackedPoseDriver and never written here.
    /// </summary>
    private void VrLook()
    {
        snapTurnTimer = Mathf.Max(0f, snapTurnTimer - Time.deltaTime);

        float axis = VrInput.SnapTurnAxis;

        if (Mathf.Abs(axis) < 0.35f)
        {
            snapTurnArmed = true;
            return;
        }

        if (!snapTurnArmed || snapTurnTimer > 0f) return;
        if (Mathf.Abs(axis) < vrSnapTurnThreshold) return;

        // Positive stick X = look right = clockwise yaw around world up.
        transform.Rotate(Vector3.up, Mathf.Sign(axis) * vrSnapTurnAngle, Space.World);

        snapTurnTimer = vrSnapTurnCooldown;
        snapTurnArmed = false;
    }

    /// <summary>
    /// Rotate the body around world Y (yaw) and tilt only the child camera (pitch).
    /// Splitting yaw and pitch this way prevents the classic "roll over" bug.
    /// </summary>
    private void Look()
    {
        Vector2 look = VrInput.MouseLookDelta;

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

        Vector2 move = VrInput.Move;

        // The jetpack replaces the jump while it is worn: holding Space / right A fires the thruster.
        bool thrusting = HasJetpack && VrInput.JumpHeld;
        IsFlying = thrusting;

        // Forward / right from the body facing. In VR the body only yaws in snap
        // steps, so using the headset's horizontal facing makes the stick push
        // you where you are actually looking.
        Vector3 forward = transform.forward;
        Vector3 right = transform.right;

        if (VrMode.Active && cameraTransform != null)
        {
            Vector3 headForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up);
            if (headForward.sqrMagnitude > 0.0001f)
            {
                forward = headForward.normalized;
                right = Vector3.Cross(Vector3.up, forward);
            }
        }

        // Compose the desired horizontal direction from the current facing.
        Vector3 desired = (forward * move.y + right * move.x).normalized;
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
            if (!HasJetpack && VrInput.JumpPressed && (grounded || coyoteTimer > 0f))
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
