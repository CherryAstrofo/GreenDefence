using UnityEngine;

/// <summary>
/// Procedural art for the shop, so the feature needs no imported sprite.
///
/// The only piece today is the flowerpot icon that fills the hotbar slot and the
/// price panel: a terracotta pot with a darker rim and a soil ellipse, drawn into a
/// texture once and cached.
/// </summary>
public static class ShopArt
{
    private static Sprite flowerpotIcon;

    /// <summary>Small pot icon, cached after the first request.</summary>
    public static Sprite FlowerpotIcon
    {
        get
        {
            if (flowerpotIcon == null) flowerpotIcon = CreateFlowerpotIcon(96);
            return flowerpotIcon;
        }
    }

    private static Sprite CreateFlowerpotIcon(int size)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "Flowerpot Icon";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];

        Color potColor = new Color(0.76f, 0.45f, 0.30f, 1f);
        Color rimColor = new Color(0.61f, 0.34f, 0.22f, 1f);
        Color soilColor = new Color(0.22f, 0.15f, 0.11f, 1f);

        float px = 1f / size;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float u = (x + 0.5f) / size;
                float v = (y + 0.5f) / size;

                // Body: a trapezoid that narrows towards the bottom.
                float bodyTop = 0.70f;
                float bodyBottom = 0.10f;
                float vMask = Mathf.Clamp01((v - bodyBottom) / px + 0.5f)
                              * Mathf.Clamp01((bodyTop - v) / px + 0.5f);

                float bodyT = Mathf.InverseLerp(bodyBottom, bodyTop, v);
                float bodyHalf = Mathf.Lerp(0.235f, 0.305f, bodyT);
                float bodyCoverage = vMask * Mathf.Clamp01((bodyHalf - Mathf.Abs(u - 0.5f)) / px + 0.5f);

                // Rim: a slightly wider band across the top.
                float rimCoverage = 0f;
                if (v >= 0.665f && v <= 0.805f)
                {
                    rimCoverage = Mathf.Clamp01((0.335f - Mathf.Abs(u - 0.5f)) / px + 0.5f);
                }

                // Soil: a flat ellipse seen from the front, sitting inside the rim.
                float soilX = (u - 0.5f) / 0.275f;
                float soilY = (v - 0.752f) / 0.042f;
                float soilDistance = Mathf.Sqrt(soilX * soilX + soilY * soilY);
                float soilCoverage = Mathf.Clamp01((1f - soilDistance) * 6f);

                Color color = Color.clear;

                color = Composite(color, potColor, bodyCoverage);
                color = Composite(color, rimColor, rimCoverage);
                color = Composite(color, soilColor, soilCoverage);

                pixels[y * size + x] = color;
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();

        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    /// <summary>Standard "source over destination" blend with an extra coverage alpha.</summary>
    private static Color Composite(Color destination, Color source, float coverage)
    {
        if (coverage <= 0f) return destination;

        coverage = Mathf.Clamp01(coverage);
        float alpha = coverage + destination.a * (1f - coverage);

        if (alpha <= 0.0001f) return Color.clear;

        Color result;
        result.r = (source.r * coverage + destination.r * destination.a * (1f - coverage)) / alpha;
        result.g = (source.g * coverage + destination.g * destination.a * (1f - coverage)) / alpha;
        result.b = (source.b * coverage + destination.b * destination.a * (1f - coverage)) / alpha;
        result.a = alpha;
        return result;
    }
}
