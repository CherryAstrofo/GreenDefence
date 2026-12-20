using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Shows a full-screen "game over" panel when <see cref="GameState.Died"/> fires,
/// pauses the game and offers a one-key restart.
///
/// The panel is built from code, so no Canvas or font asset is required. Attach this
/// component next to HudController (the Player is a good place).
///
/// Flow:
///   health reaches 0  ->  GameState.Died  ->  this script
///   ->  fade in overlay, Time.timeScale = 0, cursor unlocked
///   ->  R reloads the scene and resets every stat
/// </summary>
[DefaultExecutionOrder(80)]
public class GameOverController : MonoBehaviour
{
    [Header("State Source")]
    [Tooltip("Leave empty to use the global GameState singleton.")]
    [SerializeField] private GameState gameState;

    [Header("Presentation")]
    [Tooltip("Darkening strength of the background overlay.")]
    [Range(0f, 1f)]
    [SerializeField] private float overlayAlpha = 0.8f;

    [Tooltip("Fade-in duration, in unscaled seconds.")]
    [SerializeField] private float fadeDuration = 0.45f;

    [Tooltip("Also show the sunlight / coin totals of the finished run.")]
    [SerializeField] private bool showSummary = true;

    [Header("Flow")]
    [Tooltip("Freeze the game while the panel is visible.")]
    [SerializeField] private bool pauseGame = true;

    [Tooltip("Release the mouse cursor so the player can see the panel.")]
    [SerializeField] private bool unlockCursor = true;

    private GameState boundState;
    private GameObject overlay;
    private CanvasGroup overlayGroup;
    private Text titleText;
    private Text summaryText;
    private Text hintText;

    private bool isGameOver;

    private void OnEnable()
    {
        boundState = gameState != null ? gameState : GameState.Instance;

        if (boundState != null)
        {
            boundState.Died += HandleDied;

            // Covers the case where this component is enabled after the player already died.
            if (boundState.IsDead)
            {
                HandleDied();
            }
        }
    }

    private void OnDisable()
    {
        if (boundState != null)
        {
            boundState.Died -= HandleDied;
        }
    }

    private void Update()
    {
        if (!isGameOver) return;

        // R on the keyboard, or the left trigger on a VR controller.
        if (VrInput.RestartPressed)
        {
            Restart();
        }
    }

    private void HandleDied()
    {
        if (isGameOver) return;
        isGameOver = true;

        if (pauseGame)
        {
            Time.timeScale = 0f;
        }

        // VR has no cursor to release; the headset keeps rendering the overlay.
        if (unlockCursor && !VrMode.Active)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        BuildOverlay();
        UpdateSummary();
        StartCoroutine(FadeIn());
    }

    private void Restart()
    {
        isGameOver = false;

        // Reset before loading so the persistent GameState starts clean in the new scene.
        Time.timeScale = 1f;
        GameState.Instance.ResetState();

        // A restart is a fresh run: the jetpack goes back on the shelf with every other
        // run item (the pots in the hand are rebuilt with the scene for the same reason).
        JetpackState.ResetPurchased();

        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    private IEnumerator FadeIn()
    {
        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, fadeDuration);

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            overlayGroup.alpha = Mathf.Clamp01(elapsed / duration);
            yield return null;
        }

        overlayGroup.alpha = 1f;
    }

    private void UpdateSummary()
    {
        if (!showSummary || summaryText == null || boundState == null)
        {
            if (summaryText != null) summaryText.text = string.Empty;
            return;
        }

        summaryText.text = $"SUNLIGHT {boundState.Sunlight}  ·  COINS {boundState.Coins}";
    }

    /// <summary>
    /// Builds the overlay canvas: a dark full-screen image plus three labels.
    /// </summary>
    private void BuildOverlay()
    {
        if (overlay != null) return;

        Font font = LoadFont();

        overlay = new GameObject("Game Over Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));

        Canvas canvas = overlay.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        CanvasScaler scaler = overlay.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        overlayGroup = overlay.GetComponent<CanvasGroup>();
        overlayGroup.alpha = 0f;
        overlayGroup.interactable = false;
        overlayGroup.blocksRaycasts = false;

        // ---- Dark background -----------------------------------------------
        GameObject dimmer = new GameObject("Dimmer", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        dimmer.transform.SetParent(overlay.transform, false);

        RectTransform dimmerRect = dimmer.GetComponent<RectTransform>();
        dimmerRect.anchorMin = Vector2.zero;
        dimmerRect.anchorMax = Vector2.one;
        dimmerRect.offsetMin = Vector2.zero;
        dimmerRect.offsetMax = Vector2.zero;

        Image dimmerImage = dimmer.GetComponent<Image>();
        dimmerImage.color = new Color(0.02f, 0.02f, 0.03f, overlayAlpha);
        dimmerImage.raycastTarget = false;

        // ---- Title -----------------------------------------------------------
        titleText = CreateText("Title", overlay.transform, font,
            "GAME OVER",
            72, new Color(1f, 0.36f, 0.32f, 1f), new Vector2(0f, 60f), new Vector2(900f, 110f), true);

        // ---- Run summary -----------------------------------------------------
        summaryText = CreateText("Summary", overlay.transform, font, string.Empty,
            30, new Color(0.85f, 0.87f, 0.9f, 1f), new Vector2(0f, -30f), new Vector2(900f, 50f), false);

        // ---- Restart hint ----------------------------------------------------
        hintText = CreateText("Hint", overlay.transform, font,
            VrMode.Active ? "PRESS L TRIGGER TO RESTART" : "PRESS R TO RESTART",
            24, new Color(0.62f, 0.66f, 0.72f, 1f), new Vector2(0f, -110f), new Vector2(900f, 40f), false);
    }

    private static Text CreateText(string name, Transform parent, Font font, string content,
                                   int fontSize, Color color, Vector2 position, Vector2 size, bool bold)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);

        RectTransform rect = go.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Text text = go.GetComponent<Text>();
        text.font = font;
        text.text = content;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = TextAnchor.MiddleCenter;
        text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        text.supportRichText = false;

        return text;
    }

    /// <summary>
    /// Same font policy as the HUD: pick an installed English-friendly font, falling back
    /// to the built-in font.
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
}
