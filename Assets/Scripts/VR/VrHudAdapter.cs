using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Makes the existing runtime-built HUD visible inside a headset.
///
/// Every HUD script in the game (HudController, ShopHud, CrosshairUI, prompt,
/// hotbar, wave banner, game over panel) builds itself in code as a
/// ScreenSpaceOverlay canvas. Overlay canvases have no position in the world and
/// are never drawn to a VR headset, which would leave the player without any UI.
///
/// This component sits on the main camera. It watches for overlay canvases and
/// converts each one, once, into a World Space canvas parented to a small anchor
/// in front of the eyes:
///   - the canvas keeps its authored pixel layout (same rect size, same anchors
///     inside it), so no UI script has to change;
///   - the CanvasScaler is switched off and the root rect is scaled to a fixed
///     physical width in meters, which keeps text a readable size in VR;
///   - canvases are stacked by sorting order (higher order = a little closer to
///     the eye) so the crosshair, prompts and panels never z-fight.
///
/// The scan is cheap and repeats, so canvases created later at runtime (the shop
/// panel, the game over screen) are picked up within a fraction of a second.
/// Only active while a headset / simulator is running, because
/// <see cref="VrRuntime"/> adds this component in VR mode only.
/// </summary>
public class VrHudAdapter : MonoBehaviour
{
    [Header("HUD panel in front of the eyes (meters)")]
    [Tooltip("Physical width of a 1920-wide canvas in front of the player.")]
    [SerializeField] private float hudWidthMeters = 1.5f;

    [Tooltip("Distance from the eyes to the HUD plane.")]
    [SerializeField] private float hudDistanceMeters = 1.4f;

    [Tooltip("Vertical offset of the HUD centre, in meters (negative = slightly below eye level).")]
    [SerializeField] private float hudVerticalOffset = -0.12f;

    [Tooltip("Extra distance toward the eyes per sorting-order unit, so layers never z-fight.")]
    [SerializeField] private float layerDepthStep = 0.004f;

    [Tooltip("How often (seconds) to look for new overlay canvases.")]
    [SerializeField] private float scanInterval = 0.15f;

    private Transform anchor;
    private float nextScanTime;
    private readonly List<Canvas> converted = new List<Canvas>();

    /// <summary>How many canvases have been moved into the world so far.</summary>
    public int ConvertedCount => converted.Count;

    private void Awake()
    {
        CreateAnchor();
    }

    private void CreateAnchor()
    {
        if (anchor != null) return;

        GameObject host = new GameObject("VR HUD Anchor");
        host.transform.SetParent(transform, false);
        host.transform.localPosition = Vector3.zero;
        host.transform.localRotation = Quaternion.identity;
        host.transform.localScale = Vector3.one;
        anchor = host.transform;
    }

    private void LateUpdate()
    {
        if (Time.unscaledTime < nextScanTime) return;
        nextScanTime = Time.unscaledTime + Mathf.Max(0.05f, scanInterval);
        Scan();
    }

    /// <summary>Converts every ScreenSpaceOverlay canvas that is not converted yet.</summary>
    public void Scan()
    {
        if (anchor == null) CreateAnchor();

        Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Include);
        foreach (Canvas canvas in canvases)
        {
            if (canvas == null) continue;
            if (canvas.renderMode != RenderMode.ScreenSpaceOverlay) continue;
            if (anchor != null && canvas.transform.IsChildOf(anchor)) continue;

            Convert(canvas);
        }
    }

    /// <summary>Moves one overlay canvas in front of the eyes as a World Space canvas.</summary>
    public void Convert(Canvas canvas)
    {
        if (canvas == null) return;
        if (anchor == null) CreateAnchor();

        RectTransform rect = canvas.GetComponent<RectTransform>();
        Vector2 size = rect != null ? rect.rect.size : new Vector2(1920f, 1080f);
        if (size.x < 1f || size.y < 1f) size = new Vector2(1920f, 1080f);

        int order = canvas.sortingOrder;

        // The scaler would keep resizing the canvas against a non-existent screen.
        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler != null) scaler.enabled = false;

        canvas.renderMode = RenderMode.WorldSpace;

        rect.SetParent(anchor, false);
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;

        float scale = hudWidthMeters / Mathf.Max(1f, size.x);
        rect.localScale = new Vector3(scale, scale, scale);
        rect.localRotation = Quaternion.identity;
        rect.localPosition = new Vector3(
            0f,
            hudVerticalOffset,
            hudDistanceMeters - Mathf.Clamp(order, 0, 100) * layerDepthStep);

        converted.Add(canvas);
        Debug.Log("[VR] HUD canvas '" + canvas.name + "' -> World Space (order " + order + ", "
                  + size.x.ToString("0") + "x" + size.y.ToString("0") + " px).");
    }
}