using System;
using System.Linq;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace HoofprintHorseFair;

/// <summary>The challenge log: a key (F11 by default) shows this farm's Horse Fair challenges and their progress
/// anywhere in the game, like the Rescue journal does for rescue horses.</summary>
static class Journal
{
    static GameObject panel;
    static TextMeshProUGUI label;
    static bool open;
    static float refresh;

    public static void Tick()
    {
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && Pressed(kb))
        {
            open = !open; refresh = 0;
            if (!open && panel != null) panel.SetActive(false);
        }
        if (!open || Time.unscaledTime < refresh) return;
        refresh = Time.unscaledTime + 1f;
        if (!Ensure()) return;
        label.text = JournalTheme.Text(Text());
        panel.SetActive(true);
        panel.transform.SetAsLastSibling();
        label.ForceMeshUpdate(false, false);
        var rt = panel.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(rt.sizeDelta.x, label.preferredHeight + 36);
        // every place of the game draws on a screen layer with its own scaling: undo it, so the log is always the size
        // it has on a 1920x1080 screen (scaled with the real screen)
        var canvas = panel.GetComponentInParent<Canvas>();
        float k = canvas != null && canvas.scaleFactor > 0 ? (Screen.height / 1080f) / canvas.scaleFactor : 1f;
        rt.localScale = new Vector3(k, k, 1);
        // same place as the Rescue journal (top left) – below it when that one is open too
        float y = -24 * k;
        var rescue = GameObject.Find("RescueJournalPanel");
        if (rescue != null && rescue.activeInHierarchy && rescue.transform.parent == panel.transform.parent)
            y -= rescue.GetComponent<RectTransform>().sizeDelta.y * rescue.transform.localScale.y + 12 * k;
        rt.anchoredPosition = new Vector2(24 * k, y);
    }

    static bool Pressed(UnityEngine.InputSystem.Keyboard kb)
    {
        var k = (Plugin.JournalKey.Value ?? "F11").Trim().ToUpperInvariant() switch
        {
            "F1" => kb.f1Key, "F2" => kb.f2Key, "F3" => kb.f3Key, "F4" => kb.f4Key, "F5" => kb.f5Key, "F6" => kb.f6Key,
            "F7" => kb.f7Key, "F8" => kb.f8Key, "F9" => kb.f9Key, "F10" => kb.f10Key, "F12" => kb.f12Key, _ => kb.f11Key,
        };
        return k.wasPressedThisFrame;
    }

    static string Text()
    {
        var sb = new StringBuilder("<b>" + Tr.T("journal.title", "HORSE FAIR CHALLENGES") + "</b>   <size=70%>(" + Tr.F("journal.close", "{key} to close", ("key", Plugin.JournalKey.Value)) + ")</size>\n");
        var cur = Challenges.Current;
        if (cur == null) return sb.Append("\n" + Tr.T("journal.nosave", "Load a save to see your challenges.")).ToString();
        int today = Challenges.Today;
        var list = Challenges.ForWindow().Where(t => t.Status == "running" || t.Status == "leaving").ToList();     // only the active ones
        if (list.Count == 0)
            return sb.Append("\n" + Tr.F("journal.none", "No active challenges. Horses with a challenge are at the Horse Fair (ferry) – a challenge starts on the day you buy the horse. Finished ones are under {tab}.",
                ("tab", Tr.T("window.tab.mine", "My fair horses")))).ToString();
        foreach (var t in list)
        {
            int left = t.Deadline - today;
            string state = t.Status switch
            {
                "running" => Tr.F("journal.day", "day {day} of {days}", ("day", Math.Max(1, today - t.Start)), ("days", t.Days)) + ", <b>" +
                             (left > 0 ? (left == 1 ? Tr.F("mine.left1", "{n} day left", ("n", left)) : Tr.F("mine.left", "{n} days left", ("n", left))) : Tr.T("mine.lastday", "last day!")) + "</b>" +
                             (t.GiveBack ? " – <color=#f3c969>" + Tr.T("buy.giveback", "must give back") + "</color>" : ""),
                "done" => "<color=#9be39b>" + Tr.T("journal.done", "challenge completed!") + "</color>",
                "leaving" => "<color=#ff8a7a>" + Tr.T("journal.leaving", "failed – goes back to the fair after its foal is born") + "</color>",
                _ => "<color=#ff8a7a>" + Tr.F("mine.failed", "not completed – {why}", ("why", Fair.Plain(t.Why))) + "</color>",
            };
            sb.Append("\n" + Tr.F("journal.horse", "<b>{name}</b> from {farm} – {state}", ("name", Fair.Plain(t.Name)), ("farm", Fair.Plain(t.Farm)), ("state", state)) + "\n<size=85%>");
            foreach (var x in t.Tasks)
            {
                bool done = t.TaskDone.Contains(x.type) || t.Status == "done";
                sb.Append(done ? $"<color=#9be39b>[x]</color> {Challenges.Text(x)}\n"
                               : $"[  ] {Challenges.Text(x)} – {(t.Status == "running" ? Challenges.Progress(t, x) : Tr.T("progress.notdone", "not done"))}\n");
            }
            sb.Append("</size>");
        }
        return sb.ToString().Replace("<color=#2f6f1f>", "<color=#9be39b>").Replace("<color=#a0461e>", "<color=#ff8a7a>");
    }

    static bool Ensure()
    {
        if (panel != null && label != null) return true;
        Canvas canvas = null;
        foreach (var c in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (c.renderMode == RenderMode.ScreenSpaceOverlay && (canvas == null || c.sortingOrder > canvas.sortingOrder)) canvas = c;
        var anyText = UnityEngine.Object.FindFirstObjectByType<TextMeshProUGUI>();
        if (canvas == null || anyText == null) return false;
        panel = new GameObject("HorseFairJournal");
        panel.transform.SetParent(canvas.transform, false);
        var img = panel.AddComponent<Image>();
        img.color = new Color(0.17f, 0.11f, 0.06f, 0.9f);
        img.raycastTarget = false;
        var prt = panel.GetComponent<RectTransform>();
        prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0, 1);       // top left, like the Rescue journal
        prt.anchoredPosition = new Vector2(24, -24);
        prt.sizeDelta = new Vector2(820, 200);
        var go = new GameObject("Text");
        go.transform.SetParent(panel.transform, false);
        label = go.AddComponent<TextMeshProUGUI>();
        label.font = anyText.font; label.fontSize = 23; label.color = new Color(1f, 0.97f, 0.9f);
        label.richText = true; label.raycastTarget = false; label.alignment = TextAlignmentOptions.TopLeft;
        JournalTheme.Apply(img, label);
        var lrt = go.GetComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero; lrt.anchorMax = Vector2.one;
        lrt.offsetMin = new Vector2(18, 18); lrt.offsetMax = new Vector2(-18, -18);
        panel.SetActive(false);
        return true;
    }

    /// <summary>A new scene: the old screen is gone, a new panel is made when needed.</summary>
    public static void Reset() { panel = null; label = null; }
}
