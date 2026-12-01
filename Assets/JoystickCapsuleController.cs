using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// First-person capsule movement driven by the imported Joystick Pack VariableJoystick.
/// Mouse (desktop) or right-side touch drag (mobile) controls look.
/// Keyboard/WASD is kept for editor testing.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class JoystickCapsuleController : MonoBehaviour
{
    [SerializeField] private VariableJoystick joystick;
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float gravity = -20f;
    [SerializeField] private float mouseLookSensitivity = 0.12f;
    [SerializeField] private float touchLookSensitivity = 0.08f;
    [SerializeField] private float minPitch = -80f;
    [SerializeField] private float maxPitch = 80f;

    private CharacterController controller;
    private float yaw;
    private float pitch;
    private float verticalVelocity;
    private int lookTouchId = -1;
    private Vector2 lookPrevious;
    private bool cursorLocked;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        yaw = transform.eulerAngles.y;

        if (cameraTransform == null)
        {
            Camera child = GetComponentInChildren<Camera>();
            if (child != null) cameraTransform = child.transform;
        }

        if (cameraTransform != null)
        {
            pitch = cameraTransform.localEulerAngles.x;
            if (pitch > 180f) pitch -= 360f;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        }
    }

    private void Start()
    {
        cursorLocked = Application.isMobilePlatform == false;
        if (cursorLocked)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void Update()
    {
        HandleLook();

        Vector2 input = joystick != null ? joystick.Direction : Vector2.zero;

        Vector2 keyboard = Vector2.zero;
        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed) keyboard.y += 1f;
            if (Keyboard.current.sKey.isPressed) keyboard.y -= 1f;
            if (Keyboard.current.dKey.isPressed) keyboard.x += 1f;
            if (Keyboard.current.aKey.isPressed) keyboard.x -= 1f;
        }
        if (keyboard.sqrMagnitude > 0f) input = keyboard;

        Vector3 move = transform.forward * input.y + transform.right * input.x;
        if (move.sqrMagnitude > 1f) move.Normalize();

        if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;

        controller.Move((move * moveSpeed + Vector3.up * verticalVelocity) * Time.deltaTime);
    }

    private void HandleLook()
    {
        Vector2 look = Vector2.zero;

        if (cursorLocked && Mouse.current != null)
            look += Mouse.current.delta.ReadValue() * mouseLookSensitivity;

        Touchscreen touchscreen = Touchscreen.current;
        if (touchscreen != null)
        {
            foreach (TouchControl touch in touchscreen.touches)
            {
                if (!touch.press.isPressed) continue;

                Vector2 position = touch.position.ReadValue();
                int id = touch.touchId.ReadValue();

                if (touch.press.wasPressedThisFrame && id != lookTouchId &&
                    position.x > Screen.width * 0.5f)
                {
                    lookTouchId = id;
                    lookPrevious = position;
                    continue;
                }

                if (id == lookTouchId)
                {
                    look += (position - lookPrevious) * touchLookSensitivity;
                    lookPrevious = position;
                }
            }

            bool stillPressed = false;
            foreach (TouchControl touch in touchscreen.touches)
            {
                if (touch.touchId.ReadValue() == lookTouchId && touch.press.isPressed)
                    stillPressed = true;
            }
            if (!stillPressed) lookTouchId = -1;
        }

        if (look.sqrMagnitude < 0.000001f) return;

        yaw += look.x;
        pitch = Mathf.Clamp(pitch - look.y, minPitch, maxPitch);

        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (cameraTransform != null)
            cameraTransform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }
}
