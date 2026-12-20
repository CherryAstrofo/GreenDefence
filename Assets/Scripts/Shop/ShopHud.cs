using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Trade HUD shown while the player aims at a shelf item.
///
/// It replaces the generic "press E" pill with a small price panel: a gold coin, the
/// price, how many coins the player owns, and either "[E] BUY" or a red "NOT ENOUGH COINS".
/// Everything is built from code through <see cref="UiKit"/>, so no sprite or prefab
/// is needed.
///
/// One instance serves every stand: a stand calls <see cref="Show"/> when it becomes
/// the interaction target and <see cref="Hide"/> when the crosshair leaves it.
/// </summary>
[DefaultExecutionOrder(70)]
public class ShopHud : MonoBehaviour
{
    private static ShopHud instance;

    /// <summary>Shared panel, created the first time a stand is aimed at.</summary>
    public static ShopHud Instance
    {
        get
        {
            if (instance != null) return instance;

            instance = FindAnyObjectByType<ShopHud>();
            if (instance == null)
            {
                instance = new GameObject("Shop HUD").AddComponent<ShopHud>();
            }

            return instance;
        }
    }

    [Header("Layout")]
    [Tooltip("Offset from the screen centre, in reference pixels. Sits under the crosshair.")]
    [SerializeField] private Vector2 screenOffset = new Vector2(0f, -152f);

    [SerializeField] private Vector2 panelSize = new Vector2(360f, 84f);

    [Tooltip("Fade speed in alpha per second.")]
    [SerializeField] private float fadeSpeed = 12f;

    private static readonly Color PanelColor = new Color(0.04f, 0.05f, 0.07f, 0.8f);
    private static readonly Color GoldColor = new Color(1f, 0.82f, 0.28f, 1f);
    private static readonly Color CoinFaceColor = new Color(1f, 0.9f, 0.5f, 1f);
    private static readonly Color CoinRimColor = new Color(0.78f, 0.54f, 0.12f, 1f);
    private static readonly Color TextColor = new Color(0.94f, 0.95f, 0.97f, 1f);
    private static readonly Color DimColor = new Color(0.68f, 0.72f, 0.78f, 1f);
    private static readonly Color BadColor = new Color(0.95f, 0.36f, 0.3f, 1f);

    private GameObject canvasObject;
    private CanvasGroup group;
    private RectTransform panelRect;
    private Text titleText;
    private Text priceText;
    private Text ownedText;
    private Text actionText;
    private Image coinOuter;
    private Image coinInner;

    private IShopItem target;
    private float targetAlpha;
    private bool bound;

    private void Awake()
    {
        instance = this;
        BuildUi();
    }

    private void OnDestroy()
    {
        Unbind();

        if (instance == this) instance = null;
        if (canvasObject != null) Destroy(canvasObject);
    }

    private void Update()
    {
        if (group == null) return;

        group.alpha = Mathf.MoveTowards(group.alpha, targetAlpha, fadeSpeed * Time.unscaledDeltaTime);
    }

    // ------------------------------------------------------------------ public API

    /// <summary>Points the panel at an item and fades it in.</summary>
    public void Show(IShopItem item)
    {
        if (item == null) return;

        target = item;
        targetAlpha = 1f;

        Bind();
        Refresh();
    }

    /// <summary>Fades the panel out. An item only hides the panel while it owns it.</summary>
    public void Hide(IShopItem item)
    {
        if (item != null && target != item) return;

        target = null;
        targetAlpha = 0f;
        Unbind();
    }

    /// <summary>Small scale pop when a purchase succeeds.</summary>
    public void NotifyPurchased()
    {
        Refresh();
        PlayPunch(1.06f, 0.16f);
    }

    /// <summary>Red flash plus a shake when the player cannot afford the item.</summary>
    public void NotifyDenied()
    {
        if (panelRect == null || !isActiveAndEnabled) return;

        PlayPunch(0.97f, 0.2f);
        StartCoroutine(ShakeRoutine());
    }

    // --------------------------------------------------------------------- state

    private void Bind()
    {
        if (bound) return;

        GameState state = GameState.Instance;
        if (state == null) return;

        state.Changed += Refresh;
        bound = true;
    }

    private void Unbind()
    {
        if (!bound) return;

        GameState state = GameState.Instance;
        if (state != null) state.Changed -= Refresh;

        bound = false;
    }

    private void Refresh()
    {
        if (target == null) return;

        GameState state = GameState.Instance;
        int coins = state != null ? state.Coins : 0;
        bool affordable = coins >= target.Price;

        if (titleText != null) titleText.text = target.ItemName;

        if (ownedText != null)
        {
            ownedText.text = "OWNED " + coins;
        }

        if (priceText != null)
        {
            priceText.text = target.Price.ToString();
            priceText.color = affordable ? GoldColor : BadColor;
        }

        if (actionText != null)
        {
            if (affordable)
            {
                actionText.text = "[" + VrInput.InteractLabel("E") + "] BUY";
                actionText.color = TextColor;
            }
            else
            {
                actionText.text = "NOT ENOUGH COINS";
                actionText.color = BadColor;
            }
        }

        // The coin dims as well, so the whole row reads as "locked" when unaffordable.
        if (coinOuter != null)
        {
            coinOuter.color = affordable ? CoinRimColor : new Color(0.45f, 0.36f, 0.26f, 1f);
        }

        if (coinInner != null)
        {
            coinInner.color = affordable ? CoinFaceColor : new Color(0.55f, 0.48f, 0.4f, 1f);
        }
    }

    // ------------------------------------------------------------------- feedback

    private void PlayPunch(float scale, float duration)
    {
        if (panelRect == null || !isActiveAndEnabled) return;
        StartCoroutine(PunchRoutine(scale, duration));
    }

    private IEnumerator PunchRoutine(float peak, float duration)
    {
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float curve = Mathf.Sin(t * Mathf.PI);
            panelRect.localScale = Vector3.one * Mathf.Lerp(1f, peak, curve);
            yield return null;
        }

        panelRect.localScale = Vector3.one;
    }

    private IEnumerator ShakeRoutine()
    {
        Vector2 basePosition = screenOffset;
        float duration = 0.22f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float amplitude = Mathf.Lerp(9f, 0f, t);

            panelRect.anchoredPosition = basePosition + new Vector2(Mathf.Sin(t * Mathf.PI * 8f) * amplitude, 0f);
            yield return null;
        }

        panelRect.anchoredPosition = basePosition;
    }

    // ---------------------------------------------------------------------- build

    private void BuildUi()
    {
        canvasObject = new GameObject("Shop HUD Canvas",
            typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 22;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        group = canvasObject.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        Image panel = UiKit.CreateImage(canvasObject.transform, "Panel", UiKit.RoundedSprite, PanelColor, true);
        panelRect = panel.rectTransform;
        panelRect.anchorMin = new Vector2(0.5f, 0.5f);
        panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = screenOffset;
        panelRect.sizeDelta = panelSize;

        // ---- Item name (top-left) ------------------------------------------------
        titleText = UiKit.CreateText(panel.transform, "Title", string.Empty,
            18, DimColor, TextAnchor.UpperLeft);
        RectTransform titleRect = titleText.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(0f, 1f);
        titleRect.pivot = new Vector2(0f, 1f);
        titleRect.anchoredPosition = new Vector2(18f, -12f);
        titleRect.sizeDelta = new Vector2(200f, 24f);

        // ---- Owned coins (top-right) --------------------------------------------
        ownedText = UiKit.CreateText(panel.transform, "Owned", string.Empty,
            15, DimColor, TextAnchor.UpperRight);
        RectTransform ownedRect = ownedText.rectTransform;
        ownedRect.anchorMin = new Vector2(1f, 1f);
        ownedRect.anchorMax = new Vector2(1f, 1f);
        ownedRect.pivot = new Vector2(1f, 1f);
        ownedRect.anchoredPosition = new Vector2(-18f, -14f);
        ownedRect.sizeDelta = new Vector2(200f, 22f);

        // ---- Coin icon (bottom-left) --------------------------------------------
        coinOuter = UiKit.CreateImage(panel.transform, "Coin Rim", UiKit.CircleSprite, CoinRimColor, false);
        RectTransform outerRect = coinOuter.rectTransform;
        outerRect.anchorMin = new Vector2(0f, 0f);
        outerRect.anchorMax = new Vector2(0f, 0f);
        outerRect.pivot = new Vector2(0f, 0f);
        outerRect.anchoredPosition = new Vector2(18f, 14f);
        outerRect.sizeDelta = new Vector2(30f, 30f);

        coinInner = UiKit.CreateImage(coinOuter.transform, "Coin Face", UiKit.CircleSprite, CoinFaceColor, false);
        RectTransform innerRect = coinInner.rectTransform;
        innerRect.anchorMin = new Vector2(0.5f, 0.5f);
        innerRect.anchorMax = new Vector2(0.5f, 0.5f);
        innerRect.pivot = new Vector2(0.5f, 0.5f);
        innerRect.anchoredPosition = Vector2.zero;
        innerRect.sizeDelta = new Vector2(22f, 22f);

        // ---- Price (bottom-left, after the coin) --------------------------------
        priceText = UiKit.CreateText(panel.transform, "Price", "1",
            26, GoldColor, TextAnchor.MiddleLeft, true);
        RectTransform priceRect = priceText.rectTransform;
        priceRect.anchorMin = new Vector2(0f, 0f);
        priceRect.anchorMax = new Vector2(0f, 0f);
        priceRect.pivot = new Vector2(0f, 0f);
        priceRect.anchoredPosition = new Vector2(56f, 12f);
        priceRect.sizeDelta = new Vector2(90f, 34f);

        // ---- Action ("[E] BUY" / "NOT ENOUGH COINS") ------------------------------
        actionText = UiKit.CreateText(panel.transform, "Action", string.Empty,
            20, TextColor, TextAnchor.MiddleRight, true);
        RectTransform actionRect = actionText.rectTransform;
        actionRect.anchorMin = new Vector2(1f, 0f);
        actionRect.anchorMax = new Vector2(1f, 0f);
        actionRect.pivot = new Vector2(1f, 0f);
        actionRect.anchoredPosition = new Vector2(-18f, 16f);
        actionRect.sizeDelta = new Vector2(190f, 30f);
    }
}
