using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// First-person character controller using the new Input System.
/// Drop-in replacement: keeps the original speed / mouseSensitivity / cameraHolder fields.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float speed = 4f;
    [SerializeField] private float sprintSpeed = 8f;
    [SerializeField] private float acceleration = 14f;
    [SerializeField, Range(0f, 1f)] private float airControl = 0.35f;

    [Header("Look")]
    [SerializeField] private float mouseSensitivity = 2f;
    [SerializeField] private float gamepadLookSpeed = 180f;
    [SerializeField] private float minPitch = -85f;
    [SerializeField] private float maxPitch = 85f;
    [SerializeField] private Transform cameraHolder;

    [Header("Jump & Gravity")]
    [SerializeField] private float jumpHeight = 1.2f;
    [SerializeField] private float gravity = -22f;
    [SerializeField] private float terminalVelocity = 50f;
    [SerializeField] private float jumpCooldown = 0.15f;

    [Header("Camera")]
    [SerializeField] private float eyeHeight = 1.65f;
    [SerializeField] private float cameraNearClip = 0.01f;
    [SerializeField] private float sprintFovBoost = 12f;
    [SerializeField] private float fovLerpSpeed = 8f;

    [Header("Cursor")]
    [SerializeField] private bool lockCursorOnStart = true;

    [Header("Mobile")]
    [SerializeField] private MobileJoystickControls mobileControls;
    [SerializeField] private float mobileLookSensitivity = 0.12f;

    private CharacterController controller;
    private Camera headCamera;
    private float baseFov;
    private InputAction moveAction;
    private InputAction lookAction;
    private InputAction jumpAction;
    private InputAction sprintAction;

    private Vector3 horizontalVelocity;
    private float verticalVelocity;
    private float pitch;
    private float nextJumpTime;
    private bool cursorLocked;

    public bool IsSprinting { get; private set; }

    private bool MobileActive => mobileControls != null && mobileControls.IsActive;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (mobileControls == null) mobileControls = GetComponent<MobileJoystickControls>();

        moveAction = new InputAction("FP Move", InputActionType.Value);
        var wasd = moveAction.AddCompositeBinding("2DVector");
        wasd.With("Up", "<Keyboard>/w")
            .With("Up", "<Keyboard>/upArrow")
            .With("Down", "<Keyboard>/s")
            .With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/a")
            .With("Left", "<Keyboard>/leftArrow")
            .With("Right", "<Keyboard>/d")
            .With("Right", "<Keyboard>/rightArrow");
        moveAction.AddBinding("<Gamepad>/leftStick");

        lookAction = new InputAction("FP Look", InputActionType.Value);
        lookAction.AddBinding("<Mouse>/delta");
        lookAction.AddBinding("<Gamepad>/rightStick");

        jumpAction = new InputAction("FP Jump", InputActionType.Button, "<Keyboard>/space");
        jumpAction.AddBinding("<Gamepad>/buttonSouth");

        sprintAction = new InputAction("FP Sprint", InputActionType.Button, "<Keyboard>/leftShift");
        sprintAction.AddBinding("<Keyboard>/rightShift");
        sprintAction.AddBinding("<Gamepad>/leftTrigger");
        sprintAction.AddBinding("<Gamepad>/leftStickPress");
    }

    private void Start()
    {
        if (cameraHolder == null)
        {
            Camera main = Camera.main;
            if (main != null && main.transform.IsChildOf(transform))
            {
                cameraHolder = main.transform;
            }
            else
            {
                Debug.LogError("FirstPersonController: assign cameraHolder (drag Main Camera under Player).", this);
                enabled = false;
                return;
            }
        }

        // Eye height is measured from the capsule base, not the capsule centre.
        cameraHolder.localPosition = new Vector3(
            0f,
            controller.center.y - controller.height * 0.5f + eyeHeight,
            0f);

        headCamera = cameraHolder.GetComponent<Camera>();
        if (headCamera == null) headCamera = cameraHolder.GetComponentInChildren<Camera>();
        if (headCamera != null)
        {
            baseFov = headCamera.fieldOfView;
            headCamera.nearClipPlane = cameraNearClip;
        }

        pitch = cameraHolder.localEulerAngles.x;
        if (pitch > 180f) pitch -= 360f;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

        SetCursorState(lockCursorOnStart && !MobileActive);
    }

    private void OnEnable()
    {
        moveAction?.Enable();
        lookAction?.Enable();
        jumpAction?.Enable();
        sprintAction?.Enable();
    }

    private void OnDisable()
    {
        moveAction?.Disable();
        lookAction?.Disable();
        jumpAction?.Disable();
        sprintAction?.Disable();
        horizontalVelocity = Vector3.zero;
        verticalVelocity = 0f;
        IsSprinting = false;
    }

    private void Update()
    {
        HandleCursorToggle();

        if (cursorLocked || MobileActive) Look();

        Move();
    }

    private void HandleCursorToggle()
    {
        if (MobileActive) return;

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            SetCursorState(false);
        }
        else if (!cursorLocked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            SetCursorState(true);
        }
    }

    private void SetCursorState(bool locked)
    {
        cursorLocked = locked;
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!Application.isPlaying) return;
        SetCursorState(hasFocus && lockCursorOnStart);
    }

    private void Look()
    {
        Vector2 look;
        float scale;
        bool invertY;

        if (MobileActive)
        {
            look = mobileControls.Look;
            scale = mobileLookSensitivity;
            invertY = true; // touch position is screen-space, +Y down
        }
        else
        {
            look = lookAction.ReadValue<Vector2>();
            bool pointer = lookAction.activeControl != null && lookAction.activeControl.device is Mouse;
            scale = pointer ? mouseSensitivity * 0.05f : gamepadLookSpeed * Time.deltaTime;
            invertY = pointer; // mouse delta is screen-space; stick +Y is up
        }

        if (look.sqrMagnitude < 0.000001f) return;

        transform.Rotate(Vector3.up, look.x * scale, Space.Self);

        float pitchDelta = invertY ? -look.y * scale : look.y * scale;
        pitch = Mathf.Clamp(pitch + pitchDelta, minPitch, maxPitch);
        cameraHolder.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    private void Move()
    {
        bool grounded = controller.isGrounded;
        Vector2 input = MobileActive ? mobileControls.Move : moveAction.ReadValue<Vector2>();
        bool sprintHeld = MobileActive ? mobileControls.Sprint : sprintAction.IsPressed();
        bool jumpPressed = MobileActive ? mobileControls.ConsumeJump() : jumpAction.WasPressedThisFrame();

        IsSprinting = sprintHeld && input.sqrMagnitude > 0.000001f;
        float targetSpeed = IsSprinting ? sprintSpeed : speed;

        Vector3 desired = transform.right * input.x + transform.forward * input.y;
        if (desired.sqrMagnitude > 1f) desired.Normalize();
        desired *= targetSpeed;

        float accel = acceleration * (grounded ? 1f : airControl);
        horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, desired, accel * Time.deltaTime);

        if (grounded)
        {
            if (verticalVelocity < 0f) verticalVelocity = -2f;

            if (jumpPressed && Time.time >= nextJumpTime)
            {
                verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
                nextJumpTime = Time.time + jumpCooldown;
            }
        }

        verticalVelocity = Mathf.Max(verticalVelocity + gravity * Time.deltaTime, -terminalVelocity);

        controller.Move((horizontalVelocity + Vector3.up * verticalVelocity) * Time.deltaTime);

        if (headCamera != null)
        {
            float targetFov = IsSprinting ? baseFov + sprintFovBoost : baseFov;
            headCamera.fieldOfView = Mathf.Lerp(
                headCamera.fieldOfView, targetFov, Time.deltaTime * fovLerpSpeed);
        }
    }
}
