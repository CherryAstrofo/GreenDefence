using UnityEngine;

/// <summary>
/// Session-wide record of the single jetpack purchase.
///
/// The jetpack is a one-off item, but the shop stand lives inside the scene: reloading
/// the level (game over, scene transition) would otherwise put the model back on the
/// shelf and let the player buy a second one. This flag survives scene loads, and
/// <see cref="JetpackBootstrap"/> uses it to hide the sold stand and put the jetpack
/// back on the player.
///
/// The state is reset when a new play session starts, so entering Play mode always
/// begins with an unsold jetpack.
/// </summary>
public static class JetpackState
{
    private static bool purchased;

    /// <summary>True once the player has paid for the jetpack in this session.</summary>
    public static bool Purchased => purchased;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetForNewSession()
    {
        purchased = false;
    }

    /// <summary>Marks the jetpack as sold. Later calls are ignored, which keeps one purchase per session.</summary>
    public static void MarkPurchased()
    {
        purchased = true;
    }

    /// <summary>Developer helper used by the setup menu to test the shop again.</summary>
    public static void ResetPurchased()
    {
        purchased = false;
    }
}
