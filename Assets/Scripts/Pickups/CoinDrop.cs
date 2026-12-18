using System.Collections;
using UnityEngine;

/// <summary>
/// Run-time coin drop for killed zombies.
///
/// There is no coin prefab and no texture asset: the coin is a built-in quad carrying a
/// circular gold texture painted in code, so a drop costs one draw call and needs no
/// scene or project setup.
///
/// Flow:
///   1. <see cref="TryDrop"/> rolls the drop chance.
///   2. A coin is created above the zombie's head, yaw-facing the player.
///   3. It pops out, spins around its vertical axis for about a second, then shrinks away.
///   4. The value is credited to <see cref="GameState"/> as soon as the spin ends, which
///      refreshes the HUD through GameState.Changed.
/// </summary>
public static class CoinDrop
{
    private const int TextureSize = 128;

    /// <summary>One material shared by every coin; the texture is painted once.</summary>
    private static Material sharedMaterial;

    /// <summary>
    /// Rolls <paramref name="chance"/> (0..1) and spawns a coin above
    /// <paramref name="headPosition"/>. Returns true when a coin was actually dropped.
    /// </summary>
    public static bool TryDrop(Vector3 headPosition, float chance, int amount)
    {
        if (amount <= 0) return false;
        if (chance <= 0f) return false;

        // chance >= 1 always drops, which keeps a "guaranteed" test drop cheap.
        if (chance < 1f && Random.value >= chance) return false;

        Spawn(headPosition, amount);
        return true;
    }

    /// <summary>Builds the coin object. Always drops, used by <see cref="TryDrop"/>.</summary>
    private static void Spawn(Vector3 headPosition, int amount)
    {
        GameObject root = new GameObject("Coin Drop");
        root.transform.position = headPosition;

        GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Quad);
        disc.name = "Coin Disc";

        // The quad must never block the aim ray the shovel casts.
        Collider collider = disc.GetComponent<Collider>();
        if (collider != null)
        {
            collider.enabled = false;
            Object.Destroy(collider);
        }

        MeshRenderer renderer = disc.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = GetMaterial();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        const float diameter = 0.46f;
        disc.transform.SetParent(root.transform, false);
        disc.transform.localPosition = Vector3.zero;
        disc.transform.localScale = new Vector3(diameter, diameter, 1f);

        CoinDropAnimation animation = root.AddComponent<CoinDropAnimation>();
        animation.Init(amount);
    }

    // ------------------------------------------------------------------ animation

    /// <summary>
    /// Spins, then pays out. Unscaled time is used so the coin still finishes while the
    /// game is paused on game over, exactly like the zombie death animation.
    /// </summary>
    private sealed class CoinDropAnimation : MonoBehaviour
    {
        private const float SpinDuration = 1.05f;
        private const float ShrinkDuration = 0.16f;
        private const float RiseHeight = 0.34f;
        private const float SpinTurns = 2f;

        private int amount;
        private Camera viewCamera;

        public void Init(int coinAmount)
        {
            amount = Mathf.Max(1, coinAmount);
        }

        private void Start()
        {
            StartCoroutine(Run());
        }

        private IEnumerator Run()
        {
            viewCamera = Camera.main;

            Vector3 origin = transform.position;
            transform.localScale = Vector3.zero;

            // A small gold puff sells the "something dropped" moment.
            BurstEffect.Spawn(origin, 8, new Color(1f, 0.86f, 0.36f, 1f), 0.7f, 1.7f);

            float elapsed = 0f;

            while (elapsed < SpinDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / SpinDuration);

                // Pop out of the head in the first 15 %, then hold at full size.
                float scale = t < 0.15f ? EaseOutBack(t / 0.15f) : 1f;

                transform.localScale = Vector3.one * scale;
                transform.position = origin + Vector3.up * (RiseHeight * EaseOutCubic(t));

                // Yaw towards the player, plus the spin around the coin's own vertical axis.
                transform.rotation = Quaternion.Euler(0f, GetYawToCamera() + 360f * SpinTurns * t, 0f);

                yield return null;
            }

            // Pay out once the spin has finished; the HUD refreshes through GameState.Changed.
            GameState.Instance.AddCoins(amount);

            float shrinkElapsed = 0f;
            Vector3 endPosition = transform.position;

            while (shrinkElapsed < ShrinkDuration)
            {
                shrinkElapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(shrinkElapsed / ShrinkDuration);

                // Accelerating shrink: the coin is pulled into the counter, not faded out.
                transform.localScale = Vector3.one * (1f - t * t);
                transform.position = endPosition;

                yield return null;
            }

            Destroy(gameObject);
        }

        /// <summary>Yaw that turns the quad towards the camera, flattened to the ground plane.</summary>
        private float GetYawToCamera()
        {
            if (viewCamera == null) return 0f;

            Vector3 toCamera = viewCamera.transform.position - transform.position;
            toCamera.y = 0f;

            if (toCamera.sqrMagnitude < 0.0001f) return transform.eulerAngles.y;

            return Quaternion.LookRotation(toCamera).eulerAngles.y;
        }

        private static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float inverse = 1f - t;
            return 1f - inverse * inverse * inverse;
        }

        private static float EaseOutBack(float t)
        {
            const float overshoot = 1.70158f;
            t = Mathf.Clamp01(t) - 1f;
            return 1f + (overshoot + 1f) * t * t * t + overshoot * t * t;
        }
    }

    // -------------------------------------------------------------------- material

    private static Material GetMaterial()
    {
        if (sharedMaterial != null) return sharedMaterial;

        Shader shader = Shader.Find("Sprites/Default");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Texture");

        if (shader == null)
        {
            Debug.LogError("[CoinDrop] No unlit shader found; the coin cannot be rendered.");
            return null;
        }

        Material material = new Material(shader);
        material.name = "Coin Material";
        material.mainTexture = CreateCoinTexture();

        // Sprites/Default culls nothing, so the single quad is visible from both sides
        // while the coin spins: no second quad and no extra draw call.
        sharedMaterial = material;
        return material;
    }

    /// <summary>
    /// Flat gold disc: darker rim, vertically shaded face, one-pixel soft edge. Painted
    /// in code so the project does not need a coin sprite.
    /// </summary>
    private static Texture2D CreateCoinTexture()
    {
        Texture2D texture = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, false);
        texture.name = "Coin Texture";
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        Color32[] pixels = new Color32[TextureSize * TextureSize];

        float half = (TextureSize - 1) * 0.5f;
        float outerRadius = half - 1f;                  // 1 px margin for the soft edge
        float innerRadius = outerRadius * 0.74f;        // start of the raised rim

        Color rimColor = new Color(0.80f, 0.55f, 0.10f, 1f);
        Color faceLow = new Color(0.98f, 0.70f, 0.14f, 1f);
        Color faceHigh = new Color(1f, 0.88f, 0.40f, 1f);

        for (int y = 0; y < TextureSize; y++)
        {
            for (int x = 0; x < TextureSize; x++)
            {
                float dx = x - half;
                float dy = y - half;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);

                // One-pixel soft edge for cheap anti-aliasing.
                float alpha = Mathf.Clamp01(outerRadius - distance + 0.75f);

                if (alpha <= 0f)
                {
                    pixels[y * TextureSize + x] = new Color32(0, 0, 0, 0);
                    continue;
                }

                Color color;

                if (distance > innerRadius)
                {
                    color = rimColor;
                }
                else
                {
                    // Lighter towards the top edge, like a coin catching the light.
                    float vertical = (float)y / (TextureSize - 1);
                    color = Color.Lerp(faceLow, faceHigh, vertical);
                }

                color.a = alpha;
                pixels[y * TextureSize + x] = color;
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply();
        return texture;
    }
}
