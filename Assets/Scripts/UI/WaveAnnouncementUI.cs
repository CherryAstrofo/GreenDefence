using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Top-of-screen warning banner for the escalating zombie attacks.
///
/// Two messages exist today:
///   - a huge wave is about to hit ("A HUGE WAVE OF ZOMBIES IS APPROACHING!"),
///   - roof zombies started climbing (only once, when the roof spawner wakes up).
///
/// Like the rest of the HUD this is built from code, so no canvas / font / sprite asset
/// is required, and messages are queued: if both warnings arrive at the same second the
/// player reads them one after the other instead of losing one.
/// </summary>
[DefaultExecutionOrder(70)]
[AddComponentMenu("CS423/UI/僵尸来袭提示 WaveAnnouncementUI")]
public class WaveAnnouncementUI : MonoBehaviour
{
    [Header("Style")]
    [SerializeField] private Color titleColor = new Color(1f, 0.94f, 0.9f, 1f);
    [SerializeField] private Color subtitleColor = new Color(1f, 0.86f, 0.78f, 0.92f);
    [SerializeField] private Color accentColor = new Color(0.92f, 0.28f, 0.22f, 1f);
    [SerializeField] private Color panelColor = new Color(0.16f, 0.04f, 0.04f, 0.86f);

    [Header("Layout")]
    [Tooltip("Distance from the top edge of the screen to the banner, in reference pixels.")]
    [SerializeField] private float topOffset = 104f;

    [Tooltip("Banner height, in reference pixels.")]
    [SerializeField] private float bannerHeight = 132f;

    [Tooltip("Smallest banner width; longer titles widen the banner.")]
    [SerializeField] private float minBannerWidth = 640f;

    [Header("Timing")]
    [SerializeField] private float fadeInDuration = 0.22f;
    [SerializeField] private float fadeOutDuration = 0.45f;
    [SerializeField] private float defaultHoldDuration = 4f;

    private struct Message
    {
        public string Title;
        public string Subtitle;
        public float Hold;
    }

    private static WaveAnnouncementUI instance;

    private GameObject canvasObject;
    private CanvasGroup group;
    private RectTransform bannerRect;
    private RectTransform titleRect;
    private RectTransform subtitleRect;
    private Text titleText;
    private Text subtitleText;

    private readonly Queue<Message> queue = new Queue<Message>();
    private Coroutine playing;

    /// <summary>Single access point. Creates a hidden host object when the scene has none.</summary>
    public static WaveAnnouncementUI Instance
    {
        get
        {
            if (instance != null) return instance;

            instance = FindAnyObjectByType<WaveAnnouncementUI>();

            if (instance == null)
            {
                GameObject host = new GameObject("Wave Announcement UI");
                instance = host.AddComponent<WaveAnnouncementUI>();
            }

            return instance;
        }
    }

    // ------------------------------------------------------------------ public API

    /// <summary>"A huge wave of zombies is approaching" banner with the wave number.</summary>
    public static void AnnounceHugeWave(int waveNumber)
    {
        Show(
            "A HUGE WAVE OF ZOMBIES IS APPROACHING!",
            "Wave " + waveNumber + " - hold the line",
            4.6f);
    }

    /// <summary>One-off warning fired the moment roof zombies start walking.</summary>
    public static void AnnounceRoofSiege()
    {
        Show(
            "ZOMBIES ARE ON THE ROOF!",
            "Keep them off the rooftop plants",
            4.2f);
    }

    /// <summary>Adds a message to the queue; it plays as soon as the previous one ends.</summary>
    public static void Show(string title, string subtitle, float holdSeconds = -1f)
    {
        if (string.IsNullOrEmpty(title)) return;

        WaveAnnouncementUI ui = Instance;

        Message message = new Message
        {
            Title = title,
            Subtitle = subtitle,
            Hold = holdSeconds > 0f ? holdSeconds : ui.defaultHoldDuration
        };

        ui.queue.Enqueue(message);

        if (ui.playing == null)
        {
            ui.playing = ui.StartCoroutine(ui.PlayQueue());
        }
    }

    // ----------------------------------------------------------------------- setup

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Debug.LogWarning("[WaveAnnouncementUI] Duplicate banner found, disabling the extra one.", this);
            enabled = false;
            return;
        }

        instance = this;
        BuildUi();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        if (canvasObject != null) Destroy(canvasObject);
    }

    private void BuildUi()
    {
        if (canvasObject != null) return;

        canvasObject = new GameObject("Wave Announcement Canvas",
            typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        group = canvasObject.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        // ---- Banner ------------------------------------------------------------
        Image banner = UiKit.CreateImage(canvasObject.transform, "Banner", UiKit.RoundedSprite, panelColor, true);
        bannerRect = banner.rectTransform;
        bannerRect.anchorMin = new Vector2(0.5f, 1f);
        bannerRect.anchorMax = new Vector2(0.5f, 1f);
        bannerRect.pivot = new Vector2(0.5f, 1f);
        bannerRect.anchoredPosition = new Vector2(0f, -topOffset);
        bannerRect.sizeDelta = new Vector2(minBannerWidth, bannerHeight);

        // Thin accent strip along the bottom edge, tinted with the danger colour.
        Image accent = UiKit.CreateImage(banner.transform, "Accent", UiKit.SolidSprite, accentColor, false);
        RectTransform accentRect = accent.rectTransform;
        accentRect.anchorMin = new Vector2(0f, 0f);
        accentRect.anchorMax = new Vector2(1f, 0f);
        accentRect.pivot = new Vector2(0.5f, 0f);
        accentRect.anchoredPosition = new Vector2(0f, 10f);
        accentRect.sizeDelta = new Vector2(-40f, 4f);

        // ---- Title -------------------------------------------------------------
        titleText = UiKit.CreateText(banner.transform, "Title", string.Empty,
            46, titleColor, TextAnchor.MiddleCenter, true);
        titleRect = titleText.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 1f);
        titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = new Vector2(0f, -18f);
        titleRect.sizeDelta = new Vector2(minBannerWidth - 60f, 62f);

        Shadow titleShadow = titleText.gameObject.AddComponent<Shadow>();
        titleShadow.effectColor = new Color(accentColor.r, accentColor.g, accentColor.b, 0.85f);
        titleShadow.effectDistance = new Vector2(2f, -2f);

        // ---- Subtitle ----------------------------------------------------------
        subtitleText = UiKit.CreateText(banner.transform, "Subtitle", string.Empty,
            20, subtitleColor, TextAnchor.MiddleCenter, false);
        subtitleRect = subtitleText.rectTransform;
        subtitleRect.anchorMin = new Vector2(0.5f, 1f);
        subtitleRect.anchorMax = new Vector2(0.5f, 1f);
        subtitleRect.pivot = new Vector2(0.5f, 1f);
        subtitleRect.anchoredPosition = new Vector2(0f, -84f);
        subtitleRect.sizeDelta = new Vector2(minBannerWidth - 60f, 30f);
    }

    // -------------------------------------------------------------------- playback

    private IEnumerator PlayQueue()
    {
        while (queue.Count > 0)
        {
            Message message = queue.Dequeue();

            titleText.text = message.Title;
            titleText.color = titleColor;

            subtitleText.text = message.Subtitle ?? string.Empty;
            subtitleText.gameObject.SetActive(!string.IsNullOrEmpty(message.Subtitle));

            FitBanner();

            yield return FadeTo(1f, fadeInDuration);
            yield return PopIn();
            yield return Pulse(message.Hold);
            yield return FadeTo(0f, fadeOutDuration);
        }

        group.alpha = 0f;
        playing = null;
    }

    /// <summary>Widens the banner so long warnings never get clipped.</summary>
    private void FitBanner()
    {
        float titleWidth = titleText.preferredWidth;
        float subtitleWidth = subtitleText.gameObject.activeSelf ? subtitleText.preferredWidth : 0f;

        float width = Mathf.Max(minBannerWidth, Mathf.Max(titleWidth, subtitleWidth) + 96f);

        bannerRect.sizeDelta = new Vector2(width, bannerHeight);
        titleRect.sizeDelta = new Vector2(width - 60f, 62f);
        subtitleRect.sizeDelta = new Vector2(width - 60f, 30f);
    }

    private IEnumerator FadeTo(float target, float duration)
    {
        if (duration <= 0f)
        {
            group.alpha = target;
            yield break;
        }

        float start = group.alpha;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(start, target, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }

        group.alpha = target;
    }

    /// <summary>Small overshoot that settles back to 1, so the banner "pops" in.</summary>
    private IEnumerator PopIn()
    {
        const float duration = 0.24f;

        float elapsed = 0f;
        bannerRect.localScale = Vector3.one;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(elapsed / duration);
            float scale = k < 0.6f
                ? Mathf.Lerp(0.94f, 1.05f, k / 0.6f)
                : Mathf.Lerp(1.05f, 1f, (k - 0.6f) / 0.4f);

            bannerRect.localScale = new Vector3(scale, scale, 1f);
            yield return null;
        }

        bannerRect.localScale = Vector3.one;
    }

    /// <summary>
    /// Holds the banner while gently pulsing the title, the way the original warning
    /// flashes. Alpha only, so the text stays readable.
    /// </summary>
    private IEnumerator Pulse(float duration)
    {
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;

            float alpha = 0.82f + 0.18f * Mathf.Abs(Mathf.Sin(elapsed * 4.4f));
            titleText.color = new Color(titleColor.r, titleColor.g, titleColor.b, alpha);

            yield return null;
        }

        titleText.color = titleColor;
    }
}
