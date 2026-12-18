using UnityEngine;

/// <summary>
/// Procedural icons for the hotbar slots, so the seed bar needs no imported sprites.
///
/// Every icon is painted once into a 128 x 128 texture with a tiny software rasteriser
/// (circle / rotated ellipse / rounded box / triangle coverage) and cached forever.
/// Shapes are kept bold on purpose: a slot only shows them at ~56 px, so detail below
/// that size would just turn into noise.
/// </summary>
public static class HotbarArt
{
    private const int Size = 128;

    private static Sprite shovelIcon;
    private static Sprite sunflowerIcon;
    private static Sprite peashooterIcon;
    private static Sprite wallnutIcon;
    private static Sprite chomperIcon;
    private static Sprite leafIcon;

    /// <summary>Shovel icon for the tool slot.</summary>
    public static Sprite ShovelIcon
    {
        get
        {
            if (shovelIcon == null) shovelIcon = Render("Shovel Icon", PaintShovel);
            return shovelIcon;
        }
    }

    public static Sprite SunflowerIcon
    {
        get
        {
            if (sunflowerIcon == null) sunflowerIcon = Render("Sunflower Icon", PaintSunflower);
            return sunflowerIcon;
        }
    }

    public static Sprite PeashooterIcon
    {
        get
        {
            if (peashooterIcon == null) peashooterIcon = Render("Peashooter Icon", PaintPeashooter);
            return peashooterIcon;
        }
    }

    public static Sprite WallnutIcon
    {
        get
        {
            if (wallnutIcon == null) wallnutIcon = Render("Wallnut Icon", PaintWallnut);
            return wallnutIcon;
        }
    }

    public static Sprite ChomperIcon
    {
        get
        {
            if (chomperIcon == null) chomperIcon = Render("Chomper Icon", PaintChomper);
            return chomperIcon;
        }
    }

    /// <summary>Fallback leaf, used when a packet names a plant we have no art for.</summary>
    public static Sprite LeafIcon
    {
        get
        {
            if (leafIcon == null) leafIcon = Render("Leaf Icon", PaintLeaf);
            return leafIcon;
        }
    }

    /// <summary>
    /// Picks an icon from the packet label / prefab name. Matching is tolerant: case,
    /// spaces, underscores and hyphens are ignored, and Chinese names are accepted too.
    /// </summary>
    public static Sprite ForPlantName(string displayName, string prefabName)
    {
        string key = Normalise(displayName) + "|" + Normalise(prefabName);

        if (key.Contains("chomper") || key.Contains("大嘴") || key.Contains("食人")) return ChomperIcon;
        if (key.Contains("wallnut") || key.Contains("坚果") || key.Contains("核桃")) return WallnutIcon;
        if (key.Contains("sunflower") || key.Contains("向日葵") || key.Contains("葵花")) return SunflowerIcon;
        if (key.Contains("pea") || key.Contains("豌豆") || key.Contains("射手")) return PeashooterIcon;

        return LeafIcon;
    }

    private static string Normalise(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;

        System.Text.StringBuilder builder = new System.Text.StringBuilder(value.Length);
        foreach (char character in value.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(character)) builder.Append(character);
        }

        return builder.ToString();
    }

    // ------------------------------------------------------------------ raster core

    private delegate Color Paint(float u, float v);

    private static Sprite Render(string textureName, Paint paint)
    {
        Texture2D texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        texture.name = textureName;
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[Size * Size];
        float step = 1f / Size;

        for (int y = 0; y < Size; y++)
        {
            float v = (y + 0.5f) * step;
            int row = y * Size;

            for (int x = 0; x < Size; x++)
            {
                pixels[row + x] = paint((x + 0.5f) * step, v);
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();

        return Sprite.Create(texture, new Rect(0f, 0f, Size, Size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Color C(float r, float g, float b)
    {
        return new Color(r, g, b, 1f);
    }

    private static Color C(float r, float g, float b, float a)
    {
        return new Color(r, g, b, a);
    }

    /// <summary>Source-over blend; the colour alpha and the shape coverage both count as opacity.</summary>
    private static Color Over(Color destination, Color source, float coverage)
    {
        coverage = Mathf.Clamp01(coverage) * source.a;
        if (coverage <= 0f) return destination;

        float alpha = coverage + destination.a * (1f - coverage);
        if (alpha <= 0.0001f) return Color.clear;

        Color result;
        result.r = (source.r * coverage + destination.r * destination.a * (1f - coverage)) / alpha;
        result.g = (source.g * coverage + destination.g * destination.a * (1f - coverage)) / alpha;
        result.b = (source.b * coverage + destination.b * destination.a * (1f - coverage)) / alpha;
        result.a = alpha;
        return result;
    }

    private static float Circle(float u, float v, float cx, float cy, float radius)
    {
        float dx = u - cx;
        float dy = v - cy;
        float distance = Mathf.Sqrt(dx * dx + dy * dy);
        return Mathf.Clamp01((radius - distance) * Size + 0.5f);
    }

    private static float Ellipse(float u, float v, float cx, float cy, float rx, float ry, float degrees)
    {
        float radians = -degrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(radians);
        float sin = Mathf.Sin(radians);

        float dx = u - cx;
        float dy = v - cy;
        float x = dx * cos - dy * sin;
        float y = dx * sin + dy * cos;

        float distance = Mathf.Sqrt((x * x) / (rx * rx) + (y * y) / (ry * ry));
        return Mathf.Clamp01((1f - distance) * Mathf.Min(rx, ry) * Size + 0.5f);
    }

    private static float Box(float u, float v, float cx, float cy,
        float halfWidth, float halfHeight, float radius, float degrees)
    {
        float radians = -degrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(radians);
        float sin = Mathf.Sin(radians);

        float dx = u - cx;
        float dy = v - cy;
        float x = Mathf.Abs(dx * cos - dy * sin);
        float y = Mathf.Abs(dx * sin + dy * cos);

        float qx = x - (halfWidth - radius);
        float qy = y - (halfHeight - radius);

        float outsideX = Mathf.Max(qx, 0f);
        float outsideY = Mathf.Max(qy, 0f);
        float outside = Mathf.Sqrt(outsideX * outsideX + outsideY * outsideY);
        float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);

        float distance = outside + inside - radius;
        return Mathf.Clamp01(-distance * Size + 0.5f);
    }

    private static float Triangle(float u, float v,
        float ax, float ay, float bx, float by, float cx, float cy)
    {
        // Accept either winding so callers can list points clockwise or counter-clockwise.
        float area = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
        if (area < 0f)
        {
            float swapX = bx, swapY = by;
            bx = cx;
            by = cy;
            cx = swapX;
            cy = swapY;
        }

        float d0 = Edge(u, v, ax, ay, bx, by);
        float d1 = Edge(u, v, bx, by, cx, cy);
        float d2 = Edge(u, v, cx, cy, ax, ay);
        float distance = Mathf.Min(d0, Mathf.Min(d1, d2));

        return Mathf.Clamp01(distance * Size + 0.5f);
    }

    private static float Edge(float px, float py, float ax, float ay, float bx, float by)
    {
        float ex = bx - ax;
        float ey = by - ay;
        float length = Mathf.Sqrt(ex * ex + ey * ey);
        if (length <= 0.000001f) return 0f;

        return ((px - ax) * -ey + (py - ay) * ex) / length;
    }

    // --------------------------------------------------------------------- shovel

    private static Color PaintShovel(float u, float v)
    {
        Color woodDark = C(0.34f, 0.20f, 0.09f);
        Color wood = C(0.58f, 0.36f, 0.18f);
        Color woodLight = C(0.71f, 0.48f, 0.27f);
        Color steelDark = C(0.36f, 0.41f, 0.47f);
        Color steel = C(0.72f, 0.76f, 0.81f);
        Color steelLight = C(0.91f, 0.94f, 0.97f);

        Color c = Color.clear;

        // Shaft: one long rotated capsule from the blade up to the grip.
        c = Over(c, woodDark, Box(u, v, 0.545f, 0.640f, 0.360f, 0.045f, 0.040f, 59f));
        c = Over(c, wood, Box(u, v, 0.545f, 0.640f, 0.348f, 0.033f, 0.030f, 59f));
        c = Over(c, woodLight, Box(u, v, 0.578f, 0.690f, 0.300f, 0.009f, 0.009f, 59f));

        // T-grip at the top end, perpendicular to the shaft.
        c = Over(c, woodDark, Box(u, v, 0.735f, 0.930f, 0.080f, 0.042f, 0.030f, -31f));
        c = Over(c, wood, Box(u, v, 0.735f, 0.930f, 0.068f, 0.031f, 0.024f, -31f));
        c = Over(c, woodLight, Box(u, v, 0.735f, 0.938f, 0.055f, 0.008f, 0.008f, -31f));

        // Steel collar where the shaft enters the blade.
        c = Over(c, steelDark, Box(u, v, 0.395f, 0.350f, 0.048f, 0.040f, 0.030f, 59f));
        c = Over(c, steel, Box(u, v, 0.395f, 0.350f, 0.040f, 0.032f, 0.022f, 59f));

        // Blade: a spade-shaped head, dark rim first then the lighter face.
        c = Over(c, steelDark, Circle(u, v, 0.315f, 0.190f, 0.158f));
        c = Over(c, steelDark, Box(u, v, 0.325f, 0.275f, 0.135f, 0.100f, 0.050f, 0f));
        c = Over(c, steel, Circle(u, v, 0.315f, 0.190f, 0.144f));
        c = Over(c, steel, Box(u, v, 0.325f, 0.275f, 0.122f, 0.092f, 0.042f, 0f));
        c = Over(c, steelLight, Box(u, v, 0.298f, 0.235f, 0.030f, 0.080f, 0.028f, 0f));

        return c;
    }

    // ------------------------------------------------------------------ sunflower

    private static Color PaintSunflower(float u, float v)
    {
        Color stem = C(0.27f, 0.50f, 0.17f);
        Color leaf = C(0.36f, 0.63f, 0.22f);
        Color petalEdge = C(0.82f, 0.52f, 0.06f);
        Color petal = C(1f, 0.80f, 0.20f);
        Color faceDark = C(0.34f, 0.20f, 0.06f);
        Color face = C(0.60f, 0.37f, 0.12f);
        Color faceLight = C(0.76f, 0.50f, 0.18f);

        Color c = Color.clear;

        c = Over(c, stem, Box(u, v, 0.500f, 0.190f, 0.036f, 0.190f, 0.030f, 0f));
        c = Over(c, leaf, Ellipse(u, v, 0.340f, 0.200f, 0.130f, 0.058f, -22f));
        c = Over(c, leaf, Ellipse(u, v, 0.665f, 0.140f, 0.118f, 0.052f, 18f));

        for (int i = 0; i < 12; i++)
        {
            float degrees = i * 30f;
            float radians = degrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);

            float edgeX = 0.500f + cos * 0.207f;
            float edgeY = 0.625f + sin * 0.207f;
            c = Over(c, petalEdge, Ellipse(u, v, edgeX, edgeY, 0.098f, 0.060f, degrees));

            float faceX = 0.500f + cos * 0.214f;
            float faceY = 0.625f + sin * 0.214f;
            c = Over(c, petal, Ellipse(u, v, faceX, faceY, 0.080f, 0.047f, degrees));
        }

        c = Over(c, faceDark, Circle(u, v, 0.500f, 0.625f, 0.152f));
        c = Over(c, face, Circle(u, v, 0.500f, 0.628f, 0.136f));
        c = Over(c, faceLight, Circle(u, v, 0.465f, 0.665f, 0.090f));

        Color ink = C(0.14f, 0.08f, 0.03f);
        c = Over(c, ink, Circle(u, v, 0.452f, 0.655f, 0.026f));
        c = Over(c, ink, Circle(u, v, 0.548f, 0.655f, 0.026f));
        c = Over(c, C(1f, 1f, 1f, 0.9f), Circle(u, v, 0.444f, 0.666f, 0.008f));
        c = Over(c, C(1f, 1f, 1f, 0.9f), Circle(u, v, 0.540f, 0.666f, 0.008f));

        // Smile: a dark ellipse whose upper half is covered by the cheek colour.
        c = Over(c, ink, Ellipse(u, v, 0.500f, 0.598f, 0.055f, 0.027f, 0f));
        c = Over(c, face, Ellipse(u, v, 0.500f, 0.612f, 0.058f, 0.026f, 0f));

        return c;
    }

    // ------------------------------------------------------------------ peashooter

    private static Color PaintPeashooter(float u, float v)
    {
        Color stem = C(0.22f, 0.48f, 0.15f);
        Color leaf = C(0.34f, 0.62f, 0.20f);
        Color headDark = C(0.17f, 0.45f, 0.13f);
        Color head = C(0.37f, 0.71f, 0.23f);
        Color highlight = C(0.60f, 0.87f, 0.42f);

        Color c = Color.clear;

        c = Over(c, stem, Box(u, v, 0.470f, 0.190f, 0.045f, 0.165f, 0.030f, 0f));
        c = Over(c, leaf, Ellipse(u, v, 0.330f, 0.170f, 0.115f, 0.052f, -18f));
        c = Over(c, leaf, Ellipse(u, v, 0.630f, 0.130f, 0.100f, 0.045f, 12f));

        // Head, with the darker circle offset down so the bottom rim reads as shadow.
        c = Over(c, headDark, Circle(u, v, 0.440f, 0.615f, 0.215f));
        c = Over(c, head, Circle(u, v, 0.440f, 0.645f, 0.196f));

        // Barrel and muzzle.
        c = Over(c, headDark, Box(u, v, 0.700f, 0.625f, 0.145f, 0.062f, 0.055f, 0f));
        c = Over(c, head, Box(u, v, 0.700f, 0.635f, 0.135f, 0.052f, 0.045f, 0f));
        c = Over(c, highlight, Box(u, v, 0.680f, 0.666f, 0.100f, 0.011f, 0.010f, 0f));
        c = Over(c, C(0.10f, 0.28f, 0.09f), Circle(u, v, 0.845f, 0.628f, 0.063f));
        c = Over(c, C(0.05f, 0.15f, 0.05f), Circle(u, v, 0.848f, 0.628f, 0.045f));

        // Eye.
        c = Over(c, C(1f, 1f, 1f), Circle(u, v, 0.505f, 0.712f, 0.036f));
        c = Over(c, C(0.09f, 0.13f, 0.05f), Circle(u, v, 0.510f, 0.708f, 0.018f));
        c = Over(c, C(1f, 1f, 1f, 0.9f), Circle(u, v, 0.497f, 0.723f, 0.008f));

        c = Over(c, C(1f, 1f, 1f, 0.30f), Ellipse(u, v, 0.400f, 0.735f, 0.050f, 0.028f, -25f));

        return c;
    }

    // --------------------------------------------------------------------- wallnut

    private static Color PaintWallnut(float u, float v)
    {
        Color shellDark = C(0.34f, 0.20f, 0.08f);
        Color shell = C(0.62f, 0.42f, 0.22f);
        Color shellLight = C(0.77f, 0.57f, 0.34f);
        Color ink = C(0.18f, 0.10f, 0.04f);

        Color c = Color.clear;

        c = Over(c, shellDark, Ellipse(u, v, 0.500f, 0.460f, 0.258f, 0.338f, 0f));
        c = Over(c, shell, Ellipse(u, v, 0.500f, 0.468f, 0.238f, 0.318f, 0f));
        c = Over(c, shellLight, Ellipse(u, v, 0.470f, 0.600f, 0.150f, 0.150f, -12f));
        c = Over(c, C(0.34f, 0.20f, 0.08f, 0.22f), Ellipse(u, v, 0.520f, 0.300f, 0.195f, 0.130f, 0f));

        c = Over(c, ink, Ellipse(u, v, 0.432f, 0.535f, 0.030f, 0.043f, 0f));
        c = Over(c, ink, Ellipse(u, v, 0.568f, 0.535f, 0.030f, 0.043f, 0f));
        c = Over(c, C(1f, 1f, 1f, 0.85f), Circle(u, v, 0.424f, 0.548f, 0.009f));
        c = Over(c, C(1f, 1f, 1f, 0.85f), Circle(u, v, 0.560f, 0.548f, 0.009f));

        c = Over(c, ink, Box(u, v, 0.425f, 0.590f, 0.046f, 0.010f, 0.008f, 18f));
        c = Over(c, ink, Box(u, v, 0.575f, 0.590f, 0.046f, 0.010f, 0.008f, -18f));
        c = Over(c, ink, Box(u, v, 0.500f, 0.372f, 0.042f, 0.011f, 0.010f, 0f));

        // A short crack on the right shoulder.
        c = Over(c, shellDark, Box(u, v, 0.672f, 0.575f, 0.026f, 0.008f, 0.006f, 70f));
        c = Over(c, shellDark, Box(u, v, 0.645f, 0.505f, 0.026f, 0.008f, 0.006f, 118f));
        c = Over(c, shellDark, Box(u, v, 0.672f, 0.438f, 0.022f, 0.008f, 0.006f, 70f));

        return c;
    }

    // ---------------------------------------------------------------------- chomper

    private static Color PaintChomper(float u, float v)
    {
        Color stem = C(0.23f, 0.50f, 0.16f);
        Color leaf = C(0.36f, 0.66f, 0.22f);
        Color headDark = C(0.31f, 0.14f, 0.43f);
        Color head = C(0.56f, 0.32f, 0.72f);
        Color headLight = C(0.71f, 0.48f, 0.84f);
        Color mouth = C(0.09f, 0.03f, 0.14f);
        Color tongue = C(0.86f, 0.36f, 0.56f);
        Color tooth = C(0.97f, 0.97f, 0.92f);

        Color c = Color.clear;

        c = Over(c, stem, Box(u, v, 0.440f, 0.160f, 0.045f, 0.165f, 0.030f, 0f));
        c = Over(c, leaf, Ellipse(u, v, 0.300f, 0.140f, 0.115f, 0.050f, -16f));
        c = Over(c, leaf, Ellipse(u, v, 0.600f, 0.110f, 0.100f, 0.045f, 10f));

        c = Over(c, headDark, Ellipse(u, v, 0.440f, 0.565f, 0.248f, 0.258f, 0f));
        c = Over(c, head, Ellipse(u, v, 0.440f, 0.575f, 0.230f, 0.240f, 0f));

        c = Over(c, headLight, Circle(u, v, 0.355f, 0.665f, 0.028f));
        c = Over(c, headLight, Circle(u, v, 0.312f, 0.585f, 0.022f));
        c = Over(c, headLight, Circle(u, v, 0.375f, 0.490f, 0.020f));

        // Mouth: a dark cavity with a tongue and two rows of teeth.
        c = Over(c, headDark, Ellipse(u, v, 0.550f, 0.515f, 0.150f, 0.148f, 0f));
        c = Over(c, mouth, Ellipse(u, v, 0.550f, 0.515f, 0.140f, 0.138f, 0f));
        c = Over(c, tongue, Ellipse(u, v, 0.545f, 0.455f, 0.088f, 0.038f, 0f));

        c = Over(c, tooth, Triangle(u, v, 0.475f, 0.645f, 0.535f, 0.645f, 0.505f, 0.592f));
        c = Over(c, tooth, Triangle(u, v, 0.545f, 0.645f, 0.605f, 0.645f, 0.575f, 0.592f));
        c = Over(c, tooth, Triangle(u, v, 0.610f, 0.642f, 0.665f, 0.642f, 0.638f, 0.596f));

        c = Over(c, tooth, Triangle(u, v, 0.505f, 0.385f, 0.565f, 0.385f, 0.535f, 0.440f));
        c = Over(c, tooth, Triangle(u, v, 0.575f, 0.385f, 0.635f, 0.385f, 0.605f, 0.435f));

        c = Over(c, C(1f, 1f, 1f), Circle(u, v, 0.375f, 0.665f, 0.042f));
        c = Over(c, C(0.09f, 0.07f, 0.11f), Circle(u, v, 0.380f, 0.660f, 0.021f));
        c = Over(c, headDark, Box(u, v, 0.365f, 0.715f, 0.050f, 0.011f, 0.009f, -14f));

        return c;
    }

    // ------------------------------------------------------------------- fallback

    private static Color PaintLeaf(float u, float v)
    {
        Color stem = C(0.26f, 0.48f, 0.17f);
        Color leaf = C(0.36f, 0.65f, 0.22f);
        Color leafLight = C(0.55f, 0.80f, 0.36f);

        Color c = Color.clear;

        c = Over(c, stem, Box(u, v, 0.500f, 0.300f, 0.030f, 0.220f, 0.025f, 0f));
        c = Over(c, leaf, Ellipse(u, v, 0.440f, 0.610f, 0.230f, 0.105f, 38f));
        c = Over(c, leaf, Ellipse(u, v, 0.560f, 0.560f, 0.220f, 0.098f, -34f));
        c = Over(c, leafLight, Ellipse(u, v, 0.420f, 0.640f, 0.140f, 0.045f, 38f));
        c = Over(c, leafLight, Ellipse(u, v, 0.575f, 0.590f, 0.130f, 0.040f, -34f));

        return c;
    }
}
