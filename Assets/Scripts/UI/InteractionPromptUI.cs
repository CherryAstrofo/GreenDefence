using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Small "press E" prompt that fades in just under the crosshair.
///
/// Like the rest of the HUD it is built from code, so no prefab, sprite or font
/// asset is needed. The pill background is resized to the measured text width, which
/// keeps the widget tidy for any label length.
/// </summary>
[DefaultExecutionOrder(60)]
public class InteractionPromptUI : MonoBehaviour
{
    [Header("Style")]
    [SerializeField] private Color textColor = new Color(1f, 1f, 1f, 1f);
    [SerializeField] private Color pillColor = new Color(0.04f, 0.05f, 0.07f, 0.72f);

    [Tooltip("Vertical offset from the screen centre, in reference pixels.")]
    [SerializeField] private float offsetY = -92f;

    [Tooltip("Fade speed in alpha per second.")]
    [SerializeField] private float fadeSpeed = 10f;

    private GameObject canvasObject;
    private CanvasGroup group;
    private Text label;
    private Image pill;

    private float targetAlpha;

    private void Awake()
    {
        BuildUi();
    }

    private void OnDestroy()
    {
        if (canvasObject != null) Destroy(canvasObject);
    }

    private void Update()
    {
        if (group == null) return;

        group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, fadeSpeed * Time.unscaledDeltaTime);
        group.blocksRaycasts = false;
    }

    /// <summary>Shows the message and fades the widget in.</summary>
    public void Show(string message)
    {
        if (label == null || string.IsNullOrEmpty(message)) return;

        if (label.text != message)
        {
            label.text = message;
            ResizePill();
        }

        targetAlpha = 1f;
    }

    /// <summary>Fades the widget out; it stays in the hierarchy but stops drawing.</summary>
    public void Hide()
    {
        targetAlpha = 0f;
    }

    // -------------------------------------------------------------------- build

    private void BuildUi()
    {
        canvasObject = new GameObject("Interaction Prompt Canvas",
            typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        group = canvasObject.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        pill = UiKit.CreateImage(canvasObject.transform, "Pill", UiKit.RoundedSprite, pillColor, true);
        RectTransform pillRect = pill.rectTransform;
        pillRect.anchorMin = new Vector2(0.5f, 0.5f);
        pillRect.anchorMax = new Vector2(0.5f, 0.5f);
        pillRect.pivot = new Vector2(0.5f, 0.5f);
        pillRect.anchoredPosition = new Vector2(0f, offsetY);
        pillRect.sizeDelta = new Vector2(260f, 48f);

        label = UiKit.CreateText(pill.transform, "Label", string.Empty,
            22, textColor, TextAnchor.MiddleCenter, true);
        label.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
        label.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        label.rectTransform.anchoredPosition = Vector2.zero;
        label.rectTransform.sizeDelta = new Vector2(240f, 40f);

        // Soft drop shadow keeps the text readable on bright grass.
        Shadow shadow = label.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.65f);
        shadow.effectDistance = new Vector2(1f, -1f);
    }

    private void ResizePill()
    {
        if (pill == null || label == null) return;

        float width = Mathf.Max(190f, label.preferredWidth + 56f);
        pill.rectTransform.sizeDelta = new Vector2(width, 48f);
        label.rectTransform.sizeDelta = new Vector2(width - 24f, 40f);
    }
}
