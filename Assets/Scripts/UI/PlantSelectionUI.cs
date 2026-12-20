using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Bottom seed bar: shows one packet per plant, lets the player switch with 1-9 or the
/// mouse wheel, tracks per-plant cooldowns, and exposes the current choice to
/// <see cref="PlantPlacer"/>.
///
/// The bar is built from code, so no prefab, icon or font asset is required. If the
/// list is left empty a default sunflower packet is created automatically, which keeps
/// the whole planting flow testable before the art exists.
/// </summary>
[DefaultExecutionOrder(40)]
public class PlantSelectionUI : MonoBehaviour
{
    [Header("Plants")]
    [Tooltip("Seed packets in order. Keys 1-9 select them; an empty list creates one sunflower packet.")]
    [SerializeField] private List<PlantDefinition> plants = new List<PlantDefinition>();

    [Header("Layout")]
    [SerializeField] private float slotWidth = 140f;
    [SerializeField] private float slotHeight = 132f;
    [SerializeField] private float slotGap = 10f;
    [SerializeField] private float bottomMargin = 26f;

    [Header("Crosshair")]
    [Tooltip("Show a small dot at screen centre so aiming at a cell is possible. " +
             "Turned off automatically when CrosshairUI draws the real crosshair.")]
    [SerializeField] private bool showCrosshair = true;

    [Header("Tool Slot")]
    [Tooltip("Allow tools (the shovel) to append a slot after the plant packets once picked up.")]
    [SerializeField] private bool allowToolSlots = true;

    [Header("Item Slot")]
    [Tooltip("Allow purchased items (the flowerpot) to append one more slot after the tool slot.")]
    [SerializeField] private bool allowItemSlots = true;

    private static readonly Color NormalBackground = new Color(0.05f, 0.06f, 0.08f, 0.6f);
    private static readonly Color SelectedBackground = new Color(0.12f, 0.34f, 0.2f, 0.88f);
    private static readonly Color ToolSelectedBackground = new Color(0.36f, 0.26f, 0.08f, 0.92f);
    private static readonly Color UnaffordableBackground = new Color(0.18f, 0.07f, 0.07f, 0.7f);
    private static readonly Color CostColor = new Color(1f, 0.85f, 0.3f, 1f);
    private static readonly Color BlockedCostColor = new Color(0.85f, 0.35f, 0.3f, 1f);
    private static readonly Color NameColor = new Color(0.92f, 0.94f, 0.97f, 1f);
    private static readonly Color DimNameColor = new Color(0.55f, 0.57f, 0.6f, 1f);

    private int selectedIndex;
    private float[] cooldowns;
    private Image[] slotBackgrounds;
    private Image[] cooldownFills;
    private Text[] costTexts;
    private Text[] nameTexts;

    private bool toolSlotUnlocked;
    private string toolSlotName;
    private Image toolSlotBackground;
    private Text toolSlotNameText;
    private Text toolSlotKeyText;

    private bool itemSlotUnlocked;
    private string itemSlotName;
    private int itemCount;
    private Image itemSlotBackground;
    private Text itemSlotNameText;
    private Text itemSlotKeyText;
    private Text itemSlotCountText;

    private Image barImage;
    private RectTransform barRect;

    private Image crosshairDot;
    private Text hintText;
    private string statusHint;

    private GameObject canvasObject;
    private GameState boundState;

    public int PlantCount => plants.Count;

    /// <summary>Plant packets plus the optional tool and item slots at the end.</summary>
    public int SlotCount => plants.Count + (toolSlotUnlocked ? 1 : 0) + (itemSlotUnlocked ? 1 : 0);

    public int SelectedIndex => selectedIndex;

    /// <summary>True when the wheel / number keys landed on the tool slot.</summary>
    public bool IsToolSelected => toolSlotUnlocked && selectedIndex == plants.Count;

    /// <summary>Index of the carried-item slot, or -1 before the first purchase.</summary>
    public int ItemSlotIndex => itemSlotUnlocked ? plants.Count + (toolSlotUnlocked ? 1 : 0) : -1;

    /// <summary>True when the wheel / number keys landed on the carried-item slot.</summary>
    public bool IsItemSelected => itemSlotUnlocked && selectedIndex == ItemSlotIndex;

    /// <summary>How many copies of the carried item the player owns.</summary>
    public int ItemCount => itemCount;

    public PlantDefinition SelectedPlant
    {
        get
        {
            // A tool or a carried item is held: the placer must stay silent instead of planting.
            if (IsToolSelected || IsItemSelected) return null;

            if (selectedIndex < 0 || selectedIndex >= plants.Count) return null;
            return plants[selectedIndex];
        }
    }

    private void Awake()
    {
        plants.RemoveAll(plant => plant == null);
        if (plants.Count == 0)
        {
            PlantDefinition fallback = new PlantDefinition
            {
                displayName = "Sunflower"
            };
            plants.Add(fallback);

            Debug.LogWarning("[PlantSelectionUI] The Plants list is empty, so a default sunflower packet " +
                             "was created without a prefab. Set Plants size to 1 and assign " +
                             "Assets/Prefabs/Sunflower.prefab to use the real model.", this);
        }

        // Only nine number keys exist, so cap the bar at nine packets.
        if (plants.Count > 9)
        {
            plants.RemoveRange(9, plants.Count - 9);
        }

        cooldowns = new float[plants.Count];
        BuildUi();
    }

    private void OnEnable()
    {
        boundState = GameState.Instance;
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
        if (canvasObject != null)
        {
            Destroy(canvasObject);
        }
    }

    private void Update()
    {
        HandleSelectionInput();
        TickCooldowns();
        Refresh();
    }

    // ------------------------------------------------------------------ public API

    public void Select(int index)
    {
        if (index < 0 || index >= SlotCount) return;
        selectedIndex = index;
    }

    /// <summary>
    /// Appends the tool slot once a tool is picked up, resizes the bar and selects it.
    /// Calling it twice is harmless, which keeps the pickup logic simple.
    /// </summary>
    public void AddToolSlot(string displayName, Sprite icon)
    {
        if (!allowToolSlots || toolSlotUnlocked) return;

        toolSlotUnlocked = true;
        toolSlotName = string.IsNullOrEmpty(displayName) ? "TOOL" : displayName;

        BuildToolSlot(icon != null ? icon : HotbarArt.ShovelIcon);

        // The item slot may already exist; it has to move one place to the right.
        RelayoutExtraSlots();
        ResizeBar();

        // Auto-select the new slot so the player immediately holds the shovel.
        selectedIndex = plants.Count;
        Refresh();
    }

    /// <summary>
    /// Appends the carried-item slot the first time something is bought. Further
    /// purchases only change the count, so the bar never grows past one extra slot.
    /// </summary>
    public void AddItemSlot(string displayName, Sprite icon)
    {
        if (!allowItemSlots || itemSlotUnlocked) return;

        itemSlotUnlocked = true;
        itemSlotName = string.IsNullOrEmpty(displayName) ? "ITEM" : displayName;
        itemCount = Mathf.Max(1, itemCount);

        BuildItemSlot(icon);
        RelayoutExtraSlots();
        ResizeBar();

        selectedIndex = ItemSlotIndex;
        Refresh();
    }

    /// <summary>Writes the owned quantity into the item slot ("x2", "x3", ...).</summary>
    public void SetItemCount(int count)
    {
        itemCount = Mathf.Max(0, count);

        if (itemSlotCountText != null)
        {
            itemSlotCountText.text = "×" + itemCount;
            itemSlotCountText.color = itemCount > 0 ? CostColor : DimNameColor;
        }
    }

    /// <summary>
    /// Temporary one-line explanation that overrides the default hint, used by the placer
    /// for "put down a pot first" and "this pot is taken". Pass null to clear it.
    /// </summary>
    public void SetStatusHint(string text)
    {
        statusHint = text;
    }

    /// <summary>Hides the legacy centre dot when a dedicated crosshair takes over.</summary>
    public void SetCrosshairVisible(bool visible)
    {
        showCrosshair = visible;

        if (crosshairDot != null)
        {
            crosshairDot.enabled = visible;
        }
    }

    public bool IsReady(int index)
    {
        return cooldowns != null && index >= 0 && index < cooldowns.Length && cooldowns[index] <= 0f;
    }

    public void BeginCooldown(int index)
    {
        if (cooldowns == null || index < 0 || index >= cooldowns.Length) return;
        cooldowns[index] = Mathf.Max(0f, plants[index].cooldown);
    }

    public bool CanAfford(int index)
    {
        if (index < 0 || index >= plants.Count) return false;
        return GameState.Instance.Sunlight >= plants[index].sunlightCost;
    }

    // ---------------------------------------------------------------------- input

    private void HandleSelectionInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            int count = Mathf.Min(SlotCount, 9);
            for (int i = 0; i < count; i++)
            {
                Key key = (Key)((int)Key.Digit1 + i);
                if (keyboard[key].wasPressedThisFrame)
                {
                    Select(i);
                }
            }
        }

        // Wheel up / Left X = previous slot, wheel down / Right B = next slot.
        // Desktop number keys 1-9 still work unchanged.
        if (SlotCount > 1)
        {
            int step = VrInput.SlotStep;
            if (step != 0)
            {
                Select((selectedIndex + step + SlotCount) % SlotCount);
            }
        }
    }

    private void TickCooldowns()
    {
        for (int i = 0; i < cooldowns.Length; i++)
        {
            if (cooldowns[i] > 0f)
            {
                cooldowns[i] = Mathf.Max(0f, cooldowns[i] - Time.deltaTime);
            }
        }
    }

    // ------------------------------------------------------------------------ view

    private void BuildUi()
    {
        canvasObject = new GameObject("Plant Bar Canvas", typeof(Canvas), typeof(CanvasScaler));

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 15;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        if (showCrosshair)
        {
            crosshairDot = UiKit.CreateImage(canvas.transform, "Crosshair", UiKit.SolidSprite,
                new Color(1f, 1f, 1f, 0.7f), false);
            RectTransform dotRect = crosshairDot.rectTransform;
            dotRect.anchorMin = new Vector2(0.5f, 0.5f);
            dotRect.anchorMax = new Vector2(0.5f, 0.5f);
            dotRect.pivot = new Vector2(0.5f, 0.5f);
            dotRect.anchoredPosition = Vector2.zero;
            dotRect.sizeDelta = new Vector2(6f, 6f);
        }

        int count = plants.Count;
        float barWidth = count * slotWidth + (count - 1) * slotGap + 28f;
        float barHeight = slotHeight + 28f;

        barImage = UiKit.CreateImage(canvas.transform, "Bar", UiKit.RoundedSprite,
            new Color(0.04f, 0.05f, 0.07f, 0.55f), true);
        barRect = barImage.rectTransform;
        barRect.anchorMin = new Vector2(0.5f, 0f);
        barRect.anchorMax = new Vector2(0.5f, 0f);
        barRect.pivot = new Vector2(0.5f, 0f);
        barRect.anchoredPosition = new Vector2(0f, bottomMargin);
        barRect.sizeDelta = new Vector2(barWidth, barHeight);

        slotBackgrounds = new Image[count];
        cooldownFills = new Image[count];
        costTexts = new Text[count];
        nameTexts = new Text[count];

        for (int i = 0; i < count; i++)
        {
            PlantDefinition plant = plants[i];

            Image slot = UiKit.CreateImage(barImage.transform, $"Slot {i + 1}", UiKit.RoundedSprite,
                NormalBackground, true);
            RectTransform slotRect = slot.rectTransform;
            slotRect.anchorMin = new Vector2(0f, 0.5f);
            slotRect.anchorMax = new Vector2(0f, 0.5f);
            slotRect.pivot = new Vector2(0f, 0.5f);
            slotRect.anchoredPosition = new Vector2(14f + i * (slotWidth + slotGap), 0f);
            slotRect.sizeDelta = new Vector2(slotWidth, slotHeight);
            slotBackgrounds[i] = slot;

            // Icon sits under the cooldown veil, so a recharging packet dims as a whole.
            Sprite icon = HotbarArt.ForPlantName(plant.displayName,
                plant.prefab != null ? plant.prefab.name : null);
            if (icon != null)
            {
                Image iconImage = UiKit.CreateImage(slot.transform, "Icon", icon, Color.white, false);
                RectTransform iconRect = iconImage.rectTransform;
                iconRect.anchorMin = new Vector2(0.5f, 1f);
                iconRect.anchorMax = new Vector2(0.5f, 1f);
                iconRect.pivot = new Vector2(0.5f, 1f);
                iconRect.anchoredPosition = new Vector2(0f, -8f);
                iconRect.sizeDelta = new Vector2(58f, 58f);
                iconImage.preserveAspect = true;
            }

            // Cooldown veil sits behind the labels.
            Image veil = UiKit.CreateImage(slot.transform, "Cooldown", UiKit.SolidSprite,
                new Color(0f, 0f, 0f, 0.55f), false);
            RectTransform veilRect = veil.rectTransform;
            veilRect.anchorMin = new Vector2(0f, 0f);
            veilRect.anchorMax = new Vector2(1f, 0f);
            veilRect.pivot = new Vector2(0.5f, 0f);
            veilRect.anchoredPosition = new Vector2(0f, 3f);
            veilRect.sizeDelta = new Vector2(0f, 0f);
            veil.enabled = false;
            cooldownFills[i] = veil;

            Text keyLabel = UiKit.CreateText(slot.transform, "Key", (i + 1).ToString(),
                16, new Color(0.7f, 0.74f, 0.8f, 1f), TextAnchor.UpperLeft);
            RectTransform keyRect = keyLabel.rectTransform;
            keyRect.anchorMin = new Vector2(0f, 1f);
            keyRect.anchorMax = new Vector2(0f, 1f);
            keyRect.pivot = new Vector2(0f, 1f);
            keyRect.anchoredPosition = new Vector2(10f, -6f);
            keyRect.sizeDelta = new Vector2(40f, 22f);

            nameTexts[i] = UiKit.CreateText(slot.transform, "Name", plant.displayName,
                18, NameColor, TextAnchor.MiddleCenter, true);
            RectTransform nameRect = nameTexts[i].rectTransform;
            nameRect.anchorMin = new Vector2(0.5f, 0f);
            nameRect.anchorMax = new Vector2(0.5f, 0f);
            nameRect.pivot = new Vector2(0.5f, 0f);
            nameRect.anchoredPosition = new Vector2(0f, 36f);
            nameRect.sizeDelta = new Vector2(slotWidth - 16f, 26f);

            costTexts[i] = UiKit.CreateText(slot.transform, "Cost", plant.sunlightCost.ToString(),
                20, CostColor, TextAnchor.MiddleCenter, true);
            RectTransform costRect = costTexts[i].rectTransform;
            costRect.anchorMin = new Vector2(0.5f, 0f);
            costRect.anchorMax = new Vector2(0.5f, 0f);
            costRect.pivot = new Vector2(0.5f, 0f);
            costRect.anchoredPosition = new Vector2(0f, 6f);
            costRect.sizeDelta = new Vector2(slotWidth - 16f, 26f);
        }

        hintText = UiKit.CreateText(canvas.transform, "Hint",
            VrMode.Active
                ? "TRIGGER TO PLANT · X / B TO SWITCH"
                : "LEFT CLICK TO PLANT · 1-9 OR WHEEL TO SWITCH",
            16, new Color(0.72f, 0.76f, 0.82f, 0.9f), TextAnchor.LowerCenter);
        RectTransform hintRect = hintText.rectTransform;
        hintRect.anchorMin = new Vector2(0.5f, 0f);
        hintRect.anchorMax = new Vector2(0.5f, 0f);
        hintRect.pivot = new Vector2(0.5f, 0f);
        hintRect.anchoredPosition = new Vector2(0f, bottomMargin + barHeight + 6f);
        hintRect.sizeDelta = new Vector2(800f, 24f);
    }

    /// <summary>
    /// Builds the extra slot that holds a tool (the shovel). It has no sunlight cost and
    /// no cooldown, so it only shows an icon, a name and its number key.
    /// </summary>
    private void BuildToolSlot(Sprite icon)
    {
        if (barImage == null) return;

        int index = plants.Count;

        toolSlotBackground = UiKit.CreateImage(barImage.transform, "Tool Slot", UiKit.RoundedSprite,
            NormalBackground, true);
        RectTransform slotRect = toolSlotBackground.rectTransform;
        slotRect.anchorMin = new Vector2(0f, 0.5f);
        slotRect.anchorMax = new Vector2(0f, 0.5f);
        slotRect.pivot = new Vector2(0f, 0.5f);
        slotRect.anchoredPosition = new Vector2(14f + index * (slotWidth + slotGap), 0f);
        slotRect.sizeDelta = new Vector2(slotWidth, slotHeight);

        if (index < 9)
        {
            toolSlotKeyText = UiKit.CreateText(toolSlotBackground.transform, "Key", (index + 1).ToString(),
                16, new Color(0.7f, 0.74f, 0.8f, 1f), TextAnchor.UpperLeft);
            RectTransform keyRect = toolSlotKeyText.rectTransform;
            keyRect.anchorMin = new Vector2(0f, 1f);
            keyRect.anchorMax = new Vector2(0f, 1f);
            keyRect.pivot = new Vector2(0f, 1f);
            keyRect.anchoredPosition = new Vector2(10f, -6f);
            keyRect.sizeDelta = new Vector2(40f, 22f);
        }

        if (icon != null)
        {
            Image iconImage = UiKit.CreateImage(toolSlotBackground.transform, "Icon", icon, Color.white, false);
            RectTransform iconRect = iconImage.rectTransform;
            iconRect.anchorMin = new Vector2(0.5f, 1f);
            iconRect.anchorMax = new Vector2(0.5f, 1f);
            iconRect.pivot = new Vector2(0.5f, 1f);
            iconRect.anchoredPosition = new Vector2(0f, -8f);
            iconRect.sizeDelta = new Vector2(58f, 58f);
            iconImage.preserveAspect = true;
        }

        toolSlotNameText = UiKit.CreateText(toolSlotBackground.transform, "Name", toolSlotName,
            20, NameColor, TextAnchor.MiddleCenter, true);
        RectTransform nameRect = toolSlotNameText.rectTransform;
        nameRect.anchorMin = new Vector2(0.5f, 0f);
        nameRect.anchorMax = new Vector2(0.5f, 0f);
        nameRect.pivot = new Vector2(0.5f, 0f);
        nameRect.anchoredPosition = new Vector2(0f, 10f);
        nameRect.sizeDelta = new Vector2(slotWidth - 16f, 28f);
    }

    /// <summary>
    /// Builds the slot that holds purchased items. It mirrors the tool slot but also
    /// carries a quantity badge ("x2"), which is what makes repeated purchases visible.
    /// </summary>
    private void BuildItemSlot(Sprite icon)
    {
        if (barImage == null) return;

        int index = Mathf.Max(0, ItemSlotIndex);

        itemSlotBackground = UiKit.CreateImage(barImage.transform, "Item Slot", UiKit.RoundedSprite,
            NormalBackground, true);
        RectTransform slotRect = itemSlotBackground.rectTransform;
        slotRect.anchorMin = new Vector2(0f, 0.5f);
        slotRect.anchorMax = new Vector2(0f, 0.5f);
        slotRect.pivot = new Vector2(0f, 0.5f);
        slotRect.anchoredPosition = new Vector2(14f + index * (slotWidth + slotGap), 0f);
        slotRect.sizeDelta = new Vector2(slotWidth, slotHeight);

        if (index < 9)
        {
            itemSlotKeyText = UiKit.CreateText(itemSlotBackground.transform, "Key", (index + 1).ToString(),
                16, new Color(0.7f, 0.74f, 0.8f, 1f), TextAnchor.UpperLeft);
            RectTransform keyRect = itemSlotKeyText.rectTransform;
            keyRect.anchorMin = new Vector2(0f, 1f);
            keyRect.anchorMax = new Vector2(0f, 1f);
            keyRect.pivot = new Vector2(0f, 1f);
            keyRect.anchoredPosition = new Vector2(10f, -6f);
            keyRect.sizeDelta = new Vector2(40f, 22f);
        }

        if (icon != null)
        {
            Image iconImage = UiKit.CreateImage(itemSlotBackground.transform, "Icon", icon, Color.white, false);
            RectTransform iconRect = iconImage.rectTransform;
            iconRect.anchorMin = new Vector2(0.5f, 1f);
            iconRect.anchorMax = new Vector2(0.5f, 1f);
            iconRect.pivot = new Vector2(0.5f, 1f);
            iconRect.anchoredPosition = new Vector2(0f, -10f);
            iconRect.sizeDelta = new Vector2(54f, 54f);
            iconImage.preserveAspect = true;
        }

        itemSlotCountText = UiKit.CreateText(itemSlotBackground.transform, "Count", "×" + itemCount,
            18, CostColor, TextAnchor.UpperRight, true);
        RectTransform countRect = itemSlotCountText.rectTransform;
        countRect.anchorMin = new Vector2(1f, 1f);
        countRect.anchorMax = new Vector2(1f, 1f);
        countRect.pivot = new Vector2(1f, 1f);
        countRect.anchoredPosition = new Vector2(-8f, -6f);
        countRect.sizeDelta = new Vector2(56f, 22f);

        itemSlotNameText = UiKit.CreateText(itemSlotBackground.transform, "Name", itemSlotName,
            20, NameColor, TextAnchor.MiddleCenter, true);
        RectTransform nameRect = itemSlotNameText.rectTransform;
        nameRect.anchorMin = new Vector2(0.5f, 0f);
        nameRect.anchorMax = new Vector2(0.5f, 0f);
        nameRect.pivot = new Vector2(0.5f, 0f);
        nameRect.anchoredPosition = new Vector2(0f, 10f);
        nameRect.sizeDelta = new Vector2(slotWidth - 16f, 28f);
    }

    /// <summary>Grows the background panel so it still wraps every slot.</summary>
    private void ResizeBar()
    {
        if (barRect == null) return;

        int slots = Mathf.Max(1, SlotCount);
        float width = slots * slotWidth + (slots - 1) * slotGap + 28f;
        barRect.sizeDelta = new Vector2(width, barRect.sizeDelta.y);
    }

    /// <summary>
    /// Keeps the tool and item slots at their logical indexes: plants, then the tool,
    /// then the carried item. Either extra slot may be unlocked first, so the positions
    /// are recomputed whenever one of them appears.
    /// </summary>
    private void RelayoutExtraSlots()
    {
        if (toolSlotBackground != null)
        {
            MoveSlotTo(toolSlotBackground.rectTransform, plants.Count);
            UpdateKeyLabel(toolSlotKeyText, plants.Count);
        }

        if (itemSlotBackground != null)
        {
            int index = ItemSlotIndex;
            MoveSlotTo(itemSlotBackground.rectTransform, index);
            UpdateKeyLabel(itemSlotKeyText, index);
        }
    }

    private void MoveSlotTo(RectTransform rect, int index)
    {
        Vector2 position = rect.anchoredPosition;
        position.x = 14f + Mathf.Max(0, index) * (slotWidth + slotGap);
        rect.anchoredPosition = position;
    }

    /// <summary>
    /// Keeps the number key printed on an extra slot in sync with its real index: the
    /// item slot moves right when the shovel is picked up after a purchase.
    /// </summary>
    private void UpdateKeyLabel(Text label, int index)
    {
        if (label == null) return;

        label.text = (index + 1).ToString();
        label.enabled = index < 9;
    }

    /// <summary>Keeps the hint line in sync with whatever is currently held.</summary>
    private void UpdateHint()
    {
        if (hintText == null) return;

        bool vr = VrMode.Active;
        string text;
        if (!string.IsNullOrEmpty(statusHint))
        {
            text = statusHint;
        }
        else if (IsItemSelected)
        {
            if (itemCount <= 0)
            {
                text = itemSlotName.ToUpperInvariant() + " EMPTY · BUY MORE AT THE SHELF";
            }
            else
            {
                text = itemSlotName.ToUpperInvariant() + " ×" + itemCount +
                       (vr
                           ? " · TRIGGER TO PLACE · X / B TO SWITCH"
                           : " · LEFT CLICK TO PLACE · WHEEL TO SWITCH");
            }
        }
        else if (IsToolSelected)
        {
            text = vr
                ? "TRIGGER TO ATTACK · R GRIP TO DIG · X / B TO SWITCH"
                : "LEFT CLICK TO DIG · WHEEL TO SWITCH";
        }
        else
        {
            text = vr
                ? "TRIGGER TO PLANT · X / B TO SWITCH"
                : "LEFT CLICK TO PLANT · 1-9 OR WHEEL TO SWITCH";
        }

        if (hintText.text != text) hintText.text = text;
    }

    private void Refresh()
    {
        if (slotBackgrounds == null) return;

        for (int i = 0; i < slotBackgrounds.Length; i++)
        {
            bool affordable = CanAfford(i);
            bool ready = IsReady(i);

            if (i == selectedIndex)
            {
                slotBackgrounds[i].color = affordable ? SelectedBackground : UnaffordableBackground;
            }
            else
            {
                slotBackgrounds[i].color = NormalBackground;
            }

            costTexts[i].color = affordable ? CostColor : BlockedCostColor;
            nameTexts[i].color = ready ? NameColor : DimNameColor;

            float ratio = GetCooldownRatio(i);
            bool showVeil = ratio > 0.001f;
            cooldownFills[i].enabled = showVeil;

            if (showVeil)
            {
                cooldownFills[i].rectTransform.sizeDelta = new Vector2(0f, (slotHeight - 6f) * ratio);
                cooldownFills[i].rectTransform.anchoredPosition = new Vector2(0f, 3f);
            }
        }

        if (toolSlotBackground != null)
        {
            // The tool slot uses its own amber highlight, so it never reads as a plant packet.
            toolSlotBackground.color = IsToolSelected ? ToolSelectedBackground : NormalBackground;

            if (toolSlotNameText != null) toolSlotNameText.color = NameColor;
            if (toolSlotKeyText != null) toolSlotKeyText.color = IsToolSelected ? CostColor : DimNameColor;
        }

        if (itemSlotBackground != null)
        {
            // Amber again, but the count badge keeps the item slot distinguishable from the tool.
            itemSlotBackground.color = IsItemSelected ? ToolSelectedBackground : NormalBackground;

            if (itemSlotNameText != null) itemSlotNameText.color = NameColor;
            if (itemSlotKeyText != null) itemSlotKeyText.color = IsItemSelected ? CostColor : DimNameColor;
            if (itemSlotCountText != null) itemSlotCountText.color = itemCount > 0 ? CostColor : DimNameColor;
        }

        UpdateHint();
    }

    private float GetCooldownRatio(int index)
    {
        if (cooldowns == null || index < 0 || index >= cooldowns.Length) return 0f;

        float total = plants[index].cooldown;
        if (total <= 0f) return 0f;

        return Mathf.Clamp01(cooldowns[index] / total);
    }
}
