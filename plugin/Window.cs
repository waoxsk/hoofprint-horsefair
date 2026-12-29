using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HoofprintHorseFair;

/// <summary>The Horse Fair window: a button at the ferry opens it. Tab "Horses for sale" (take a horse to your ferry)
/// and tab "Sell my horses" (send exported horses to the fair, see what became of them).</summary>
static class Window
{
    const string ButtonName = "HorseFairButton";
    static GameObject root, confirm;
    static RectTransform content;
    static TextMeshProUGUI status, title;
    static Button tabBuy, tabSell, tabPast, tabChal;
    static TMP_FontAsset body, heading;
    static bool selling, past, chal;      // the tab: horses for sale / sell my horses / past horses (look only) / challenges
    static readonly Dictionary<string, Texture2D> pictures = new();
    static readonly Dictionary<string, List<RawImage>> waiting = new();
    static readonly HashSet<string> loading = new();         // pictures on their way (one load per picture)

    static readonly Color PaperColor = new(0.99f, 0.96f, 0.89f), Ink = new(0.17f, 0.13f, 0.11f), Muted = new(0.45f, 0.40f, 0.35f),
        Orange = new(0.88f, 0.54f, 0.17f), Blue = new(0.20f, 0.33f, 0.45f), Green = new(0.18f, 0.44f, 0.12f), Red = new(0.63f, 0.27f, 0.12f),
        WarnBg = new(0.99f, 0.89f, 0.84f);

    // ---------------------------------------------------------------- the button at the ferry

    public static void FerryButton(Ferry ferry)
    {
        if (!Plugin.Enabled.Value || ferry == null) return;
        if (made != null) return;
        // the ferry's Export Horse button: found by its label (the game's language key, or its text in the game's
        // language), also while the screen is still hidden
        string G(string k) { try { return Lang.gs(k); } catch { return k; } }
        var exportNames = new[] { "ui.breeder.exportHorse", G("ui.breeder.exportHorse") };
        var otherNames = new[] { "ui.breeder.importHorse", G("ui.breeder.importHorse") };
        Button template = null;
        var buttons = ferry.GetComponentsInChildren<Button>(true).ToList();
        if (ferry.mainScreenUi != null) buttons.AddRange(ferry.mainScreenUi.GetComponentsInChildren<Button>(true));
        // anywhere else in the loaded scene (switched off too)
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<Button>()))
        {
            var b = o?.TryCast<Button>();
            if (b != null && !string.IsNullOrEmpty(b.gameObject.scene.name)) buttons.Add(b);
        }
        foreach (var b in buttons)
        {
            if (b == null) continue;
            foreach (var t in b.GetComponentsInChildren<TMP_Text>(true))
            {
                var txt = (t.text ?? "").Trim();
                if (exportNames.Contains(txt)) { template = b; break; }
                if (template == null && otherNames.Contains(txt)) template = b;
            }
            if (template != null && template.GetComponentsInChildren<TMP_Text>(true).Any(t => exportNames.Contains((t.text ?? "").Trim()))) break;
        }
        if (template != null && !foundLogged) { foundLogged = true; Plugin.L.LogInfo($"horse fair: Export Horse button at {Path(template.transform)}"); }
        if (template == null)
        {
            if (!dumped)
            {
                dumped = true;
                Plugin.L.LogWarning("horse fair: the ferry's Export Horse button was not found – the ferry's buttons:");
                foreach (var b in buttons)
                    if (b != null) Plugin.L.LogInfo($"horse fair:   {b.name} ({Path(b.transform)}): " +
                        string.Join(" | ", b.GetComponentsInChildren<TMP_Text>(true).Select(t => t.text)));
            }
            return;
        }
        bool was = template.gameObject.activeSelf;
        template.gameObject.SetActive(false);
        var go = UnityEngine.Object.Instantiate(template.gameObject, template.transform.parent);
        template.gameObject.SetActive(was);
        foreach (var c in go.GetComponentsInChildren<Component>(true))
        {
            var tn = c.GetIl2CppType().Name;
            if (tn.Contains("Language") || tn.Contains("Locali") || tn.Contains("Translat") || tn == "Tooltip") UnityEngine.Object.DestroyImmediate(c);
        }
        go.name = ButtonName;
        made = go;
        host = template.GetComponentInParent<Canvas>()?.rootCanvas;
        LoadTheme(ferry);
        go.SetActive(true);
        go.transform.SetSiblingIndex(template.transform.GetSiblingIndex() + 1);
        var btn = go.GetComponent<Button>();
        btn.onClick = new Button.ButtonClickedEvent();
        btn.onClick.AddListener((UnityEngine.Events.UnityAction)(Action)Open);
        btn.interactable = true;
        buttonLabels = go.GetComponentsInChildren<TMP_Text>(true).ToArray();
        foreach (var t in buttonLabels) t.text = Tr.T("button.fair", "Horse Fair");
        try
        {
            // the ferry's buttons are placed by hand on the dock: ours goes right above Export Horse
            var trt = template.GetComponent<RectTransform>();
            var grt = go.GetComponent<RectTransform>();
            if (trt != null && grt != null && template.transform.parent.GetComponent<LayoutGroup>() == null)
            {
                grt.anchoredPosition = trt.anchoredPosition + new Vector2(0, trt.rect.height * 2.4f + 16);   // the horse icon sticks out above the button
                Plugin.L.LogInfo($"horse fair: button at {grt.anchoredPosition} (Export Horse at {trt.anchoredPosition}, size {trt.rect.size})");
            }
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair: placing the button: " + e.Message); }
        Plugin.L.LogInfo($"horse fair: button at the ferry (copy of '{template.name}')");
    }

    static bool dumped, foundLogged;
    static float nextTry, lookUntil = -1;
    static Ferry lookFerry;

    /// <summary>The game opened (or refreshed) the ferry: put our button there now, and keep looking for 3 seconds in
    /// case its screens are still switching on. Nothing runs anywhere else in the game.</summary>
    public static void FerryOpened(Ferry ferry)
    {
        if (ferry == null || made != null) return;
        lookFerry = ferry;
        lookUntil = Time.unscaledTime + 3f;
        FerryButton(ferry);
    }
    static GameObject made;
    static Canvas host;
    static TMP_Text[] buttonLabels;      // the label of our ferry button (follows a language change)

    static string Path(Transform t)
    {
        var p = t.name;
        for (var x = t.parent; x != null; x = x.parent) p = x.name + "/" + p;
        return p;
    }

    static void Dump(Transform t, int depth)
    {
        if (t == null || depth > 6) return;
        var comps = string.Join(",", t.GetComponents<Component>().Select(c => c == null ? "?" : c.GetIl2CppType().Name).Where(n => n != "Transform"));
        var txt = t.GetComponent<TMP_Text>();
        Plugin.L.LogInfo($"horse fair:   {new string(' ', depth * 2)}{t.name}{(t.gameObject.activeSelf ? "" : " (off)")} [{comps}]" + (txt != null ? $" \"{txt.text}\"" : ""));
        for (int i = 0; i < t.childCount; i++) Dump(t.GetChild(i), depth + 1);
    }

    // ---------------------------------------------------------------- the game's look (borrowed at runtime)

    static Sprite paperSprite, plaqueSprite;
    static Image.Type paperType, plaqueType;
    static float paperPpu = 1, plaquePpu = 1;
    static Color plaqueInk = new(0.29f, 0.18f, 0.10f);
    static bool themeTried;

    /// <summary>The paper of the game's dialog windows and the paper plaque of the ferry's own buttons.</summary>
    static void LoadTheme(Ferry ferry)
    {
        if (themeTried && paperSprite != null && plaqueSprite != null) return;
        themeTried = true;
        try
        {
            var nm = NotificationManager.i;
            if (paperSprite == null && nm != null)
                foreach (var n in new[] { nm.confirmationDialogPrefab, nm.messagePrefab })
                {
                    var bg = n?.notificationBackground;
                    if (bg == null || bg.sprite == null) continue;
                    paperSprite = bg.sprite; paperType = bg.type; paperPpu = bg.pixelsPerUnitMultiplier;
                    break;
                }
            if (plaqueSprite == null && ferry != null)
            {
                Button pick = null;
                foreach (var b in ferry.GetComponentsInChildren<Button>(true))
                {
                    var img = b?.GetComponent<Image>();
                    if (img == null || img.sprite == null) continue;
                    if (b.name == "ButtonSortPrice") { pick = b; break; }               // a plain plaque with a label
                    if (pick == null && b.name.StartsWith("ButtonSort")) pick = b;
                }
                if (pick != null)
                {
                    var img = pick.GetComponent<Image>();
                    plaqueSprite = img.sprite; plaqueType = img.type; plaquePpu = img.pixelsPerUnitMultiplier;
                    var lbl = pick.GetComponentInChildren<TMP_Text>(true);
                    if (lbl != null) plaqueInk = lbl.color;
                }
            }
            Plugin.L.LogInfo($"horse fair: look – paper '{paperSprite?.name}' {paperType}, buttons '{plaqueSprite?.name}' {plaqueType}");
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair: look: " + e.Message); }
    }

    static void Paper(Image img)
    {
        if (paperSprite == null) return;
        img.sprite = paperSprite; img.type = paperType; img.pixelsPerUnitMultiplier = paperPpu; img.color = Color.white;
    }

    /// <summary>A plaque button, lightly tinted (the plaque is paper-coloured, so strong colours become pastel).</summary>
    static void Plaque(Image img, Color tint)
    {
        if (plaqueSprite == null) { img.color = tint; return; }
        img.sprite = plaqueSprite; img.type = plaqueType; img.pixelsPerUnitMultiplier = plaquePpu;
        img.color = Color.Lerp(Color.white, tint, 0.45f);
        foreach (var t in img.GetComponentsInChildren<TMP_Text>(true)) t.color = plaqueInk;
    }

    // ---------------------------------------------------------------- building blocks

    static TMP_FontAsset Font(string name)
    {
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<TMP_FontAsset>()))
            if (o != null && o.name == name) return o.TryCast<TMP_FontAsset>();
        return null;
    }

    static RectTransform Box(Transform parent, string name, Vector2 min, Vector2 max, Color? color = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = rt.offsetMax = Vector2.zero;
        if (color != null) { var i = go.AddComponent<Image>(); i.color = color.Value; }
        return rt;
    }

    static TextMeshProUGUI Text(Transform parent, string name, Vector2 min, Vector2 max, float size, Color color, bool head = false)
    {
        var rt = Box(parent, name, min, max);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        var f = head ? heading ?? body : body;
        if (f != null) t.font = f;
        t.fontSize = size; t.color = color; t.raycastTarget = false; t.richText = true;
        t.enableWordWrapping = true; t.alignment = TextAlignmentOptions.TopLeft;
        t.enableAutoSizing = true; t.fontSizeMin = size * 0.6f; t.fontSizeMax = size;
        return t;
    }

    static Button MakeButton(Transform parent, string name, string label, Color color, Action click, float size = 26)
    {
        var rt = Box(parent, name, Vector2.zero, Vector2.one, color);
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = rt.GetComponent<Image>();
        b.onClick.AddListener((UnityEngine.Events.UnityAction)(Action)(() =>
        {
            try { click(); } catch (Exception e) { Plugin.L.LogError("horse fair: " + e); }
        }));
        var t = Text(rt, "Label", Vector2.zero, Vector2.one, size, Color.white, true);
        t.text = label; t.alignment = TextAlignmentOptions.Center;
        t.margin = new Vector4(10, 2, 10, 2);
        Plaque(rt.GetComponent<Image>(), color);
        return b;
    }

    /// <summary>Like Place, but measured from the right edge of the parent (stays inside however wide the row is).</summary>
    static void PlaceRight(RectTransform rt, float right, float y, float w, float h)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(1, 1);
        rt.pivot = new Vector2(1, 1);
        rt.anchoredPosition = new Vector2(-right, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    static void Place(RectTransform rt, float x, float y, float w, float h)
    {
        // pixels from the top left of the parent
        rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
        rt.pivot = new Vector2(0, 1);
        rt.anchoredPosition = new Vector2(x, -y);
        rt.sizeDelta = new Vector2(w, h);
    }

    // ---------------------------------------------------------------- the window

    public static void Open()
    {
        if (root != null) { root.SetActive(true); Show(selling, past, chal); return; }
        body ??= Font("Body AndikaBasicR SDF") ?? UnityEngine.Object.FindFirstObjectByType<TextMeshProUGUI>()?.font;
        heading ??= Font("Heading LT Comical SDF") ?? body;

        // drawn inside the ferry's own screen (a canvas of our own can't be switched to "on top of the screen" in
        // this game), as its last child, so it covers the ferry
        if (host == null) host = UnityEngine.Object.FindAnyObjectByType<Ferry>()?.GetComponentInChildren<Canvas>()?.rootCanvas;
        if (host == null) { Plugin.L.LogWarning("horse fair: no screen to show the fair on"); return; }
        var rrt = Box(host.transform, "HorseFairWindow", Vector2.zero, Vector2.one);
        root = rrt.gameObject;
        root.transform.SetAsLastSibling();
        var canvas = root.AddComponent<Canvas>();
        try { canvas.overrideSorting = true; canvas.sortingOrder = 400; } catch { }
        root.AddComponent<GraphicRaycaster>();

        var dim = Box(root.transform, "Dim", Vector2.zero, Vector2.one, new Color(0.08f, 0.06f, 0.05f, 0.6f));
        LoadTheme(UnityEngine.Object.FindAnyObjectByType<Ferry>());
        var panel = Box(dim, "Panel", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), PaperColor);
        panel.sizeDelta = new Vector2(1560, 940);
        Paper(panel.GetComponent<Image>());
        var hr = host.GetComponent<RectTransform>().rect;
        float k = Math.Min(1f, Math.Min(hr.width * 0.94f / 1560f, hr.height * 0.94f / 940f));
        panel.localScale = new Vector3(k, k, 1);
        Plugin.L.LogInfo($"horse fair: window on '{host.name}' ({hr.width:0}x{hr.height:0}, scale {k:0.00})");
        if (paperSprite == null) { var outline = panel.gameObject.AddComponent<Outline>(); outline.effectColor = Ink; outline.effectDistance = new Vector2(4, -4); }

        // the title on the paper itself, like the game's windows (a blue bar when the game's paper isn't found)
        var bar = Box(panel, "Bar", new Vector2(0, 1), new Vector2(1, 1), paperSprite != null ? new Color(0, 0, 0, 0) : Blue);
        bar.pivot = new Vector2(0.5f, 1); bar.sizeDelta = new Vector2(-40, 86); bar.anchoredPosition = new Vector2(0, -16);
        title = Text(bar, "Title", Vector2.zero, Vector2.one, 40, paperSprite != null ? Ink : PaperColor, true);
        title.alignment = TextAlignmentOptions.MidlineLeft; title.margin = new Vector4(28, 0, 0, 0);
        title.text = Tr.T("window.title", "International Horse Fair");
        // a longer title in another language gets smaller instead of running under the tabs (they start 520 px in)
        try
        {
            float pw = title.GetPreferredValues(title.text, 10000, 86).x;
            if (pw > 484 && Tr.Code != "EN") { title.enableAutoSizing = false; title.enableWordWrapping = false; title.fontSize = Math.Max(24f, 40f * 484f / pw); }
        }
        catch { }
        tabBuy = MakeButton(bar, "TabBuy", Tr.T("window.tab.buy", "Horses for sale"), Orange, () => Show(false), 22);
        Place(tabBuy.GetComponent<RectTransform>(), 520, 14, 215, 58);
        tabPast = MakeButton(bar, "TabPast", Tr.T("window.tab.past", "Past horses"), Orange, () => Show(false, true), 22);
        Place(tabPast.GetComponent<RectTransform>(), 743, 14, 180, 58);
        tabSell = MakeButton(bar, "TabSell", Tr.T("window.tab.sell", "Sell my horses"), Orange, () => Show(true), 22);
        Place(tabSell.GetComponent<RectTransform>(), 931, 14, 205, 58);
        tabChal = MakeButton(bar, "TabChal", Tr.T("window.tab.mine", "My fair horses"), Orange, () => Show(false, false, true), 22);
        Place(tabChal.GetComponent<RectTransform>(), 1144, 14, 210, 58);
        var close = MakeButton(bar, "Close", Challenges.GameWord("ui.close", "Close"), Red, Close);
        PlaceRight(close.GetComponent<RectTransform>(), 20, 14, 150, 58);

        status = Text(panel, "Status", new Vector2(0, 0), new Vector2(1, 0), 24, Muted);
        status.rectTransform.pivot = new Vector2(0.5f, 0); status.rectTransform.sizeDelta = new Vector2(-56, 44);
        status.rectTransform.anchoredPosition = new Vector2(0, 10);

        // scrolling list
        var view = Box(panel, "View", Vector2.zero, Vector2.one);
        view.offsetMin = new Vector2(40, 64); view.offsetMax = new Vector2(-56, -112);
        view.gameObject.AddComponent<RectMask2D>();
        var img = view.gameObject.AddComponent<Image>(); img.color = new Color(1, 1, 1, 0.01f);
        content = Box(view, "Content", new Vector2(0, 1), new Vector2(1, 1));
        content.pivot = new Vector2(0.5f, 1);
        var vl = content.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 12; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
        var fit = content.gameObject.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var sr = view.gameObject.AddComponent<ScrollRect>();
        sr.content = content; sr.viewport = view; sr.horizontal = false; sr.vertical = true;
        sr.scrollSensitivity = 40; sr.movementType = ScrollRect.MovementType.Clamped;
        Show(false);
    }

    public static bool IsOpen => root != null && root.activeSelf;

    /// <summary>Closes the window and removes anything of it that might be left (also a lost copy).</summary>
    public static void CloseAll(string why)
    {
        bool had = root != null;
        Close();
        int n = 0;
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<RectTransform>()))
        {
            var t = o?.TryCast<RectTransform>();
            if (t != null && t.name == "HorseFairWindow" && !string.IsNullOrEmpty(t.gameObject.scene.name)) { UnityEngine.Object.Destroy(t.gameObject); n++; }
        }
        if (had || n > 0) Plugin.L.LogInfo($"horse fair: window closed for the game's {why} ({n} left-over)");
    }

    /// <summary>Which screens are drawn over the game's dialog (to find a layer problem in the log).</summary>
    public static void LogLayers()
    {
        var parts = new List<string>();
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<Canvas>()))
        {
            var c = o?.TryCast<Canvas>();
            if (c == null || !c.isActiveAndEnabled || string.IsNullOrEmpty(c.gameObject.scene.name)) continue;
            parts.Add($"{Path(c.transform)}={c.sortingLayerID}/{c.sortingOrder}{(c.overrideSorting ? "*" : "")}");
        }
        Plugin.L.LogInfo("horse fair: screens when the export dialog opened: " + string.Join(", ", parts));
    }

    public static void Close()
    {
        if (root == null) return;
        // removed completely (not just hidden), so nothing of it can stand in front of the game's own windows
        try { EventSystem.current?.SetSelectedGameObject(null); } catch { }
        UnityEngine.Object.Destroy(root);
        root = null; confirm = null; searchBox = null; searchRow = null; clearButton = null; content = null;
        foreach (var t in pictures.Values) if (t != null) UnityEngine.Object.Destroy(t);
        pictures.Clear(); waiting.Clear(); loading.Clear();
    }

    public static void Tick()
    {
        SearchTick();
        if (buttonLabels != null && made != null && made.activeInHierarchy && Time.unscaledTime >= nextLabel)
        {
            nextLabel = Time.unscaledTime + 1f;
            var l = Tr.T("button.fair", "Horse Fair");
            foreach (var t in buttonLabels) if (t != null && t.text != l) t.text = l;
        }
        // only while the ferry is opening (its screens switch on a moment later): look for the Export button a few times
        if (lookUntil > 0)
        {
            float now = Time.unscaledTime;
            if (made != null || now > lookUntil) lookUntil = -1;
            else if (now >= nextTry && lookFerry != null) { nextTry = now + 0.5f; FerryButton(lookFerry); }
        }
        if (root == null || !root.activeSelf) return;
        var kb = UnityEngine.InputSystem.Keyboard.current;
        typing.RemoveAll(x => x == null);
        if (kb != null && kb.escapeKey.wasPressedThisFrame && !(searchBox != null && searchBox.isFocused) && !typing.Any(x => x.isFocused))
        {
            if (confirm != null) { UnityEngine.Object.Destroy(confirm); confirm = null; }
            else Close();
        }
    }

    static void Clear(bool keepSearch = false)
    {
        for (int i = content.childCount - 1; i >= 0; i--)
        {
            var c = content.GetChild(i).gameObject;
            if (keepSearch && searchRow != null && c == searchRow) continue;
            UnityEngine.Object.Destroy(c);
        }
        if (!keepSearch) searchRow = null;
        waiting.Clear();
    }

    static void Tab(Button b, bool on)
    {
        if (plaqueSprite != null) { Plaque(b.GetComponent<Image>(), on ? Orange : Color.white); return; }
        b.GetComponent<Image>().color = on ? PaperColor : Orange;
        foreach (var t in b.GetComponentsInChildren<TMP_Text>(true)) t.color = on ? Blue : Color.white;
    }

    static void Show(bool sell, bool old = false, bool challenges = false)
    {
        selling = sell; past = !sell && old; chal = !sell && !old && challenges;
        Tab(tabBuy, !sell && !past && !chal); Tab(tabPast, past); Tab(tabSell, sell); Tab(tabChal, chal);
        Clear();
        if (sell) ShowSell(); else if (chal) ShowChallenges(); else ShowBuy();
    }

    static RectTransform Row(float height, Color? color = null)
    {
        var rt = Box(content, "Row", Vector2.zero, Vector2.one, color ?? new Color(1, 1, 1, 0.4f));
        var le = rt.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = height; le.minHeight = height;
        return rt;
    }

    static RawImage Picture(RectTransform row, string key, Func<Task<byte[]>> load, float y = 10)
    {
        var pr = Box(row, "Picture", Vector2.zero, Vector2.one, Color.white);
        Place(pr, 10, y, 200, 150);
        var raw = Box(pr, "Horse", Vector2.zero, Vector2.one).gameObject.AddComponent<RawImage>();
        raw.color = new Color(1, 1, 1, 0);
        raw.raycastTarget = false;
        if (pictures.TryGetValue(key, out var tex) && tex != null) { raw.texture = tex; raw.color = Color.white; return raw; }
        if (!waiting.TryGetValue(key, out var l)) waiting[key] = l = new List<RawImage>();
        l.Add(raw);
        if (loading.Add(key))
            Task.Run(async () =>
            {
                (int w, int h, byte[] rgba) img = default;
                for (int attempt = 0; attempt < 3 && img.rgba == null; attempt++)
                {
                    if (attempt > 0) await Task.Delay(1500);      // a busy moment: try again
                    try { var b = await load(); if (b != null) img = Thumb(Png.Decode(b, key), 240); } catch { }
                }
                Runner.Main(() =>
                {
                    loading.Remove(key);
                    if (img.rgba == null || root == null || pictures.ContainsKey(key)) return;
                    var t = Png.ToTexture(img.w, img.h, img.rgba, "fair-" + key);
                    pictures[key] = t;
                    if (waiting.TryGetValue(key, out var ls))
                        foreach (var r in ls) if (r != null) { r.texture = t; r.color = Color.white; }
                    waiting.Remove(key);
                });
            });
        return raw;
    }

    /// <summary>A picture made small for its frame (worker thread): an 800×600 horse becomes 240×180 – about 20 times
    /// less memory. Box filter, so the lines stay smooth.</summary>
    static (int w, int h, byte[] rgba) Thumb((int w, int h, byte[] rgba) img, int maxW)
    {
        if (img.rgba == null || img.w <= maxW) return img;
        int f = (img.w + maxW - 1) / maxW;
        int w = img.w / f, h = img.h / f;
        var o = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int r = 0, g = 0, b = 0, a = 0;
                for (int dy = 0; dy < f; dy++)
                {
                    int row = ((y * f + dy) * img.w + x * f) * 4;
                    for (int dx = 0; dx < f; dx++, row += 4)
                    { r += img.rgba[row]; g += img.rgba[row + 1]; b += img.rgba[row + 2]; a += img.rgba[row + 3]; }
                }
                int n = f * f, i = (y * w + x) * 4;
                o[i] = (byte)(r / n); o[i + 1] = (byte)(g / n); o[i + 2] = (byte)(b / n); o[i + 3] = (byte)(a / n);
            }
        return (w, h, o);
    }

    // ---------------------------------------------------------------- buying

    static List<FairHorse> buyList, pastList;
    static List<FairHorse> Shown => past ? pastList : buyList;
    static string gender = "";          // "", "Mare", "Stallion", "Gelding"
    static string sort = "new";
    static bool hideEdited, onlyStory, onlyChallenge;
    static string search = "";
    const int PageSize = 50;
    static int showCount = PageSize;     // rows built in the list; "Show more" adds the next PageSize
    static string listKey = "";         // filters, sort and tab of the last list: when they change, start again with one page
    static TMP_InputField searchBox;
    static GameObject searchRow, clearButton;

    static void ShowBuy()
    {
        status.text = past ? Tr.T("buy.loading.past", "Looking at the horses that were at the fair…") : Tr.T("buy.loading", "Looking around the fair…");
        bool old = past;
        Fair.List(old, (list, err) =>
        {
            if (root == null || selling || chal || past != old) return;
            if (err != null) { status.text = "<color=#a0461e>" + err + "</color>"; return; }
            // own horses are known by their fair code (the fair gives every horse a new id of its own)
            if (old) pastList = list;     // past horses are only to look at: all of them, own ones too
            else buyList = list.Where(h => !Fair.State.Received.Contains(h.uuid) && !Fair.State.Sent.ContainsValue(h.id)).ToList();
            RenderBuy();
        });
    }

    /// <summary>The list with the chosen filter and order (no new question to the server).</summary>
    static void RenderBuy()
    {
        Clear(keepSearch: true);
        if (searchRow == null) SearchBar();
        if (clearButton != null) clearButton.SetActive((search ?? "").Length > 0);
        var waitingHere = past ? new List<LocalHorse>() : Fair.AtFerry();
        if (waitingHere.Count > 0)
        {
            var head = Row(50, new Color(0, 0, 0, 0));
            var ht = Text(head, "Head", Vector2.zero, Vector2.one, 28, Ink, true);
            ht.margin = new Vector4(6, 10, 0, 0);
            ht.text = Tr.T("buy.waiting", "Waiting at your ferry");
            foreach (var w in waitingHere)
            {
                var row = Row(70);
                var t = Text(row, "Info", Vector2.zero, Vector2.one, 26, Ink);
                Place(t.rectTransform, 24, 16, 1150, 44);
                t.text = Tr.F("buy.waiting.row", "<b>{name}</b>   <color=#6f655b>buy it at the ferry with <b>{buy}</b>, or send it away again</color>",
                              ("name", Esc(w.Name)), ("buy", GameWord("ui.breeder.buyHorse", "Buy horse")));
                var holder = Box(row, "Remove", Vector2.zero, Vector2.one);
                PlaceRight(holder, 14, 8, 310, 54);
                var horse = w;
                MakeButton(holder, "RemoveButton", Tr.T("buy.removeferry", "Remove from my ferry"), Red, () =>
                {
                    string msg;
                    try { Fair.RemoveFromFerry(horse); msg = Tr.F("buy.removed", "{name} is no longer at your ferry.", ("name", Esc(horse.Name))); }
                    catch (Exception e) { msg = "<color=#a0461e>" + e.Message + "</color>"; }
                    RenderBuy();
                    status.text = msg;
                }, 22);
            }
        }
        FilterBar();
        var all = Shown ?? new List<FairHorse>();
        IEnumerable<FairHorse> q = all;
        var find = (search ?? "").Trim().ToLowerInvariant();
        var byCode = find.Length > 0 ? q.FirstOrDefault(h => h.id == find) : null;
        if (byCode != null) q = new[] { byCode };            // a shared code: just that horse, whatever the filters say
        else
        {
            var f2 = find.TrimStart('#');
            if (find.Length > 0) q = q.Where(h => (h.name ?? "").ToLowerInvariant().Contains(find) || (h.farm ?? "").ToLowerInvariant().Contains(find)
                                               || (h.tag ?? "").ToLowerInvariant().Contains(f2) || (h.id ?? "").Contains(f2));
            if (gender != "") q = q.Where(h => h.gender == gender);
            if (hideEdited) q = q.Where(h => !h.edited);
            if (onlyStory) q = q.Where(h => !string.IsNullOrEmpty(h.story));
            if (onlyChallenge) q = q.Where(h => h.challenge?.tasks?.Count > 0);
        }
        q = sort switch
        {
            "pot" => q.OrderByDescending(h => (h.strength_pot ?? 0) + (h.endurance_pot ?? 0)),
            "conf" => q.OrderByDescending(h => h.trust ?? 0),
            "young" => q.OrderBy(h => h.age),
            "price" => q.OrderBy(h => h.price ?? int.MaxValue),
            "pop" => q.OrderByDescending(h => h.takes).ThenByDescending(h => h.created),
            _ => q.OrderByDescending(h => h.created),
        };
        var shown = q.ToList();
        var key = $"{past}|{find}|{gender}|{sort}|{hideEdited}|{onlyStory}|{onlyChallenge}";
        if (key != listKey) { listKey = key; showCount = PageSize; }
        status.text = find.Length > 0 && shown.Count == 0 ? Tr.F("buy.nothing", "Nothing found for \"{search}\".", ("search", Esc(search))) +
                (past ? "" : " " + Tr.T("buy.nothing.past", "Horses leave the fair after 30 days – look under Past horses."))
            : all.Count == 0 ? (past ? Tr.T("buy.nopast", "No past horses yet.") : Tr.T("buy.none", "No horses at the fair right now – come back later!"))
            : past ? (all.Count == 1
                ? Tr.F("buy.count.past1", "{shown} of {all} horse that were at the fair – their 30 days are over or the seller took them back. Only to look at: they can't be taken any more.", ("shown", shown.Count), ("all", all.Count))
                : Tr.F("buy.count.past", "{shown} of {all} horses that were at the fair – their 30 days are over or the seller took them back. Only to look at: they can't be taken any more.", ("shown", shown.Count), ("all", all.Count)))
            : all.Count == 1
                ? Tr.F("buy.count1", "{shown} of {all} horse. Every farm can take each horse once, up to 4 horses a day. You pay the price at the ferry when you take the horse in.", ("shown", shown.Count), ("all", all.Count))
                : Tr.F("buy.count", "{shown} of {all} horses. Every farm can take each horse once, up to 4 horses a day. You pay the price at the ferry when you take the horse in.", ("shown", shown.Count), ("all", all.Count));
        foreach (var h in shown.Take(showCount)) BuyRow(h);
        if (shown.Count > showCount)
        {
            var more = Row(80, new Color(0, 0, 0, 0));
            var holder = Box(more, "More", Vector2.zero, Vector2.one);
            Place(holder, 0, 12, 520, 56);
            holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(0.5f, 1);   // centred under the list
            holder.anchoredPosition = new Vector2(0, -12);
            int next = Math.Min(PageSize, shown.Count - showCount);
            MakeButton(holder, "MoreButton", Tr.F("buy.more", "Show {next} more  ({n} of {all} shown)", ("next", next), ("n", showCount), ("all", shown.Count)), Blue, () => { showCount += PageSize; RenderBuy(); }, 22);
        }
    }

    static void SearchBar()
    {
        var row = Row(64, new Color(0, 0, 0, 0));
        searchRow = row.gameObject;
        row.SetAsFirstSibling();
        var label = Text(row, "Label", Vector2.zero, Vector2.one, 24, Ink, true);
        Place(label.rectTransform, 0, 14, 120, 40);
        label.text = Tr.T("search.label", "Search:");
        var box = Box(row, "Search", Vector2.zero, Vector2.one, Color.white);
        Place(box, 120, 6, 640, 52);
        var o = box.gameObject.AddComponent<Outline>(); o.effectColor = Ink; o.effectDistance = new Vector2(2, -2);
        var area = Box(box, "Text Area", Vector2.zero, Vector2.one);
        area.offsetMin = new Vector2(14, 4); area.offsetMax = new Vector2(-14, -4);
        area.gameObject.AddComponent<RectMask2D>();
        var ph = Text(area, "Placeholder", Vector2.zero, Vector2.one, 24, Muted);
        ph.text = Tr.T("search.placeholder", "horse or farm name"); ph.fontStyle = FontStyles.Italic; ph.enableAutoSizing = false;
        ph.alignment = TextAlignmentOptions.MidlineLeft; ph.enableWordWrapping = false;
        var tx = Text(area, "Text", Vector2.zero, Vector2.one, 26, Ink);
        tx.enableAutoSizing = false; tx.alignment = TextAlignmentOptions.MidlineLeft; tx.enableWordWrapping = false;
        var input = box.gameObject.AddComponent<TMP_InputField>();
        input.textViewport = area; input.textComponent = tx; input.placeholder = ph;
        if (body != null) input.fontAsset = body;
        input.characterLimit = 40;
        try { input.onFocusSelectAll = false; } catch { }
        input.text = search ?? "";
        input.onValueChanged.AddListener((UnityEngine.Events.UnityAction<string>)(Action<string>)(v =>
        {
            search = v ?? "";
            nextSearch = Time.unscaledTime + 0.4f;     // redraw a moment after typing stops
        }));
        searchBox = input;
        var clearHolder = Box(row, "Clear", Vector2.zero, Vector2.one);
        Place(clearHolder, 775, 6, 120, 52);
        MakeButton(clearHolder, "ClearButton", Tr.T("search.clear", "Clear"), Blue, () => { search = ""; if (searchBox != null) searchBox.text = ""; RenderBuy(); }, 22);
        clearButton = clearHolder.gameObject;
        clearButton.SetActive(search.Length > 0);
    }

    static float nextSearch = -1, nextLabel;

    /// <summary>Called every frame: the list follows the search box shortly after typing stops.</summary>
    public static void SearchTick()
    {
        if (nextSearch < 0 || Time.unscaledTime < nextSearch) return;
        nextSearch = -1;
        if (root == null || selling || chal) return;
        RenderBuy();
    }

    static void FilterBar()
    {
        var row = Row(64, new Color(0, 0, 0, 0));
        float x = 0;
        void Chip(string label, bool on, Action click, float w)
        {
            var holder = Box(row, "Chip", Vector2.zero, Vector2.one);
            Place(holder, x, 6, w, 50);
            var b = MakeButton(holder, "ChipButton", label, on ? Orange : (plaqueSprite != null ? Color.white : new Color(0.93f, 0.88f, 0.78f)), click, 22);
            if (!on) foreach (var t in b.GetComponentsInChildren<TMP_Text>(true)) t.color = plaqueSprite != null ? plaqueInk : Ink;
            x += w + 8;
        }
        foreach (var (k, l) in new[] { ("", Tr.T("filter.all", "All")), ("Mare", Tr.T("filter.mares", "Mares")), ("Stallion", Tr.T("filter.stallions", "Stallions")), ("Gelding", Tr.T("filter.geldings", "Geldings")) })
            Chip(l, gender == k, () => { gender = k; RenderBuy(); }, k == "" ? 76 : 118);
        x += 20;
        foreach (var (k, l) in new[] { ("new", Tr.T("filter.newest", "Newest")), ("pop", Tr.T("filter.popular", "Popular")), ("pot", Tr.T("filter.potential", "Potential")),
                                       ("conf", Tr.T("filter.confidence", "Confidence")), ("young", Tr.T("filter.youngest", "Youngest")), ("price", Tr.T("filter.cheapest", "Cheapest")) })
            Chip(l, sort == k, () => { sort = k; RenderBuy(); }, 124);
        row = Row(64, new Color(0, 0, 0, 0));
        x = 0;
        Chip((onlyStory ? "✓ " : "") + Tr.T("filter.story", "With story"), onlyStory, () => { onlyStory = !onlyStory; RenderBuy(); }, 170);
        Chip((onlyChallenge ? "✓ " : "") + Tr.T("filter.challenge", "With challenge"), onlyChallenge, () => { onlyChallenge = !onlyChallenge; RenderBuy(); }, 210);
        x += 20;
        Chip((hideEdited ? "✓ " : "") + Tr.T("filter.hideedited", "Hide edited"), hideEdited, () => { hideEdited = !hideEdited; RenderBuy(); }, 170);
    }

    static string Stats(FairHorse h)
    {
        string S(string n, int? v, int? p) => v == null ? "" : $"{n} <b>{v}</b>" + (p != null ? $"<color=#8a7f74>/{p}</color>" : "");
        return string.Join("   ", new[] { S(GameWord("ui.stable.stats.trust", "Confidence"), h.trust, null), S(GameWord("ui.stable.stats.strength", "Strength"), h.strength, h.strength_pot),
            S(GameWord("ui.stable.stats.endurance", "Endurance"), h.endurance, h.endurance_pot) }.Where(x => x != ""));
    }

    static void BuyRow(FairHorse h)
    {
        bool hasStory = !string.IsNullOrEmpty(h.story), hasChal = h.challenge?.tasks?.Count > 0;
        int extra = (h.paint != null && h.paint.Count > 0 ? 26 : 0) + (hasStory || hasChal ? 26 : 0);     // more lines
        var row = Row(204 + extra);
        Picture(row, h.id, () => Fair.Download("/fair/img/" + h.id + ".png"), 23);
        var t = Text(row, "Info", Vector2.zero, Vector2.one, 26, Ink);
        Place(t.rectTransform, 230, 10, 960, 180 + extra);
        t.enableAutoSizing = false; t.fontSize = 24; t.lineSpacing = -8;
        t.text = $"<font=\"Heading LT Comical SDF\"><size=36>{Esc(h.name)}</size></font>" +
                 (h.edited ? "  <size=20><color=#a0461e><b>" + Tr.T("buy.edited", "EDITED") + "</b></color></size>" : "") +
                 "\n<color=#6f655b>" + Esc(GenderName(h.gender)) + " · " + Tr.F("buy.age", "{n} days old", ("n", h.age)) +
                 (h.foals > 0 ? " · " + Plural(h.foals, "buy.foal1", "{n} foal", "buy.foals", "{n} foals") : "") + "</color>" +
                 $"\n{Stats(h)}" +
                 (h.personalities?.Count > 0 ? $"\n<size=22>{string.Join(" · ", h.personalities.Select(p => Esc(PersonalityName(p))))}</size>" : "") +
                 (h.rescue?.title != null ? "\n<size=22><color=#b8456a>" + (h.rescue.rescued
                     ? (string.IsNullOrEmpty(h.rescue.by) ? Tr.F("buy.rescued", "♥ Rescued – {title}", ("title", Esc(RescueTitle(h.rescue))))
                                                          : Tr.F("buy.rescued.by", "♥ Rescued by {farm} – {title}", ("farm", Esc(h.rescue.by)), ("title", Esc(RescueTitle(h.rescue)))))
                     : Tr.F("buy.rescue", "♥ Rescue horse – {title}: the rescue goes on with you", ("title", Esc(RescueTitle(h.rescue))))) + "</color></size>" : "") +
                 (h.paint != null && h.paint.Count > 0
                     ? "\n<size=22><color=#4a6fa5>" + Tr.F("buy.paint", "Paint the Bay coat: {coats}", ("coats", Esc(string.Join(", ", h.paint)))) + "</color></size>" : "") +
                 (hasStory || hasChal ? "\n<size=22><color=#7a4f9a>" + (hasStory ? Tr.T("buy.story", "Story") : "") + (hasStory && hasChal ? " · " : "") +
                     (hasChal ? Tr.F("buy.challenge", "Challenge: {tasks}", ("tasks", Challenges.TasksInDays(h.challenge.tasks.Count, h.challenge.days))) +
                                (h.challenge.giveBack ? " · <color=#a0461e>" + Tr.T("buy.giveback", "must give back") + "</color>" : "") : "") +
                     (h.chal_done + h.chal_failed > 0 ? " <color=#8a7f74>" + Tr.F("buy.donefailed", "(done by {done}, failed by {failed})", ("done", h.chal_done), ("failed", h.chal_failed)) + "</color>" : "") + "</color></size>" : "") +
                 "\n<size=20><color=#8a7f74>" + Tr.F("buy.from", "from {farm}", ("farm", Esc(h.farm))) +
                 (past ? " · " + Tr.F("buy.since", "at the fair from {date}", ("date", DateTimeOffset.FromUnixTimeSeconds(h.created).ToLocalTime().ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture))) : "") +
                 (h.takes > 0 ? " · " + Plural(h.takes, "buy.takes1", "taken home by {n} farm", "buy.takes", "taken home by {n} farms") : "") + "</color></size>";
        var pt = Text(row, "Price", Vector2.zero, Vector2.one, 26, Ink);
        PlaceRight(pt.rectTransform, 14, 18, 270, 36);
        pt.alignment = TextAlignmentOptions.Center;
        int fee = h.price != null ? (int)Math.Round(h.price.Value * Math.Clamp(Plugin.ImportFee.Value, 0, 100) / 100.0) : 0;
        pt.text = h.price != null ? Tr.F("buy.price", "<b>{price}</b> coins", ("price", h.price)) + (fee > 0 && !past ? "<size=19><color=#8a7f74> " + Tr.F("buy.fee", "+ {fee} fee", ("fee", fee)) + "</color></size>" : "")
                                  : "<color=#8a7f74>" + Tr.T("buy.price.ferry", "price at the ferry") + "</color>";
        {
            var rb = Box(row, "Read", Vector2.zero, Vector2.one);
            PlaceRight(rb, 14, 142 + extra, 270, 46);
            MakeButton(rb, "ReadButton", hasChal ? Tr.T("buy.read.challenge", "Story & challenge") : hasStory ? Tr.T("buy.read.story", "Read its story") : Tr.T("buy.read.more", "More…"), Blue, () => Details(h, null), 20);
        }
        if (past) { pt.text = "<color=#8a7f74>" + Tr.T("buy.gone", "no longer at the fair") + "</color>"; pt.fontSize = 22; return; }
        var holder = Box(row, "Take", Vector2.zero, Vector2.one);
        PlaceRight(holder, 14, 66, 270, 70);
        Button b = null;
        b = MakeButton(holder, "TakeButton", Tr.T("buy.bring", "Bring to my ferry"), Green, () =>
        {
            if (hasChal) { Details(h, b); return; }        // a challenge: read it and accept it first
            Bring(h, b);
        }, 24);
    }

    static void Bring(FairHorse h, Button b)
    {
        {
            b.interactable = false;
            status.text = Tr.F("buy.bringing", "Bringing {name} to your ferry…", ("name", Esc(h.name)));
            Fair.Take(h, err =>
            {
                if (root == null) return;
                if (err != null) { status.text = "<color=#a0461e>" + Esc(ErrText(err)) + "</color>"; if (b != null) b.interactable = true; return; }
                if (b != null) foreach (var l in b.GetComponentsInChildren<TMP_Text>(true)) l.text = Tr.T("buy.atferry", "At your ferry ✓");
                var import = GameWord("ui.breeder.importHorse", "Import Horse");
                status.text = Tr.F("buy.brought", "<color=#2f6f1f><b>{name} is waiting at your ferry!</b></color> Close the fair and use <b>{import}</b> at the ferry to take it in.",
                                   ("name", Esc(h.name)), ("import", import));
                try { NotificationManager.i?.ShowToast(Tr.F("toast.brought", "{name} is waiting at the ferry ({import})", ("name", Esc(h.name)), ("import", import)), 6f, 0f); } catch { }
            });
        }
    }

    /// <summary>The horse's story and challenge. With a take button: the buyer accepts the challenge here.</summary>
    static void Details(FairHorse h, Button take)
    {
        var list = Panel("Details", 1200, 860, out var box);
        Words(box, 40, 28, 1060, 56, 40, Ink, Esc(h.name) + " <size=24><color=#6f655b>" + Tr.F("buy.from", "from {farm}", ("farm", Esc(h.farm))) + "</color></size>", true);
        if (!string.IsNullOrEmpty(h.story))
        {
            var sh = Line(list, 44);
            Words(sh, 0, 6, 1100, 38, 28, Ink, Tr.T("details.story", "Its story"), true);
            var st = Text(Line(list, 0), "Story", Vector2.zero, Vector2.one, 24, Ink);
            st.enableAutoSizing = false; st.richText = false; st.text = h.story;
            var le = st.transform.parent.GetComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = Math.Max(40, st.GetPreferredValues(h.story, 1120, 0).y + 10);
        }
        var c = h.challenge;
        if (c?.tasks?.Count > 0)
        {
            var ch = Line(list, 56);
            Words(ch, 0, 14, 1100, 40, 28, Ink, Plural(c.days, "details.challenge1", "The challenge – {n} game day from the day you buy it", "details.challenge", "The challenge – {n} game days from the day you buy it"), true);
            foreach (var t in c.tasks)
                Words(Line(list, 36), 20, 2, 1080, 34, 24, Ink, "• " + Challenges.Text(t));
            if (c.giveBack)
                Words(Line(list, 70), 0, 8, 1120, 62, 23, Red, Tr.T("details.giveback", "<b>⚠ Must give back:</b> if the challenge isn't done in time, the horse leaves your farm and goes back to the fair – the money you paid is gone."));
            if (h.chal_done + h.chal_failed > 0)
                Words(Line(list, 36), 0, 2, 1100, 34, 22, Muted, Plural(h.chal_done, "details.donefailed1", "Done by {n} farm, failed by {failed}.", "details.donefailed", "Done by {n} farms, failed by {failed}.", ("failed", h.chal_failed)));
            Words(Line(list, 64), 0, 8, 1120, 56, 21, Muted, Tr.T("details.starts", "The challenge starts when you buy the horse at the ferry. Progress is under \"Your challenges\" in the Horse Fair; staff care doesn't count where it says \"yourself\"."));
        }
        int fee = h.price != null ? (int)Math.Round(h.price.Value * Math.Clamp(Plugin.ImportFee.Value, 0, 100) / 100.0) : 0;
        if (fee > 0 && take != null)
            Words(Line(list, 40), 0, 6, 1100, 34, 22, Muted, Tr.F("details.fee", "Horse Fair fee when you buy it at the ferry: about <b>{fee} coins</b> ({pct}%) on top of its price.", ("fee", fee), ("pct", Plugin.ImportFee.Value)));
        SmallButton(box, 40, 764, 200, 72, GameWord("ui.close", "Close"), Red, () => { UnityEngine.Object.Destroy(confirm); confirm = null; }, 26);
        if (!past)
        {
            // one button: something about this horse isn't OK (story, picture, name) – the admin looks at it
            Button rh = null;
            rh = SmallButton(box, 260, 764, 260, 72, Tr.T("details.report", "Report horse"), Blue, () =>
            {
                rh.interactable = false;
                Fair.Report(h.id, "horse", err => { if (rh != null) SetLabel(rh, err == null ? Tr.T("details.reported", "Reported ✓") : Tr.T("details.notsent", "Couldn't send")); });
            }, 22);
        }
        if (take != null && take.interactable)
            SmallButton(box, 760, 764, 400, 72, c?.tasks?.Count > 0 ? Tr.T("details.accept", "Accept – bring it to my ferry") : Tr.T("buy.bring", "Bring to my ferry"), Green, () =>
            {
                UnityEngine.Object.Destroy(confirm); confirm = null;
                Bring(h, take);
            }, 24);
    }

    /// <summary>Tab "Challenges": this farm's horses from the fair with a challenge, and their progress.</summary>
    static void ShowChallenges()
    {
        var mine = Challenges.ForWindow().ToList();
        status.text = Tr.T("mine.status", "Horses you bought from the fair in this save – their stories and challenges, newest first.");
        if (mine.Count == 0)
        {
            var r = Row(90);
            var t0 = Text(r, "None", Vector2.zero, Vector2.one, 24, Muted);
            t0.margin = new Vector4(18, 14, 18, 10);
            t0.text = Tr.T("mine.none", "Nothing yet. When you buy a horse with a story or a challenge from the fair, it shows up here – a challenge starts on the day you buy the horse.");
            return;
        }
        int today = Challenges.Today;
        foreach (var t in mine)
        {
            var row = Row(70 + 40 * t.Tasks.Count);
            int left = t.Deadline - today;
            string state = t.Status switch
            {
                "running" => Tr.F("mine.day", "day {day} of {days}", ("day", Math.Max(1, today - t.Start)), ("days", t.Days)) + " · <b>" +
                             (left > 0 ? Plural(left, "mine.left1", "{n} day left", "mine.left", "{n} days left") : Tr.T("mine.lastday", "last day!")) + "</b>" +
                             (t.GiveBack ? " · <color=#a0461e>" + Tr.T("buy.giveback", "must give back") + "</color>" : ""),
                "done" => "<color=#2f6f1f><b>" + Tr.T("mine.done", "✓ challenge completed!") + "</b></color>",
                "story" => "<color=#6f655b>" + Tr.T("mine.story", "its story") + "</color>",
                "leaving" => "<color=#a0461e>" + Tr.F("mine.leaving", "failed ({why}) – goes back to the fair after its foal is born", ("why", Esc(t.Why))) + "</color>",
                _ => "<color=#a0461e>" + Tr.F("mine.failed", "not completed – {why}", ("why", Esc(t.Why))) + "</color>",
            };
            var text = $"<font=\"Heading LT Comical SDF\"><size=30>{Esc(t.Name)}</size></font>   <color=#6f655b>" + Tr.F("buy.from", "from {farm}", ("farm", Esc(t.Farm))) + $"</color> · {state}";
            foreach (var x in t.Tasks)
                text += $"\n<size=22>• {Challenges.Text(x)} – {Challenges.Progress(t, x)}</size>";
            var tt = Text(row, "Info", Vector2.zero, Vector2.one, 24, Ink);
            Place(tt.rectTransform, 24, 10, 1150, 56 + 40 * t.Tasks.Count);
            tt.enableAutoSizing = false; tt.fontSize = 24; tt.text = text;
            var item = t;
            if (!string.IsNullOrEmpty(t.Story))
            {
                var sh = Box(row, "Story", Vector2.zero, Vector2.one);
                PlaceRight(sh, 204, 12, 200, 50);
                MakeButton(sh, "StoryButton", Tr.T("mine.read", "Read story"), Blue, () => ReadStory(item), 22);
            }
            if (t.Status == "running" || t.Status == "leaving") continue;
            var holder = Box(row, "Remove", Vector2.zero, Vector2.one);
            PlaceRight(holder, 14, 12, 180, 50);
            MakeButton(holder, "RemoveButton", Tr.T("mine.remove", "Remove"), Red, () => { Challenges.Remove(item); Show(false, false, true); }, 22);
        }
    }

    static void ReadStory(Tracked t)
    {
        var list = Panel("Story", 1200, 760, out var box);
        Words(box, 40, 28, 1060, 56, 40, Ink, Esc(t.Name) + " <size=24><color=#6f655b>" + Tr.F("buy.from", "from {farm}", ("farm", Esc(t.Farm))) + "</color></size>", true);
        var st = Text(Line(list, 0), "Story", Vector2.zero, Vector2.one, 24, Ink);
        st.enableAutoSizing = false; st.richText = false; st.text = t.Story;
        var le = st.transform.parent.GetComponent<LayoutElement>();
        le.preferredHeight = le.minHeight = Math.Max(40, st.GetPreferredValues(t.Story, 1120, 0).y + 10);
        SmallButton(box, 40, 664, 200, 72, GameWord("ui.close", "Close"), Red, () => { UnityEngine.Object.Destroy(confirm); confirm = null; }, 26);
    }

    static string Esc(string s) => (s ?? "").Replace("<", "‹").Replace(">", "›");

    static string GameWord(string key, string en) => Challenges.GameWord(key, en);

    /// <summary>"Mare" / "Stallion" / "Gelding" (the server's and the files' English word, also used for the filter)
    /// in the game's language; anything else as it is.</summary>
    static string GenderName(string g) => g switch
    {
        "Mare" => Tr.T("gender.mare", "Mare"), "Stallion" => Tr.T("gender.stallion", "Stallion"), "Gelding" => Tr.T("gender.gelding", "Gelding"), _ => g,
    };

    // the server's English names of the game's personalities (same order as the game's list) and the game's keys
    static readonly string[] PersonalityEn = { "Easy keeper", "Hard keeper", "Snacky", "Cuddly", "Neat freak", "Mud lover", "Sure-footed",
        "Injury prone", "Good mom", "Good inheriter", "Bad inheriter", "Rebellious", "Energetic", "Chill" };
    static readonly string[] PersonalityKey = { "EASY_KEEPER", "HARD_KEEPER", "SNACKY", "CUDDLY", "NEAT_FREAK", "MUD_LOVER", "SURE_FOOTED",
        "INJURY_PRONE", "GOOD_MOM", "GOOD_INHERITER", "BAD_INHERITER", "REBELLIOUS", "ENERGETIC", "CHILL" };

    /// <summary>A personality from the server, in the game's language (the game's own word).</summary>
    static string PersonalityName(string p)
    {
        int i = Array.IndexOf(PersonalityEn, p);
        return i < 0 ? p : GameWord("Personality." + PersonalityKey[i], p);
    }

    /// <summary>A Rescue Horses story title (the server has the English one): fair.rescue.&lt;origin&gt; in our file.</summary>
    static string RescueTitle(FairRescue r)
    {
        var o = r?.origin ?? "";
        if (o.Length == 0 || o.Length > 24 || !o.All(c => c >= 'a' && c <= 'z')) return r?.title;
        return Tr.T("fair.rescue." + o, r.title);
    }

    /// <summary>An error for the status line: "banned: …" (the server's reason stays as it is) in the game's language.</summary>
    static string ErrText(string err) => err != null && err.StartsWith("banned: ")
        ? Tr.F("error.banned", "banned: {why}", ("why", err.Substring(8))) : err;

    static string Plural(int n, string key1, string en1, string key, string en, params (string name, object value)[] more)
    {
        var args = new List<(string, object)> { ("n", n) };
        args.AddRange(more);
        return n == 1 ? Tr.F(key1, en1, args.ToArray()) : Tr.F(key, en, args.ToArray());
    }

    // ---------------------------------------------------------------- selling

    // translators: must keep the meaning "bad words mean an automatic ban"
    static string Warning => Tr.T("sell.warning", "<b>⚠ Check every name first!</b> Horse names, foal names, your rider name, your farm name and the story are checked when a horse goes to the fair. A swear word or insult – in any language, also hidden like sh1t or s.h.i.t – or contact details in the story mean the horse is refused and you are <b>banned automatically</b> from the Horse Fair and the world leaderboard.");

    static void ShowSell()
    {
        var w = Row(120, WarnBg);
        var wt = Text(w, "Warning", Vector2.zero, Vector2.one, 25, Red);
        wt.margin = new Vector4(18, 12, 18, 10);
        wt.text = Warning;

        var mine = Fair.Exported();
        var head = Row(56, new Color(0, 0, 0, 0));
        var ht = Text(head, "Head", Vector2.zero, Vector2.one, 30, Ink, true);
        ht.margin = new Vector4(6, 12, 0, 0);
        ht.text = Tr.T("sell.exported", "Your exported horses");
        if (mine.Count == 0 && Fair.ExportedNotReady().Count == 0)
        {
            var r = Row(90);
            var t = Text(r, "None", Vector2.zero, Vector2.one, 24, Muted);
            t.margin = new Vector4(18, 14, 18, 10);
            t.text = Tr.F("sell.none", "No exported horses yet. Use <b>{export}</b> at the ferry first (the game pays you the horse's value) – then the horse shows up here and you can send it to the fair. <size=20>(The game writes the horse's details file when it starts the next time: if a horse is missing here, restart the game.)</size>",
                          ("export", GameWord("ui.breeder.exportHorse", "Export Horse")));
        }
        foreach (var h in mine) SellRow(h);
        foreach (var name in Fair.ExportedNotReady())
        {
            var r = Row(84);
            var t = Text(r, "NotReady", Vector2.zero, Vector2.one, 24, Ink);
            t.margin = new Vector4(18, 12, 18, 10);
            t.text = Tr.F("sell.notready", "<b>{name}</b>   <color=#6f655b>exported just now – the game finishes this horse's file when it starts the next time. <b>Restart the game</b>, then you can send it to the fair.</color>",
                          ("name", Esc(name)));
        }

        var head2 = Row(56, new Color(0, 0, 0, 0));
        var h2 = Text(head2, "Head2", Vector2.zero, Vector2.one, 30, Ink, true);
        h2.margin = new Vector4(6, 12, 0, 0);
        h2.text = Tr.T("sell.atfair", "Your horses at the fair");
        status.text = "";
        Fair.Mine((list, err) =>
        {
            if (root == null || !selling) return;
            if (err != null)
            {
                var r = Row(60);
                var t = Text(r, "Error", Vector2.zero, Vector2.one, 24, Red);
                t.margin = new Vector4(18, 14, 18, 10);
                t.text = Tr.F("sell.noreach", "Couldn't reach the Horse Fair: {why}", ("why", Esc(ErrText(err))));
                return;
            }
            if (list.Count == 0)
            {
                var r = Row(60);
                var t = Text(r, "None", Vector2.zero, Vector2.one, 24, Muted);
                t.margin = new Vector4(18, 14, 18, 10);
                t.text = Tr.T("sell.noneyet", "None yet.");
            }
            foreach (var m in list.Where(m => !m.removed || m.takes > 0)) MineRow(m);
        });
    }

    static void SellRow(LocalHorse h)
    {
        var row = Row(196);
        Picture(row, "local-" + h.Uuid, () => Task.FromResult(File.ReadAllBytes(h.Png)), 23);
        var t = Text(row, "Info", Vector2.zero, Vector2.one, 26, Ink);
        Place(t.rectTransform, 230, 14, 1000, 176);
        t.lineSpacing = -6;
        t.enableAutoSizing = false; t.fontSize = 24;
        t.text = $"<font=\"Heading LT Comical SDF\"><size=34>{Esc(h.Name)}</size></font>\n<color=#6f655b>" + GenderName(h.Gender) + " · " + Tr.F("buy.age", "{n} days old", ("n", h.Age)) + "</color>";
        var rec = Fair.RescueRecord(h.Uuid);
        if (rec != null)
            t.text += rec.TryGetValue("rescued", out var rd) && rd is bool b2 && b2
                ? "\n<size=22><color=#b8456a>" + Tr.T("sell.rescued", "♥ Rescued – its rescue story goes along") + "</color></size>"
                : "\n<size=22><color=#b8456a>" + Tr.T("sell.rescue", "♥ Rescue horse – a buyer with Rescue Horses continues the rescue") + "</color></size>";
        try
        {
            if (File.ReadAllText(h.Json).Contains("\"paintTheBay\""))
                t.text += "\n<size=22><color=#4a6fa5>" + Tr.T("sell.paint", "Paint the Bay coat – it goes along to buyers who have Paint the Bay") + "</color></size>";
        }
        catch { }
        drafts.TryGetValue(h.Uuid, out var dr);
        if (dr != null && (!string.IsNullOrWhiteSpace(dr.Story) || dr.Spec != null))
            t.text += "\n<size=22><color=#7a4f9a>" + (string.IsNullOrWhiteSpace(dr.Story) ? "" : Tr.T("sell.story", "Story ✓")) +
                      (!string.IsNullOrWhiteSpace(dr.Story) && dr.Spec != null ? " · " : "") +
                      (dr.Spec != null ? Tr.F("buy.challenge", "Challenge: {tasks}", ("tasks", Challenges.TasksInDays(dr.Spec.tasks.Count, dr.Spec.days))) +
                                         (dr.Spec.giveBack ? " · " + Tr.T("buy.giveback", "must give back") : "") : "") + "</color></size>";
        int? price = Fair.PriceOf(h.Uuid);
        int fee = price == null ? 0 : (int)Math.Round(price.Value * Math.Clamp(Plugin.ExportFee.Value, 0, 100) / 100.0);
        if (fee > 0) t.text += "\n<size=20><color=#8a7f74>" + Tr.F("sell.fee", "Horse Fair fee: {fee} coins ({pct}%)", ("fee", fee), ("pct", Plugin.ExportFee.Value)) + "</color></size>";
        var holder = Box(row, "Send", Vector2.zero, Vector2.one);
        PlaceRight(holder, 14, 24, 270, 70);
        Button b = null;
        b = MakeButton(holder, "SendButton", Tr.T("sell.send", "Send to the fair"), Orange, () =>
        {
            drafts.TryGetValue(h.Uuid, out var d);
            b.interactable = false;
            status.text = Tr.F("sell.sending", "Sending {name} to the fair…", ("name", Esc(h.Name)));
            Fair.Sell(h, d?.Story, d?.Spec, err =>
            {
                if (root == null) return;
                if (err != null && !err.StartsWith("fee:"))
                {
                    status.text = "<color=#a0461e>" + ErrText(err) + "</color>";
                    b.interactable = !err.StartsWith("banned");
                    return;
                }
                Show(true);
                status.text = Tr.F("sell.sent", "<color=#2f6f1f><b>{name} is at the fair now!</b></color>", ("name", Esc(h.Name))) +
                              (err != null ? "  " + Tr.F("sell.sent.fee", "Horse Fair fee: {fee} coins.", ("fee", err.Substring(4))) : "");
            });
        }, 24);
        var sc = Box(row, "Story", Vector2.zero, Vector2.one);
        PlaceRight(sc, 14, 102, 270, 46);
        MakeButton(sc, "StoryButton", Tr.T("buy.read.challenge", "Story & challenge") + (dr != null ? " ✓" : ""), Blue, () => StoryForm(h), 20);
    }

    static Dictionary<string, Draft> drafts => Fair.State.Drafts;

    // ---------------------------------------------------------------- the selling form (story + challenge)

    /// <summary>A small panel over the window (paper, outline) with a scrolling list inside; returns the list.</summary>
    static RectTransform Panel(string name, float w, float h, out RectTransform box)
    {
        if (confirm != null) UnityEngine.Object.Destroy(confirm);
        var dim = Box(root.transform, name, Vector2.zero, Vector2.one, new Color(0.08f, 0.06f, 0.05f, 0.55f));
        confirm = dim.gameObject;
        var p = Box(dim, "Box", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), PaperColor);
        Paper(p.GetComponent<Image>());
        var hr = root.GetComponent<RectTransform>().rect;
        float k = Math.Min(1f, Math.Min(hr.width * 0.96f / w, hr.height * 0.96f / h));
        p.sizeDelta = new Vector2(w, h); p.localScale = new Vector3(k, k, 1);
        var o = p.gameObject.AddComponent<Outline>(); o.effectColor = Ink; o.effectDistance = new Vector2(4, -4);
        box = p;
        // a small × in the corner closes it, like the Leaderboard's result box
        var xh = Box(p, "X", Vector2.zero, Vector2.one);
        PlaceRight(xh, 18, 18, 52, 52);
        MakeButton(xh, "XButton", "×", Red, () => { if (confirm != null) UnityEngine.Object.Destroy(confirm); confirm = null; }, 34);
        var view = Box(p, "View", Vector2.zero, Vector2.one);
        view.offsetMin = new Vector2(36, 120); view.offsetMax = new Vector2(-40, -90);
        view.gameObject.AddComponent<RectMask2D>();
        var img = view.gameObject.AddComponent<Image>(); img.color = new Color(1, 1, 1, 0.01f);
        var list = Box(view, "List", new Vector2(0, 1), new Vector2(1, 1));
        list.pivot = new Vector2(0.5f, 1);
        var vl = list.gameObject.AddComponent<VerticalLayoutGroup>();
        vl.spacing = 6; vl.childControlHeight = true; vl.childControlWidth = true; vl.childForceExpandHeight = false;
        list.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        var sr = view.gameObject.AddComponent<ScrollRect>();
        sr.content = list; sr.viewport = view; sr.horizontal = false; sr.vertical = true;
        sr.scrollSensitivity = 40; sr.movementType = ScrollRect.MovementType.Clamped;
        return list;
    }

    static RectTransform Line(RectTransform list, float height)
    {
        var rt = Box(list, "Line", Vector2.zero, Vector2.one);
        var le = rt.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = height; le.minHeight = height;
        return rt;
    }

    static TextMeshProUGUI Words(RectTransform parent, float x, float y, float w, float h, float size, Color color, string text, bool head = false)
    {
        var t = Text(parent, "Words", Vector2.zero, Vector2.one, size, color, head);
        Place(t.rectTransform, x, y, w, h);
        t.enableAutoSizing = false; t.fontSize = size; t.text = text;
        return t;
    }

    static Button SmallButton(RectTransform parent, float x, float y, float w, float h, string label, Color color, Action click, float size = 22)
    {
        var holder = Box(parent, "Holder", Vector2.zero, Vector2.one);
        Place(holder, x, y, w, h);
        return MakeButton(holder, "Button", label, color, click, size);
    }

    static void SetLabel(Button b, string text) { foreach (var l in b.GetComponentsInChildren<TMP_Text>(true)) l.text = text; }

    static TMP_InputField TextBox(RectTransform parent, float x, float y, float w, float h, string placeholder, int limit, bool multi)
    {
        var box = Box(parent, "Input", Vector2.zero, Vector2.one, Color.white);
        Place(box, x, y, w, h);
        var o = box.gameObject.AddComponent<Outline>(); o.effectColor = Ink; o.effectDistance = new Vector2(2, -2);
        var area = Box(box, "Text Area", Vector2.zero, Vector2.one);
        area.offsetMin = new Vector2(14, 8); area.offsetMax = new Vector2(-14, -8);
        area.gameObject.AddComponent<RectMask2D>();
        var ph = Text(area, "Placeholder", Vector2.zero, Vector2.one, 24, Muted);
        ph.text = placeholder; ph.fontStyle = FontStyles.Italic; ph.enableAutoSizing = false;
        var tx = Text(area, "Text", Vector2.zero, Vector2.one, 24, Ink);
        tx.enableAutoSizing = false; tx.enableWordWrapping = multi; tx.richText = false;
        var input = box.gameObject.AddComponent<TMP_InputField>();
        input.textViewport = area; input.textComponent = tx; input.placeholder = ph;
        if (body != null) input.fontAsset = body;
        input.characterLimit = limit;
        input.lineType = multi ? TMP_InputField.LineType.MultiLineNewline : TMP_InputField.LineType.SingleLine;
        input.richText = false;
        try { input.onFocusSelectAll = false; } catch { }
        typing.Add(input);
        return input;
    }

    static readonly List<TMP_InputField> typing = new();     // Esc while typing doesn't close the window

    /// <summary>« ‹ value › » – the small steps by 1 (or 10, 100…), the big ones by ten small steps.</summary>
    static void Stepper(RectTransform parent, float x, float y, Func<int> get, Action<int> set, int min, int max, Func<int, string> show)
    {
        TextMeshProUGUI val = null;
        int Step(int v) => v < 100 ? 1 : v < 1000 ? 10 : v < 10000 ? 100 : 1000;
        void Change(int dir, int times)
        {
            int v = get();
            for (int i = 0; i < times; i++) v = Math.Clamp(v + dir * Step(dir > 0 ? v : Math.Max(min, v - 1)), min, max);
            set(v); val.text = show(v);
        }
        SmallButton(parent, x, y, 48, 46, "«", Blue, () => Change(-1, 10), 24);
        SmallButton(parent, x + 52, y, 48, 46, "‹", Blue, () => Change(-1, 1), 24);
        val = Words(parent, x + 104, y + 8, 150, 40, 24, Ink, show(get()));
        val.alignment = TextAlignmentOptions.Top;
        SmallButton(parent, x + 258, y, 48, 46, "›", Blue, () => Change(1, 1), 24);
        SmallButton(parent, x + 310, y, 48, 46, "»", Blue, () => Change(1, 10), 24);
    }

    /// <summary>The seller's story and challenge for an exported horse (kept until the horse is sent).</summary>
    static void StoryForm(LocalHorse h)
    {
        var hd = Fair.ExportedData(h.Uuid);
        int gender = h.Gender == "Mare" ? 0 : h.Gender == "Stallion" ? 1 : 2;
        drafts.TryGetValue(h.Uuid, out var old);
        var on = new Dictionary<string, ChallengeTask>();
        var values = new Dictionary<string, ChallengeTask>();
        int days = old?.Spec?.days ?? 14; bool giveBack = old?.Spec?.giveBack ?? false;
        var list = Panel("StoryForm", 1400, 960, out var box);
        var title = Words(box, 40, 28, 1250, 56, 40, Ink, Tr.F("form.title", "{name}'s story and challenge", ("name", Esc(h.Name))), true);

        var sh = Line(list, 44);
        Words(sh, 0, 8, 1300, 36, 28, Ink, Tr.T("details.story", "Its story") + " <size=22><color=#6f655b>" + Tr.T("form.story.note", "(optional – up to 600 letters, also checked for bad words)") + "</color></size>", true);
        var sl = Line(list, 170);
        var story = TextBox(sl, 6, 6, 1290, 156, Tr.T("form.story.placeholder", "Where does it come from? What is it like? Write anything you like – or nothing."), 600, true);
        if (old?.Story != null) story.text = old.Story;

        var ch = Line(list, 80);
        Words(ch, 0, 10, 1300, 36, 28, Ink, Tr.T("form.challenge", "A challenge for the new owner") + " <size=22><color=#6f655b>" + Tr.T("form.optional", "(optional)") + "</color></size>", true);
        Words(ch, 0, 46, 1300, 34, 21, Muted, Tr.T("form.challenge.help", "Tick what the new owner must do. Any numbers are allowed – the grey hints are only rough guesses."));

        var hints = new List<Action>();
        foreach (var k in Challenges.Kinds)
        {
            if (k.Who == "nogelding" && gender == 2 || k.Who == "stallion" && gender != 1) continue;
            var kind = k;
            // Strength and Endurance can't go above the horse's potential
            int max = hd == null ? k.Max : k.Id == "str" ? Math.Max(1, hd.strengthPotential) : k.Id == "end" ? Math.Max(1, hd.endurancePotential) : k.Max;
            var prev = old?.Spec?.tasks?.FirstOrDefault(x => x.type == k.Id);
            var task = values[k.Id] = prev ?? new ChallengeTask { type = k.Id, value = Math.Min(k.Default, max), count = k.Default, rank = 1, disc = "any" };
            if (prev != null) on[k.Id] = task;
            bool place = k.Id == "place";
            var row = Line(list, place ? 104 : 58);
            Button tick = null;
            tick = SmallButton(row, 0, 6, 50, 46, on.ContainsKey(k.Id) ? "✓" : "", Green, () =>
            {
                if (on.Remove(kind.Id)) SetLabel(tick, ""); else { on[kind.Id] = task; SetLabel(tick, "✓"); }
                Tab(tick, on.ContainsKey(kind.Id));
            }, 28);
            Tab(tick, on.ContainsKey(k.Id));
            var lbl = Words(row, 64, 14, 480, 40, 24, Ink, Challenges.Label(kind));
            if (Tr.Code != "EN") { lbl.enableAutoSizing = true; lbl.fontSizeMin = 16; lbl.fontSizeMax = 24; }     // longer names in other languages get smaller
            var hint = Words(row, place ? 64 : 920, place ? 62 : 6, place ? 1230 : 380, place ? 40 : 54, 19, Muted, "");
            hint.enableWordWrapping = true;
            if (Tr.Code != "EN") { hint.enableAutoSizing = true; hint.fontSizeMin = 13; hint.fontSizeMax = 19; }    // longer hints get smaller
            void Hint()
            {
                var d = Challenges.Difficulty(task, days, hd);
                string now = hd == null ? "" : kind.Id switch
                {
                    "conf" => Tr.F("form.now", "now {n}.", ("n", hd.trust)) + " ",
                    "str" => Tr.F("form.now.pot", "now {n}/{pot}.", ("n", hd.strength), ("pot", hd.strengthPotential)) + " ",
                    "end" => Tr.F("form.now.pot", "now {n}/{pot}.", ("n", hd.endurance), ("pot", hd.endurancePotential)) + " ",
                    "heal" => hd.medicalConditions != null && hd.medicalConditions.Count > 0 ? "" : Tr.T("form.healthy", "It is healthy now.") + " ",
                    "personality" => hd.personalitiesTested ? Tr.T("form.known", "Known already – easy.") + " " : "", _ => "",
                };
                hint.text = now + Challenges.HintOf(kind) + (d != "" ? $"  <b>{d}</b>" : "");
            }
            hints.Add(Hint);
            Hint();
            if (kind.Param != null)
            {
                bool isValue = kind.Param == "value";
                Stepper(row, 540, 6, () => isValue ? task.value : task.count, v => { if (isValue) task.value = v; else task.count = v; Hint(); },
                        kind.Min, max, v => kind.Id == "pot" ? v + "%" : v.ToString("N0").Replace(",", " "));
            }
            if (place)
            {
                Button rank = null, disc = null;
                string RankName() => task.rank == 1 ? Tr.T("form.first", "1st place") : Tr.T("form.top3", "Top 3");
                string DiscLabel() => task.disc == "any" ? Tr.T("form.anyclass", "Any class") : Challenges.DiscName(task.disc);
                rank = SmallButton(row, 920, 6, 170, 46, RankName(), Orange, () =>
                {
                    task.rank = task.rank == 1 ? 3 : 1; SetLabel(rank, RankName()); Hint();
                }, 22);
                disc = SmallButton(row, 1100, 6, 200, 46, DiscLabel(), Orange, () =>
                {
                    int i = (Array.IndexOf(Challenges.Discs, task.disc) + 1) % Challenges.Discs.Length;
                    task.disc = Challenges.Discs[i];
                    SetLabel(disc, DiscLabel());
                }, 22);
            }
        }

        var dr = Line(list, 60);
        Words(dr, 0, 14, 520, 40, 24, Ink, "<b>" + Tr.T("form.time", "Time for the challenge") + "</b>");
        Stepper(dr, 540, 6, () => days, v => { days = v; foreach (var a in hints) a(); }, 1, 365, v => Plural(v, "form.day1", "{n} day", "form.days", "{n} days"));
        Words(dr, 920, 6, 380, 54, 19, Muted, Tr.T("form.time.help", "Game days, counted from the day the new owner buys it.")).enableWordWrapping = true;

        var gb = Line(list, 70);
        Button gbt = null;
        gbt = SmallButton(gb, 0, 8, 50, 46, giveBack ? "✓" : "", Red, () => { giveBack = !giveBack; SetLabel(gbt, giveBack ? "✓" : ""); Tab(gbt, giveBack); }, 28);
        Tab(gbt, giveBack);
        Words(gb, 64, 8, 1230, 60, 23, Ink, Tr.T("form.giveback", "<b>Must give it back</b> if the challenge isn't done in time: the horse leaves the new owner's farm and goes back to the fair – <color=#a0461e>and the money they paid is gone</color>."));

        Words(box, 40, 876, 760, 70, 21, Muted, Tr.F("form.notsent", "Nothing is sent yet: <b>{save}</b>, then press <b>{send}</b>.",
              ("save", Tr.T("form.save", "Save")), ("send", Tr.T("sell.send", "Send to the fair")))).enableWordWrapping = true;
        SmallButton(box, 820, 864, 200, 72, GameWord("ui.cancel", "Cancel"), Red, () => { UnityEngine.Object.Destroy(confirm); confirm = null; }, 26);
        SmallButton(box, 1040, 864, 320, 72, Tr.T("form.save", "Save"), Green, () =>
        {
            ChallengeSpec spec = on.Count == 0 ? null : new ChallengeSpec
            {
                days = days, giveBack = giveBack,
                tasks = Challenges.Kinds.Where(k => on.ContainsKey(k.Id)).Select(k => on[k.Id]).ToList(),
            };
            var text = (story.text ?? "").Trim();
            if (spec == null && text.Length == 0) drafts.Remove(h.Uuid);
            else drafts[h.Uuid] = new Draft { Story = text, Spec = spec };
            Fair.SaveStatePublic();
            UnityEngine.Object.Destroy(confirm); confirm = null;
            Show(true);
            status.text = Tr.F("form.saved", "Saved – press <b>{send}</b> when {name} is ready.", ("send", Tr.T("sell.send", "Send to the fair")), ("name", Esc(h.Name)));
        }, 26);
    }

    static void MineRow(MyListing m)
    {
        var row = Row(90);
        var t = Text(row, "Info", Vector2.zero, Vector2.one, 26, Ink);
        Place(t.rectTransform, 24, 14, 1150, 70);
        string homes = m.takes > 0 ? "<color=#2f6f1f>" + Plural(m.takes, "buy.takes1", "taken home by {n} farm", "buy.takes", "taken home by {n} farms") + " ♥</color>"
                                   : "<color=#6f655b>" + Tr.T("sell.nobody", "nobody yet") + "</color>";
        string what = m.expired ? "<color=#8a7f74>" + Tr.T("sell.over", "the fair is over for this horse") + $"</color> · {homes}"
                    : m.removed ? "<color=#8a7f74>" + Tr.T("sell.takenback", "taken back") + $"</color> · {homes}"
                    : "<color=#6f655b>" + Tr.T("sell.atthefair", "at the fair") + $"</color> · {homes}";
        t.text = $"<b>{Esc(m.name)}</b>   {what}";
        bool away = m.removed && Fair.StillAway(m.id);
        if (away) t.text = $"<b>{Esc(m.name)}</b>   <color=#8a7f74>" + Tr.T("sell.takenoff", "taken off the fair") + $"</color> · {homes}";
        if (m.removed && !away) return;
        var holder = Box(row, "Back", Vector2.zero, Vector2.one);
        PlaceRight(holder, 14, 12, 270, 64);
        Button b = null;
        b = MakeButton(holder, "BackButton", away ? Tr.T("sell.bringhome", "Bring it home") : Tr.T("sell.takeback", "Take back"), Blue, () =>
        {
            b.interactable = false;
            Fair.Withdraw(m, err =>
            {
                if (root == null) return;
                status.text = err != null ? "<color=#a0461e>" + Esc(ErrText(err)) + "</color>"
                                          : Tr.F("sell.back", "{name} is back at your ferry ({import}).", ("name", Esc(m.name)), ("import", GameWord("ui.breeder.importHorse", "Import Horse")));
                Show(true);
            });
        }, 24);
    }
}
