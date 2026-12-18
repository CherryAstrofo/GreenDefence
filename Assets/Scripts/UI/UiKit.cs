using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shared helpers for the runtime-built UI: one cached font, two cached sprites and
/// the text/image factories. Every panel in this project is created from code, so no
/// imported font, sprite or TextMeshPro asset is required.
/// </summary>
public static class UiKit
{
    private static bool fontInitialized;
    private static Font cachedFont;

    private static Sprite roundedSprite;
    private static Sprite solidSprite;
    private static Sprite circleSprite;

    public static Font Font
    {
        get
        {
            EnsureFont();
            return cachedFont;
        }
    }

    public static Sprite RoundedSprite
    {
        get
        {
            if (roundedSprite == null) roundedSprite = CreateRoundedSprite(64, 14);
            return roundedSprite;
        }
    }

    public static Sprite SolidSprite
    {
        get
        {
            if (solidSprite == null) solidSprite = CreateSolidSprite();
            return solidSprite;
        }
    }

    /// <summary>White disc with a soft edge, tinted by the Image colour when used.</summary>
    public static Sprite CircleSprite
    {
        get
        {
            if (circleSprite == null) circleSprite = CreateCircleSprite(96);
            return circleSprite;
        }
    }

    /// <summary>
    /// Creates a Text with a centred anchor by default; callers adjust the RectTransform
    /// when they need a different corner.
    /// </summary>
    public static Text CreateText(Transform parent, string name, string content, int fontSize,
                                  Color color, TextAnchor alignment, bool bold = false)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(200f, 40f);

        Text text = go.GetComponent<Text>();
        text.font = Font;
        text.text = content;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = alignment;
        text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        text.supportRichText = false;

        return text;
    }

    public static Image CreateImage(Transform parent, string name, Sprite sprite, Color color, bool sliced)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);

        Image image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.color = color;
        image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
        image.raycastTarget = false;

        return image;
    }

    private static void EnsureFont()
    {
        if (fontInitialized) return;
        fontInitialized = true;

        string[] candidates =
        {
            "Segoe UI", "Arial", "Helvetica Neue", "Noto Sans", "Liberation Sans"
        };

        foreach (string candidate in candidates)
        {
            Font font = Font.CreateDynamicFontFromOSFont(candidate, 32);
            if (font != null)
            {
                cachedFont = font;
                return;
            }
        }

        cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    private static Sprite CreateRoundedSprite(int size, int radius)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "UI Rounded Rect";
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

                float cx = Mathf.Clamp(px, r, size - r);
                float cy = Mathf.Clamp(py, r, size - r);
                float distance = Vector2.Distance(new Vector2(px, py), new Vector2(cx, cy));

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
        texture.name = "UI Solid";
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

    /// <summary>
    /// White circle with a one-pixel anti-aliased rim. Coloured per Image, which lets
    /// callers stack two discs into a coin without a dedicated sprite asset.
    /// </summary>
    private static Sprite CreateCircleSprite(int size)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "UI Circle";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];

        float half = (size - 1) * 0.5f;
        float radius = half - 0.75f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - half;
                float dy = y - half;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);

                float alpha = Mathf.Clamp01(radius - distance + 0.75f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();

        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }
}
