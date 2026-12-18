using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// First-person HUD: sunlight count, coin count and a health bar.
///
/// The whole UI is built from code at run time, so the project does not need any
/// Canvas / font / sprite assets. Attach this component to the Player (or any
/// object) and it will create its own overlay canvas.
///
/// It never polls in Update: GameState.Changed fires only when a stat changes,
/// which keeps the HUD in sync without per-frame work.
/// </summary>
[DefaultExecutionOrder(50)]
public class HudController : MonoBehaviour
{
    [Header("State Source")]
    [Tooltip("Leave empty to use the global GameState singleton.")]
    [SerializeField] private GameState gameState;

    [Header("Layout")]
    [Tooltip("Distance from the top-left screen corner, in reference pixels.")]
    [SerializeField] private Vector2 margin = new Vector2(28f, 28f);

    [SerializeField] private float panelWidth = 300f;
    [SerializeField] private float panelHeight = 222f;
    [SerializeField] private float padding = 18f;

    private static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.55f);
    private static readonly Color LabelColor = new Color(0.73f, 0.77f, 0.84f, 1f);
    private static readonly Color SunlightColor = new Color(1f, 0.82f, 0.25f, 1f);
    private static readonly Color CoinColor = new Color(1f, 0.72f, 0.28f, 1f);
    private static readonly Color HealthColor = new Color(0.4f, 0.9f, 0.45f, 1f);

    private GameState boundState;

    private Text sunlightValueText;
    private Text coinValueText;
    private Text healthValueText;
    private Image healthFill;
    private float healthBarWidth;

    private Font uiFont;
    private Sprite roundedSprite;
    private Sprite solidSprite;
    private GameObject hudCanvas;

    private void Awake()
    {
        uiFont = LoadFont();
        roundedSprite = CreateRoundedSprite(64, 14);
        solidSprite = CreateSolidSprite();

        BuildHud();
    }

    private void OnEnable()
    {
        boundState = gameState != null ? gameState : GameState.Instance;

        if (boundState != null)
        {
            boundState.Changed += Refresh;
        }

        Refresh();
    }

    private void OnDisable()
    {
        if (boundState != null)
        {
            boundState.Changed -= Refresh;
        }
    }

    private void OnDestroy()
    {
        if (hudCanvas != null)
        {
            Destroy(hudCanvas);
        }
    }

    /// <summary>
    /// Builds the overlay canvas and every HUD element.
    /// </summary>
    private void BuildHud()
    {
        if (hudCanvas != null) return;

        hudCanvas = new GameObject("HUD Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

        Canvas canvas = hudCanvas.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        CanvasScaler scaler = hudCanvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        // ---- Background panel (top-left corner) --------------------------------
        GameObject panel = CreateImageObject("Status Panel", hudCanvas.transform, roundedSprite, PanelColor, true);
        RectTransform panelRect = panel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0f, 1f);
        panelRect.anchorMax = new Vector2(0f, 1f);
        panelRect.pivot = new Vector2(0f, 1f);
        panelRect.anchoredPosition = new Vector2(margin.x, -margin.y);
        panelRect.sizeDelta = new Vector2(panelWidth, panelHeight);

        float contentWidth = panelWidth - padding * 2f;

        // ---- Sunlight ----------------------------------------------------------
        CreateText("Sunlight Label", panel.transform, "SUNLIGHT",
            18, LabelColor, new Vector2(padding, -padding),
            new Vector2(contentWidth, 22f), TextAnchor.UpperLeft, false);

        sunlightValueText = CreateText("Sunlight Value", panel.transform, "0",
            34, SunlightColor, new Vector2(padding, -padding - 24f),
            new Vector2(contentWidth, 40f), TextAnchor.UpperLeft, true);

        // ---- Coins -------------------------------------------------------------
        CreateText("Coin Label", panel.transform, "COINS",
            18, LabelColor, new Vector2(padding, -padding - 74f),
            new Vector2(contentWidth, 22f), TextAnchor.UpperLeft, false);

        coinValueText = CreateText("Coin Value", panel.transform, "0",
            30, CoinColor, new Vector2(padding, -padding - 96f),
            new Vector2(contentWidth, 36f), TextAnchor.UpperLeft, true);

        // ---- Health ------------------------------------------------------------
        CreateText("Health Label", panel.transform, "HEALTH",
            18, LabelColor, new Vector2(padding, -padding - 144f),
            new Vector2(contentWidth, 22f), TextAnchor.UpperLeft, false);

        healthValueText = CreateText("Health Value", panel.transform, "20 / 20",
            18, HealthColor, new Vector2(padding, -padding - 144f),
            new Vector2(contentWidth, 22f), TextAnchor.UpperRight, true);

        GameObject healthBar = CreateImageObject("Health Bar", panel.transform, solidSprite,
            new Color(0f, 0f, 0f, 0.55f), false);
        RectTransform barRect = healthBar.GetComponent<RectTransform>();
        barRect.anchorMin = new Vector2(0f, 1f);
        barRect.anchorMax = new Vector2(0f, 1f);
        barRect.pivot = new Vector2(0f, 1f);
        barRect.anchoredPosition = new Vector2(padding, -padding - 170f);
        barRect.sizeDelta = new Vector2(contentWidth, 16f);

        GameObject fill = CreateImageObject("Health Fill", healthBar.transform, solidSprite, HealthColor, false);
        RectTransform fillRect = fill.GetComponent<RectTransform>();
        fillRect.anchorMin = new Vector2(0f, 0f);
        fillRect.anchorMax = new Vector2(0f, 1f);
        fillRect.pivot = new Vector2(0f, 0.5f);
        fillRect.anchoredPosition = Vector2.zero;
        fillRect.sizeDelta = new Vector2(contentWidth, 0f);

        healthFill = fill.GetComponent<Image>();
        healthBarWidth = contentWidth;
    }

    /// <summary>
    /// Pushes the current GameState values into the widgets.
    /// </summary>
    private void Refresh()
    {
        if (boundState == null) return;

        if (sunlightValueText != null) sunlightValueText.text = boundState.Sunlight.ToString();
        if (coinValueText != null) coinValueText.text = boundState.Coins.ToString();

        if (healthValueText != null)
        {
            healthValueText.text = boundState.Health + " / " + boundState.MaxHealth;
        }

        if (healthFill != null)
        {
            float ratio = boundState.MaxHealth > 0
                ? Mathf.Clamp01((float)boundState.Health / boundState.MaxHealth)
                : 0f;

            healthFill.rectTransform.sizeDelta = new Vector2(healthBarWidth * ratio, 0f);
            healthFill.color = Color.Lerp(new Color(0.9f, 0.25f, 0.2f), HealthColor, ratio);
        }
    }

    // ------------------------------------------------------------------ helpers

    private Text CreateText(string name, Transform parent, string content, int fontSize, Color color,
                            Vector2 position, Vector2 size, TextAnchor anchor, bool bold)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Text text = go.GetComponent<Text>();
        text.font = uiFont;
        text.text = content;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = anchor;
        text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        text.supportRichText = false;

        return text;
    }

    private GameObject CreateImageObject(string name, Transform parent, Sprite sprite, Color color, bool sliced)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);

        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        image.raycastTarget = false;

        return go;
    }

    /// <summary>
    /// Picks an installed font for the English HUD; falls back to the built-in font.
    /// </summary>
    private static Font LoadFont()
    {
        string[] candidates =
        {
            "Segoe UI", "Arial", "Helvetica Neue", "Noto Sans", "Liberation Sans"
        };

        foreach (string candidate in candidates)
        {
            Font font = Font.CreateDynamicFontFromOSFont(candidate, 32);
            if (font != null)
            {
                return font;
            }
        }

        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    private static Sprite CreateRoundedSprite(int size, int radius)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "HUD Rounded Rect";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];
        float r = radius;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float px = x + 0.5f;
                float py = y + 0.5f;

                // Distance from the pixel to the nearest point of the inner rounded rect.
                float cx = Mathf.Clamp(px, r, size - r);
                float cy = Mathf.Clamp(py, r, size - r);
                float distance = Vector2.Distance(new Vector2(px, py), new Vector2(cx, cy));

                // 1 px soft edge for cheap anti-aliasing.
                float alpha = Mathf.Clamp01(r - distance + 0.5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();

        return Sprite.Create(
            texture,
            new Rect(0f, 0f, size, size),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(radius, radius, radius, radius));
    }

    private static Sprite CreateSolidSprite()
    {
        Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        texture.name = "HUD Solid";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[16];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Color32(255, 255, 255, 255);
        }

        texture.SetPixels32(pixels);
        texture.Apply();

        return Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 100f);
    }
}
