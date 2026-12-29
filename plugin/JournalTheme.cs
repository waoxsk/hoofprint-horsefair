using System;
using UnityEngine;
using UnityEngine.UI;

namespace HoofprintHorseFair;

/// <summary>
/// Same look as the Rescue journal: borrows the game's dialog window at runtime (background sprite, font, ink colour),
/// so the mod's windows fit in. Nothing is copied to disk; if the dialog is not found the old dark style stays.
/// </summary>
static class JournalTheme
{
    static bool tried, light;
    static Sprite sprite;
    static Image.Type spriteType;
    static float ppuMultiplier = 1f;
    static Color bgColor = Color.white, ink = new(0.29f, 0.18f, 0.10f);
    static TMPro.TMP_FontAsset font;

    public static bool Light { get { Load(); return light; } }

    static void Load()
    {
        if (tried) return;
        var nm = NotificationManager.i;
        if (nm == null) return;               // try again later
        tried = true;
        try
        {
            foreach (var n in new[] { nm.confirmationDialogPrefab, nm.messagePrefab, nm.toastPrefab })
            {
                if (n == null) continue;
                var bg = n.notificationBackground;
                if (bg == null || bg.sprite == null) continue;
                sprite = bg.sprite;
                spriteType = bg.type;
                ppuMultiplier = bg.pixelsPerUnitMultiplier;
                bgColor = bg.color;
                if (n.notificationText != null) { font = n.notificationText.font; ink = n.notificationText.color; }
                light = (bgColor.r + bgColor.g + bgColor.b) / 3f > 0.5f && (ink.r + ink.g + ink.b) / 3f < 0.5f;
                Plugin.L.LogInfo($"horse fair journal theme: '{n.name}' sprite '{sprite.name}' {spriteType}, bg {bgColor}, ink {ink}, font '{font?.name}', light={light}");
                return;
            }
            Plugin.L.LogInfo("horse fair journal theme: game dialog style not found, using the default dark style");
        }
        catch (Exception e) { Plugin.L.LogWarning($"horse fair journal theme: {e.Message}"); }
    }

    /// <summary>Style a panel background and its text like the game's dialog windows.</summary>
    public static void Apply(Image img, TMPro.TextMeshProUGUI text)
    {
        Load();
        if (!light || sprite == null) return;
        img.sprite = sprite;
        img.type = spriteType;
        img.pixelsPerUnitMultiplier = ppuMultiplier;
        img.color = new Color(bgColor.r, bgColor.g, bgColor.b, 1f);
        if (font != null) text.font = font;
        text.color = ink;
    }

    // colours written for the dark panel -> readable colours on light paper
    static readonly (string dark, string paper)[] map =
    {
        ("#f3c969", "#b5651d"), ("#9be39b", "#3f8f2f"), ("#c9b38a", "#8a7155"), ("#ff8a7a", "#c0392b"),
        ("#fff8e8", "#4a2e1a"), ("#cfd6dd", "#6f7d8a"), ("#f2c230", "#b8860b"), ("#d99057", "#a0522d"),
    };

    public static string Text(string s)
    {
        if (s == null || !Light) return s;
        foreach (var (d, p) in map) s = s.Replace(d, p);
        return s;
    }
}
