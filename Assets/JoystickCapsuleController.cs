using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.EventSystems;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;

/// <summary>
/// First-person capsule movement driven by the Joystick Pack VariableJoystick.
/// Owner-only input; NetworkTransform handles replication to other clients.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class JoystickCapsuleController : NetworkBehaviour
{
    [SerializeField] private VariableJoystick joystick;
    [SerializeField] private Transform cameraTransform;
    [SerializeField] private float moveSpeed = 5f;
    [SerializeField] private float jumpSpeed = 6f;
    [SerializeField] private float gravity = -20f;
    [SerializeField] private float mouseLookSensitivity = 0.12f;
    [SerializeField] private float touchLookSensitivity = 0.08f;
    [SerializeField] private float minPitch = -80f;
    [SerializeField] private float maxPitch = 80f;

    public bool JumpHeld { get; set; }

    private readonly NetworkVariable<FixedString64Bytes> playerName =
        new NetworkVariable<FixedString64Bytes>(default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Owner);

    public readonly NetworkVariable<int> RoomId =
        new NetworkVariable<int>(-1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

    private CharacterController controller;
    private float yaw;
    private float pitch;
    private float verticalVelocity;
    private int lookTouchId = -1;
    private Vector2 lookPrevious;
    private bool cursorLocked;

    public override void OnNetworkSpawn()
    {
        gameObject.tag = "Player";
        playerName.OnValueChanged += OnPlayerNameChanged;
        RoomId.OnValueChanged += OnRoomChanged;

        UpdateVisibility();

        if (IsOwner)
            playerName.Value = new FixedString64Bytes(NetworkGameBootstrap.PlayerName);
        if (IsOwner && RoomId.Value >= 0) ResetLocalView();

        if (cameraTransform == null) return;
        cameraTransform.gameObject.SetActive(IsOwner);
        if (!IsOwner) return;

        Camera localCamera = cameraTransform.GetComponent<Camera>();
        if (localCamera != null)
        {
            localCamera.enabled = true;
            localCamera.tag = "MainCamera";
        }

        // Only one camera may render. The menu camera is disabled once the
        // networked player spawns, so the view never alternates between two.
        foreach (Camera other in FindObjectsByType<Camera>())
        {
            if (other == localCamera) continue;
            other.gameObject.SetActive(false);
        }
    }

    private void OnPlayerNameChanged(FixedString64Bytes previous, FixedString64Bytes current)
    {
        string name = current.ToString();
        if (string.IsNullOrEmpty(name)) return;

        NetworkGameBootstrap.AddJoinMessage(name);
    }

    private void OnRoomChanged(int previous, int current)
    {
        if (current < 0) return;
        SetSpawnPoint();
        UpdateVisibility();
        if (IsOwner) ResetLocalView();
    }

    private void UpdateVisibility()
    {
        Renderer capsuleRenderer = GetComponent<Renderer>();
        if (capsuleRenderer != null)
            capsuleRenderer.enabled = !IsOwner && NetworkGameBootstrap.SameRoom(RoomId.Value);
    }

    private void ResetLocalView()
    {
        yaw = transform.eulerAngles.y;
        pitch = 0f;
        if (cameraTransform != null) cameraTransform.localRotation = Quaternion.identity;
    }

    private void SetSpawnPoint()
    {
        int room = RoomId.Value < 0 ? 0 : RoomId.Value;
        bool hostSide = OwnerClientId % 2 == 0;
        float x = room * 20f + (hostSide ? -1.25f : 1.25f);
        float yawOffset = hostSide ? 90f : -90f;
        transform.SetPositionAndRotation(
            new Vector3(x, 1f, 0f),
            Quaternion.Euler(0f, yawOffset, 0f));
    }

    public override void OnNetworkDespawn()
    {
        playerName.OnValueChanged -= OnPlayerNameChanged;
        RoomId.OnValueChanged -= OnRoomChanged;
    }

    private void Awake()
    {
        controller = GetComponent<CharacterController>();

        NetworkTransform networkTransform = GetComponent<NetworkTransform>();
        if (networkTransform != null)
            networkTransform.AuthorityMode = NetworkTransform.AuthorityModes.Owner;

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
        if (!IsOwner) return;

        if (joystick == null)
            joystick = FindAnyObjectByType<VariableJoystick>();

        SetCursorLocked(false);
    }

    private static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private void HandleCursor()
    {
        if (Application.isMobilePlatform) return;

        if (!NetworkGameBootstrap.IsRoomStarted(RoomId.Value))
        {
            if (cursorLocked) SetCursorLocked(false);
            cursorLocked = false;
            return;
        }

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            SetCursorLocked(false);
            cursorLocked = false;
            return;
        }

        if (!cursorLocked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            SetCursorLocked(true);
            cursorLocked = true;
        }
    }

    private void Update()
    {
        if (!IsOwner) return;

        HandleCursor();
        if (!NetworkGameBootstrap.IsRoomStarted(RoomId.Value)) return;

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

        if (controller.isGrounded)
        {
            if (verticalVelocity < 0f) verticalVelocity = -2f;
            if (JumpHeld)
            {
                verticalVelocity = jumpSpeed;
                JumpHeld = false;
            }
        }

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
