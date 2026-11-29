using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;

/// <summary>
/// Touch overlay for first-person play: left stick moves, right-side drag looks,
/// and on-screen buttons handle jump and sprint. Input is read from the new Input System.
/// </summary>
public class MobileJoystickControls : MonoBehaviour
{
    [Header("Setup")]
    [SerializeField] private bool forceEnable;
    [SerializeField] private float stickRadius = 90f;

    public Vector2 Move { get; private set; }
    public Vector2 Look { get; private set; }
    public bool Sprint { get; private set; }
    public bool IsActive { get; private set; }

    private static Sprite circleSprite;

    private GameObject canvasRoot;
    private Canvas canvas;
    private RectTransform moveKnob;
    private RectTransform jumpButton;
    private RectTransform sprintButton;

    private const int MouseId = -2;

    private int moveTouchId = -1;
    private int lookTouchId = -1;
    private Vector2 moveOrigin;
    private Vector2 lookPrev;
    private bool jumpLatched;

    public bool ConsumeJump()
    {
        bool value = jumpLatched;
        jumpLatched = false;
        return value;
    }

    private void Awake()
    {
        IsActive = forceEnable || Application.isMobilePlatform ||
                   SystemInfo.deviceType == DeviceType.Handheld ||
                   Touchscreen.current != null;

        if (IsActive) BuildUi();
    }

    private void BuildUi()
    {
        canvasRoot = new GameObject("Mobile Controls", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvas = canvasRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        RectTransform basePad = CreatePad("Move Pad", new Vector2(0f, 0f), new Vector2(215f, 215f),
            new Vector2(230f, 230f), new Color(1f, 1f, 1f, 0.10f));
        moveKnob = CreatePad("Move Knob", new Vector2(0.5f, 0.5f), Vector2.zero,
            new Vector2(92f, 92f), new Color(1f, 1f, 1f, 0.45f), basePad);

        CreatePad("Look Hint", new Vector2(1f, 0.5f), new Vector2(-90f, 0f),
            new Vector2(200f, 200f), new Color(1f, 1f, 1f, 0.04f));
        jumpButton = CreatePad("Jump Button", new Vector2(1f, 0f), new Vector2(-205f, 205f),
            new Vector2(150f, 150f), new Color(0.30f, 0.85f, 0.45f, 0.40f));
        sprintButton = CreatePad("Sprint Button", new Vector2(1f, 0f), new Vector2(-205f, 385f),
            new Vector2(150f, 150f), new Color(1f, 0.62f, 0.18f, 0.40f));
    }

    private static Sprite CircleSprite
    {
        get
        {
            if (circleSprite != null) return circleSprite;

            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[size * size];
            Vector2 centre = new Vector2((size - 1) * 0.5f, (size - 1) * 0.5f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    pixels[y * size + x] = Vector2.Distance(new Vector2(x, y), centre) <= centre.x - 2f
                        ? Color.white
                        : Color.clear;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            texture.filterMode = FilterMode.Bilinear;
            texture.hideFlags = HideFlags.DontSave;

            circleSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            circleSprite.hideFlags = HideFlags.DontSave;
            return circleSprite;
        }
    }

    private RectTransform CreatePad(string name, Vector2 anchor, Vector2 position,
        Vector2 size, Color color, Transform parent = null)
    {
        GameObject pad = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        pad.transform.SetParent(parent != null ? parent : canvasRoot.transform, false);

        RectTransform rect = (RectTransform)pad.transform;
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Image image = pad.GetComponent<Image>();
        image.sprite = CircleSprite;
        image.color = color;
        image.raycastTarget = false;
        return rect;
    }

    private void Update()
    {
        if (!IsActive) return;

        Move = Vector2.zero;
        Look = Vector2.zero;
        Sprint = false;

        Touchscreen screen = Touchscreen.current;
        if (screen != null)
        {
            foreach (TouchControl touch in screen.touches)
            {
                if (!touch.press.isPressed) continue;
                ProcessPointer(touch.touchId.ReadValue(), touch.position.ReadValue(),
                    touch.press.wasPressedThisFrame);
            }

            if (moveTouchId != -1 && moveTouchId != MouseId && !IsPressed(screen, moveTouchId))
                ReleaseMove();
            if (lookTouchId != -1 && lookTouchId != MouseId && !IsPressed(screen, lookTouchId))
                ReleaseLook();
        }

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.isPressed)
        {
            ProcessPointer(MouseId, mouse.position.ReadValue(), mouse.leftButton.wasPressedThisFrame);
        }
        else
        {
            if (moveTouchId == MouseId) ReleaseMove();
            if (lookTouchId == MouseId) ReleaseLook();
        }
    }

    private void ProcessPointer(int id, Vector2 position, bool pressedThisFrame)
    {
        if (pressedThisFrame)
        {
            if (RectTransformUtility.RectangleContainsScreenPoint(jumpButton, position, null))
            {
                jumpLatched = true;
                return;
            }

            if (RectTransformUtility.RectangleContainsScreenPoint(sprintButton, position, null))
            {
                Sprint = true;
                return;
            }

            if (moveTouchId == -1 && position.x < Screen.width * 0.45f)
            {
                moveTouchId = id;
                moveOrigin = position;
                return;
            }

            if (lookTouchId == -1)
            {
                lookTouchId = id;
                lookPrev = position;
                return;
            }
        }

        if (id == moveTouchId)
        {
            float pixelRadius = stickRadius * canvas.scaleFactor;
            Move = Vector2.ClampMagnitude((position - moveOrigin) / pixelRadius, 1f);
            if (moveKnob != null) moveKnob.anchoredPosition = Move * stickRadius * 0.45f;
        }
        else if (id == lookTouchId)
        {
            Look = position - lookPrev;
            lookPrev = position;
        }
        else if (RectTransformUtility.RectangleContainsScreenPoint(sprintButton, position, null))
        {
            Sprint = true;
        }
    }

    private void ReleaseMove()
    {
        moveTouchId = -1;
        Move = Vector2.zero;
        if (moveKnob != null) moveKnob.anchoredPosition = Vector2.zero;
    }

    private void ReleaseLook()
    {
        lookTouchId = -1;
        Look = Vector2.zero;
    }

    private static bool IsPressed(Touchscreen screen, int id)
    {
        foreach (TouchControl touch in screen.touches)
        {
            if (touch.touchId.ReadValue() == id && touch.press.isPressed) return true;
        }
        return false;
    }

    private void OnDestroy()
    {
        if (canvasRoot != null) Destroy(canvasRoot);
    }
}
