using UnityEngine;

/// <summary>
/// Supplies the shovel art and a matching hotbar icon.
///
/// The project already owns Assets/Model/shovel/shovel.fbx, so the asset is loaded
/// directly while working in the editor. A build cannot read the AssetDatabase, and
/// an arbitrary FBX outside a Resources folder cannot be loaded by path, so the
/// factory falls back to a primitive stand-in. Both paths go through the same
/// normalisation, which means every consumer gets a model that is centred on its
/// pivot and whose longest side equals the requested length in meters.
/// </summary>
public static class ShovelModelFactory
{
    /// <summary>FBX path used in the editor.</summary>
    public const string EditorAssetPath = "Assets/Model/shovel/shovel.fbx";

    /// <summary>Optional build-time fallback: a prefab named "Shovel" inside a Resources folder.</summary>
    public const string ResourcesPath = "Shovel";

    private static readonly Color WoodColor = new Color(0.56f, 0.36f, 0.19f, 1f);
    private static readonly Color SteelColor = new Color(0.68f, 0.71f, 0.75f, 1f);

    /// <summary>
    /// Returns a fresh root whose renderers form a shovel of <paramref name="length"/>
    /// meters, centred on the root origin.
    /// </summary>
    public static GameObject Create(float length)
    {
        GameObject root = new GameObject("Shovel Visual");

        GameObject source = LoadSource();
        GameObject model = source != null ? Object.Instantiate(source) : BuildPlaceholder();

        model.name = "Model";
        model.transform.SetParent(root.transform, false);

        StripColliders(model);
        Normalise(root, model, length);

        return root;
    }

    /// <summary>
    /// Combined world bounds of every visible renderer under <paramref name="root"/>.
    /// Particle / line effects are skipped because their bounds are usually huge.
    /// </summary>
    public static bool TryGetWorldBounds(GameObject root, out Bounds bounds)
    {
        bounds = new Bounds(root.transform.position, Vector3.zero);
        bool found = false;

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer renderer in renderers)
        {
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
            {
                continue;
            }

            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        return found;
    }

    /// <summary>
    /// Builds a simple 64 x 64 shovel icon for the hotbar slot. The shape is drawn in
    /// code so the slot does not depend on an imported sprite.
    /// </summary>
    public static Sprite CreateIconSprite(int size = 96)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.name = "Shovel Icon";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // Normalised coordinates with (0,0) at the bottom-left corner.
                float u = (x + 0.5f) / size;
                float v = (y + 0.5f) / size;

                // Handle: a thick diagonal shaft from the top-right down to the blade.
                float handle = DistanceToSegment(new Vector2(u, v),
                    new Vector2(0.72f, 0.94f), new Vector2(0.36f, 0.34f));
                float handleCoverage = Mathf.Clamp01(0.055f - handle + 0.004f);

                // Blade: a rounded rectangle that widens toward the bottom edge.
                float bladeCoverage = BladeCoverage(u, v);

                Color color = Color.clear;
                float alpha = 0f;

                if (handleCoverage > 0f)
                {
                    color = WoodColor;
                    alpha = handleCoverage;
                }

                if (bladeCoverage > alpha)
                {
                    color = SteelColor;
                    alpha = bladeCoverage;
                }

                // Dark rim so the icon separates from the slot background.
                if (alpha > 0f && alpha < 1f)
                {
                    color = Color.Lerp(new Color(0.08f, 0.07f, 0.06f, 1f), color, alpha);
                }

                pixels[y * size + x] = new Color32(
                    (byte)(color.r * 255f), (byte)(color.g * 255f),
                    (byte)(color.b * 255f), (byte)(Mathf.Clamp01(alpha) * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();

        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    // -------------------------------------------------------------------- source

    private static GameObject LoadSource()
    {
#if UNITY_EDITOR
        GameObject asset = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(EditorAssetPath);
        if (asset != null) return asset;

        Debug.LogWarning("[Shovel] Could not load " + EditorAssetPath + ", using a primitive stand-in.");
#endif
        return Resources.Load<GameObject>(ResourcesPath);
    }

    /// <summary>
    /// Scales the model so its longest side equals the requested length, then moves it
    /// so its bounding-box centre sits on the root origin. Every caller (world pickup,
    /// first-person viewmodel) can therefore treat the root as "the middle of the shovel".
    /// </summary>
    private static void Normalise(GameObject root, GameObject model, float length)
    {
        if (!TryGetWorldBounds(root, out Bounds bounds)) return;

        float longest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
        if (longest <= 0.0001f) return;

        float factor = length / longest;
        model.transform.localScale *= factor;
        model.transform.localPosition = -bounds.center * factor;
    }

    private static void StripColliders(GameObject root)
    {
        Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
        foreach (Collider collider in colliders)
        {
            // Disable first: Destroy only takes effect at the end of the frame, and a
            // collider that is still enabled would make the pickup skip fitting its own.
            collider.enabled = false;
            Object.Destroy(collider);
        }
    }

    // ----------------------------------------------------------------- fallback

    private static GameObject BuildPlaceholder()
    {
        GameObject root = new GameObject("Shovel Placeholder");

        GameObject handle = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        handle.name = "Handle";
        handle.transform.SetParent(root.transform, false);
        handle.transform.localPosition = new Vector3(0f, 0.42f, 0f);
        handle.transform.localScale = new Vector3(0.05f, 0.5f, 0.05f);
        Tint(handle, WoodColor);

        GameObject blade = GameObject.CreatePrimitive(PrimitiveType.Cube);
        blade.name = "Blade";
        blade.transform.SetParent(root.transform, false);
        blade.transform.localPosition = new Vector3(0f, -0.18f, 0f);
        blade.transform.localScale = new Vector3(0.3f, 0.34f, 0.035f);
        Tint(blade, SteelColor);

        GameObject grip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        grip.name = "Grip";
        grip.transform.SetParent(root.transform, false);
        grip.transform.localPosition = new Vector3(0f, 0.9f, 0f);
        grip.transform.localScale = new Vector3(0.2f, 0.05f, 0.05f);
        Tint(grip, WoodColor);

        return root;
    }

    private static void Tint(GameObject target, Color color)
    {
        Renderer renderer = target.GetComponent<Renderer>();
        if (renderer == null) return;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        Material material = new Material(shader);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);

        renderer.sharedMaterial = material;
    }

    // --------------------------------------------------------------------- icon

    private static float BladeCoverage(float u, float v)
    {
        // v goes 0 (bottom) to 1 (top); the blade occupies the lower third.
        float top = 0.36f;
        float bottom = 0.06f;
        if (v > top || v < bottom) return 0f;

        float t = Mathf.InverseLerp(top, bottom, v);
        float halfWidth = Mathf.Lerp(0.085f, 0.16f, t);
        float centreX = Mathf.Lerp(0.38f, 0.34f, t);

        float dx = Mathf.Abs(u - centreX);
        float coverage = Mathf.Clamp01(halfWidth - dx + 0.004f);

        // Slight rounding at the very bottom.
        if (v < bottom + 0.035f)
        {
            float corner = Mathf.Clamp01((v - bottom) / 0.035f);
            coverage *= Mathf.Lerp(0.35f, 1f, corner);
        }

        return coverage;
    }

    private static float DistanceToSegment(Vector2 point, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lengthSquared = ab.sqrMagnitude;
        if (lengthSquared <= 0.000001f) return Vector2.Distance(point, a);

        float t = Mathf.Clamp01(Vector2.Dot(point - a, ab) / lengthSquared);
        return Vector2.Distance(point, a + ab * t);
    }
}
