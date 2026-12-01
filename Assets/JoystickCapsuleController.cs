using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Capsule movement driven by the imported Joystick Pack VariableJoystick.
/// Keyboard input is kept for editor testing; the joystick is the mobile control.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class JoystickCapsuleController : MonoBehaviour
{
    [SerializeField] private VariableJoystick joystick;
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float turnSpeed = 12f;
    [SerializeField] private float gravity = -20f;
    [SerializeField] private Transform cameraTransform;

    private CharacterController controller;
    private float verticalVelocity;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;
    }

    private void Update()
    {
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

        Vector3 forward = cameraTransform != null ? cameraTransform.forward : Vector3.forward;
        Vector3 right = cameraTransform != null ? cameraTransform.right : Vector3.right;
        forward.y = 0f;
        right.y = 0f;
        forward.Normalize();
        right.Normalize();

        Vector3 move = forward * input.y + right * input.x;
        if (move.sqrMagnitude > 1f) move.Normalize();

        if (move.sqrMagnitude > 0.0001f)
        {
            Quaternion target = Quaternion.LookRotation(move, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, target, turnSpeed * Time.deltaTime);
        }

        if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;

        controller.Move((move * moveSpeed + Vector3.up * verticalVelocity) * Time.deltaTime);
    }
}
