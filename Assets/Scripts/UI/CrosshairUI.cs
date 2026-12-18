using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// First-person crosshair: a centre dot plus four ticks that close in when the player
/// aims at something usable.
///
/// Built from code for the same reason as the rest of the HUD - no sprite or font
/// asset has to be imported. Each element carries a UI Outline so the crosshair stays
/// readable on bright grass and on dark wood alike.
/// </summary>
[DefaultExecutionOrder(55)]
public class CrosshairUI : MonoBehaviour
{
    [Header("Layout")]
    [Tooltip("Size of the centre dot in reference pixels.")]
    [SerializeField] private float dotSize = 3f;

    [Tooltip("Length of one tick in reference pixels.")]
    [SerializeField] private float tickLength = 11f;

    [Tooltip("Thickness of one tick in reference pixels.")]
    [SerializeField] private float tickThickness = 2f;

    [Tooltip("Gap between the dot and the ticks while nothing is targeted.")]
    [SerializeField] private float idleGap = 10f;

    [Tooltip("Gap while the crosshair rests on an interactable.")]
    [SerializeField] private float focusGap = 6f;

    [Tooltip("How quickly the ticks travel between the two gaps (pixels per second).")]
    [SerializeField] private float gapSpeed = 40f;

    [Header("Colours")]
    [SerializeField] private Color idleColor = new Color(1f, 1f, 1f, 0.72f);
    [SerializeField] private Color focusColor = new Color(1f, 0.85f, 0.38f, 1f);

    private GameObject canvasObject;
    private Image dot;
    private Image[] ticks;
    private float currentGap;
    private bool focus;

    private void Awake()
    {
        BuildUi();
        currentGap = idleGap;
        ApplyGap(currentGap);
        ApplyColor(idleColor);
    }

    private void OnDestroy()
    {
        if (canvasObject != null) Destroy(canvasObject);
    }

    private void Update()
    {
        if (dot == null) return;

        float targetGap = focus ? focusGap : idleGap;
        if (!Mathf.Approximately(currentGap, targetGap))
        {
            currentGap = Mathf.MoveTowards(currentGap, targetGap, gapSpeed * Time.unscaledDeltaTime);
            ApplyGap(currentGap);
        }

        float t = Mathf.InverseLerp(idleGap, focusGap, currentGap);
        ApplyColor(Color.Lerp(idleColor, focusColor, t));
    }

    /// <summary>Switches the crosshair to its "something is usable" look.</summary>
    public void SetFocus(bool value)
    {
        focus = value;
    }

    // -------------------------------------------------------------------- build

    private void BuildUi()
    {
        canvasObject = new GameObject("Crosshair Canvas", typeof(Canvas), typeof(CanvasScaler));

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 18;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        dot = CreateBar("Dot", new Vector2(dotSize, dotSize));

        ticks = new Image[4];
        ticks[0] = CreateBar("Tick Up", new Vector2(tickThickness, tickLength));
        ticks[1] = CreateBar("Tick Down", new Vector2(tickThickness, tickLength));
        ticks[2] = CreateBar("Tick Left", new Vector2(tickLength, tickThickness));
        ticks[3] = CreateBar("Tick Right", new Vector2(tickLength, tickThickness));
    }

    private Image CreateBar(string name, Vector2 size)
    {
        Image image = UiKit.CreateImage(canvasObject.transform, name, UiKit.SolidSprite, idleColor, false);
        RectTransform rect = image.rectTransform;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = Vector2.zero;

        Outline outline = image.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.55f);
        outline.effectDistance = new Vector2(1f, -1f);

        return image;
    }

    /// <summary>
    /// Pushes the four ticks outward by (gap + half a tick). The dot stays centred, so
    /// the visible opening between the dot and a tick always equals the gap value.
    /// </summary>
    private void ApplyGap(float gap)
    {
        if (ticks == null) return;

        float half = tickLength * 0.5f;
        float distance = gap + half;

        ticks[0].rectTransform.anchoredPosition = new Vector2(0f, distance);
        ticks[1].rectTransform.anchoredPosition = new Vector2(0f, -distance);
        ticks[2].rectTransform.anchoredPosition = new Vector2(-distance, 0f);
        ticks[3].rectTransform.anchoredPosition = new Vector2(distance, 0f);
    }

    private void ApplyColor(Color color)
    {
        if (dot != null) dot.color = color;

        if (ticks == null) return;
        foreach (Image tick in ticks)
        {
            if (tick != null) tick.color = color;
        }
    }
}
