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
    static Button tabBuy, tabSell;
    static TMP_FontAsset body, heading;
    static bool selling;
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
        string Tr(string k) { try { return Lang.gs(k); } catch { return k; } }
        var exportNames = new[] { "ui.breeder.exportHorse", Tr("ui.breeder.exportHorse") };
        var otherNames = new[] { "ui.breeder.importHorse", Tr("ui.breeder.importHorse") };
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
        foreach (var t in go.GetComponentsInChildren<TMP_Text>(true)) t.text = "Horse Fair";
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
        if (root != null) { root.SetActive(true); Show(selling); return; }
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
        title = Text(bar, "Title", Vector2.zero, Vector2.one, 46, paperSprite != null ? Ink : PaperColor, true);
        title.alignment = TextAlignmentOptions.MidlineLeft; title.margin = new Vector4(28, 0, 0, 0);
        title.text = "International Horse Fair";
        tabBuy = MakeButton(bar, "TabBuy", "Horses for sale", Orange, () => Show(false));
        Place(tabBuy.GetComponent<RectTransform>(), 620, 14, 290, 58);
        tabSell = MakeButton(bar, "TabSell", "Sell my horses", Orange, () => Show(true));
        Place(tabSell.GetComponent<RectTransform>(), 925, 14, 290, 58);
        var close = MakeButton(bar, "Close", "Close", Red, Close);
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
        // only while the ferry is opening (its screens switch on a moment later): look for the Export button a few times
        if (lookUntil > 0)
        {
            float now = Time.unscaledTime;
            if (made != null || now > lookUntil) lookUntil = -1;
            else if (now >= nextTry && lookFerry != null) { nextTry = now + 0.5f; FerryButton(lookFerry); }
        }
        if (root == null || !root.activeSelf) return;
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame && !(searchBox != null && searchBox.isFocused))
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

    static void Show(bool sell)
    {
        selling = sell;
        Tab(tabBuy, !sell); Tab(tabSell, sell);
        Clear();
        if (sell) ShowSell(); else ShowBuy();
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

    static List<FairHorse> buyList;
    static string gender = "";          // "", "Mare", "Stallion", "Gelding"
    static string sort = "new";
    static bool hideEdited;
    static string search = "";
    static TMP_InputField searchBox;
    static GameObject searchRow, clearButton;

    static void ShowBuy()
    {
        status.text = "Looking around the fair…";
        Fair.List((list, err) =>
        {
            if (root == null || selling) return;
            if (err != null) { status.text = "<color=#a0461e>" + err + "</color>"; return; }
            // own horses are known by their fair code (the fair gives every horse a new id of its own)
            buyList = list.Where(h => !Fair.State.Received.Contains(h.uuid) && !Fair.State.Sent.ContainsValue(h.id)).ToList();
            RenderBuy();
        });
    }

    /// <summary>The list with the chosen filter and order (no new question to the server).</summary>
    static void RenderBuy()
    {
        Clear(keepSearch: true);
        if (searchRow == null) SearchBar();
        if (clearButton != null) clearButton.SetActive((search ?? "").Length > 0);
        var waitingHere = Fair.AtFerry();
        if (waitingHere.Count > 0)
        {
            var head = Row(50, new Color(0, 0, 0, 0));
            var ht = Text(head, "Head", Vector2.zero, Vector2.one, 28, Ink, true);
            ht.margin = new Vector4(6, 10, 0, 0);
            ht.text = "Waiting at your ferry";
            foreach (var w in waitingHere)
            {
                var row = Row(70);
                var t = Text(row, "Info", Vector2.zero, Vector2.one, 26, Ink);
                Place(t.rectTransform, 24, 16, 1150, 44);
                t.text = $"<b>{Esc(w.Name)}</b>   <color=#6f655b>buy it at the ferry with <b>Buy horse</b>, or send it away again</color>";
                var holder = Box(row, "Remove", Vector2.zero, Vector2.one);
                PlaceRight(holder, 14, 8, 310, 54);
                var horse = w;
                MakeButton(holder, "RemoveButton", "Remove from my ferry", Red, () =>
                {
                    string msg;
                    try { Fair.RemoveFromFerry(horse); msg = $"{Esc(horse.Name)} is no longer at your ferry."; }
                    catch (Exception e) { msg = "<color=#a0461e>" + e.Message + "</color>"; }
                    RenderBuy();
                    status.text = msg;
                }, 22);
            }
        }
        FilterBar();
        IEnumerable<FairHorse> q = buyList ?? new List<FairHorse>();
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
        status.text = find.Length > 0 && shown.Count == 0 ? $"Nothing found for \"{Esc(search)}\". Horses leave the fair after 30 days."
            : (buyList?.Count ?? 0) == 0 ? "No horses at the fair right now – come back later!"
            : $"{shown.Count} of {buyList.Count} horse{(buyList.Count == 1 ? "" : "s")}. Every farm can take each horse once, " +
              "up to 4 horses a day. You pay the price at the ferry when you take the horse in.";
        foreach (var h in shown.Take(60)) BuyRow(h);
    }

    static void SearchBar()
    {
        var row = Row(64, new Color(0, 0, 0, 0));
        searchRow = row.gameObject;
        row.SetAsFirstSibling();
        var label = Text(row, "Label", Vector2.zero, Vector2.one, 24, Ink, true);
        Place(label.rectTransform, 0, 14, 120, 40);
        label.text = "Search:";
        var box = Box(row, "Search", Vector2.zero, Vector2.one, Color.white);
        Place(box, 120, 6, 640, 52);
        var o = box.gameObject.AddComponent<Outline>(); o.effectColor = Ink; o.effectDistance = new Vector2(2, -2);
        var area = Box(box, "Text Area", Vector2.zero, Vector2.one);
        area.offsetMin = new Vector2(14, 4); area.offsetMax = new Vector2(-14, -4);
        area.gameObject.AddComponent<RectMask2D>();
        var ph = Text(area, "Placeholder", Vector2.zero, Vector2.one, 24, Muted);
        ph.text = "horse or farm name"; ph.fontStyle = FontStyles.Italic; ph.enableAutoSizing = false;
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
        MakeButton(clearHolder, "ClearButton", "Clear", Blue, () => { search = ""; if (searchBox != null) searchBox.text = ""; RenderBuy(); }, 22);
        clearButton = clearHolder.gameObject;
        clearButton.SetActive(search.Length > 0);
    }

    static float nextSearch = -1;

    /// <summary>Called every frame: the list follows the search box shortly after typing stops.</summary>
    public static void SearchTick()
    {
        if (nextSearch < 0 || Time.unscaledTime < nextSearch) return;
        nextSearch = -1;
        if (root == null || selling) return;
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
        foreach (var (k, l) in new[] { ("", "All"), ("Mare", "Mares"), ("Stallion", "Stallions"), ("Gelding", "Geldings") })
            Chip(l, gender == k, () => { gender = k; RenderBuy(); }, k == "" ? 76 : 118);
        x += 20;
        foreach (var (k, l) in new[] { ("new", "Newest"), ("pop", "Popular"), ("pot", "Potential"), ("conf", "Confidence"), ("young", "Youngest"), ("price", "Cheapest") })
            Chip(l, sort == k, () => { sort = k; RenderBuy(); }, 124);
        x += 20;
        Chip(hideEdited ? "✓ Hide edited" : "Hide edited", hideEdited, () => { hideEdited = !hideEdited; RenderBuy(); }, 156);
    }

    static string Stats(FairHorse h)
    {
        string S(string n, int? v, int? p) => v == null ? "" : $"{n} <b>{v}</b>" + (p != null ? $"<color=#8a7f74>/{p}</color>" : "");
        return string.Join("   ", new[] { S("Confidence", h.trust, null), S("Strength", h.strength, h.strength_pot),
            S("Endurance", h.endurance, h.endurance_pot) }.Where(x => x != ""));
    }

    static void BuyRow(FairHorse h)
    {
        var row = Row(196);
        Picture(row, h.id, () => Fair.Download("/fair/img/" + h.id + ".png"), 23);
        var t = Text(row, "Info", Vector2.zero, Vector2.one, 26, Ink);
        Place(t.rectTransform, 230, 10, 960, 180);
        t.enableAutoSizing = false; t.fontSize = 24; t.lineSpacing = -8;
        t.text = $"<font=\"Heading LT Comical SDF\"><size=36>{Esc(h.name)}</size></font>" +
                 (h.edited ? "  <size=20><color=#a0461e><b>EDITED</b></color></size>" : "") +
                 $"\n<color=#6f655b>{Esc(h.gender)} · {h.age} days old" + (h.foals > 0 ? $" · {h.foals} foal{(h.foals == 1 ? "" : "s")}" : "") + "</color>" +
                 $"\n{Stats(h)}" +
                 (h.personalities?.Count > 0 ? $"\n<size=22>{string.Join(" · ", h.personalities.Select(Esc))}</size>" : "") +
                 $"\n<size=20><color=#8a7f74>from {Esc(h.farm)}" + (h.takes > 0 ? $" · taken home by {h.takes} farm{(h.takes == 1 ? "" : "s")}" : "") + "</color></size>";
        var pt = Text(row, "Price", Vector2.zero, Vector2.one, 26, Ink);
        PlaceRight(pt.rectTransform, 14, 18, 270, 36);
        pt.alignment = TextAlignmentOptions.Center;
        pt.text = h.price != null ? $"<b>{h.price}</b> coins" : "<color=#8a7f74>price at the ferry</color>";
        var holder = Box(row, "Take", Vector2.zero, Vector2.one);
        PlaceRight(holder, 14, 66, 270, 70);
        Button b = null;
        b = MakeButton(holder, "TakeButton", "Bring to my ferry", Green, () =>
        {
            b.interactable = false;
            status.text = $"Bringing {Esc(h.name)} to your ferry…";
            Fair.Take(h, err =>
            {
                if (root == null) return;
                if (err != null) { status.text = "<color=#a0461e>" + err + "</color>"; b.interactable = true; return; }
                foreach (var l in b.GetComponentsInChildren<TMP_Text>(true)) l.text = "At your ferry ✓";
                status.text = $"<color=#2f6f1f><b>{Esc(h.name)} is waiting at your ferry!</b></color> Close the fair and use " +
                              "<b>Import Horse</b> at the ferry to take it in.";
                try { NotificationManager.i?.ShowToast($"{h.name} is waiting at the ferry (Import Horse)", 6f, 0f); } catch { }
            });
        }, 24);
    }

    static string Esc(string s) => (s ?? "").Replace("<", "‹").Replace(">", "›");

    // ---------------------------------------------------------------- selling

    const string Warning =
        "<b>⚠ Check every name first!</b> Horse names, foal names, your rider name and your farm name are checked when a " +
        "horse goes to the fair. A swear word or insult – in any language, also hidden like sh1t or s.h.i.t – means the " +
        "horse is refused and you are <b>banned automatically</b> from the Horse Fair and the world leaderboard.";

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
        ht.text = "Your exported horses";
        if (mine.Count == 0 && Fair.ExportedNotReady().Count == 0)
        {
            var r = Row(90);
            var t = Text(r, "None", Vector2.zero, Vector2.one, 24, Muted);
            t.margin = new Vector4(18, 14, 18, 10);
            t.text = "No exported horses yet. Use <b>Export Horse</b> at the ferry first (the game pays you the horse's value) – " +
                     "then the horse shows up here and you can send it to the fair. <size=20>(The game writes the horse's " +
                     "details file when it starts the next time: if a horse is missing here, restart the game.)</size>";
        }
        foreach (var h in mine) SellRow(h);
        foreach (var name in Fair.ExportedNotReady())
        {
            var r = Row(84);
            var t = Text(r, "NotReady", Vector2.zero, Vector2.one, 24, Ink);
            t.margin = new Vector4(18, 12, 18, 10);
            t.text = $"<b>{Esc(name)}</b>   <color=#6f655b>exported just now – the game finishes this horse's file when it starts " +
                     "the next time. <b>Restart the game</b>, then you can send it to the fair.</color>";
        }

        var head2 = Row(56, new Color(0, 0, 0, 0));
        var h2 = Text(head2, "Head2", Vector2.zero, Vector2.one, 30, Ink, true);
        h2.margin = new Vector4(6, 12, 0, 0);
        h2.text = "Your horses at the fair";
        status.text = "";
        Fair.Mine((list, err) =>
        {
            if (root == null || !selling) return;
            if (err != null)
            {
                var r = Row(60);
                var t = Text(r, "Error", Vector2.zero, Vector2.one, 24, Red);
                t.margin = new Vector4(18, 14, 18, 10);
                t.text = "Couldn't reach the Horse Fair: " + Esc(err);
                return;
            }
            if (list.Count == 0)
            {
                var r = Row(60);
                var t = Text(r, "None", Vector2.zero, Vector2.one, 24, Muted);
                t.margin = new Vector4(18, 14, 18, 10);
                t.text = "None yet.";
            }
            foreach (var m in list.Where(m => !m.removed || m.takes > 0)) MineRow(m);
        });
    }

    static void SellRow(LocalHorse h)
    {
        var row = Row(170);
        Picture(row, "local-" + h.Uuid, () => Task.FromResult(File.ReadAllBytes(h.Png)));
        var t = Text(row, "Info", Vector2.zero, Vector2.one, 26, Ink);
        Place(t.rectTransform, 230, 20, 960, 140);
        t.enableAutoSizing = false; t.fontSize = 24;
        t.text = $"<font=\"Heading LT Comical SDF\"><size=34>{Esc(h.Name)}</size></font>\n<color=#6f655b>{h.Gender} · {h.Age} days old</color>";
        var holder = Box(row, "Send", Vector2.zero, Vector2.one);
        PlaceRight(holder, 14, 50, 270, 70);
        Button b = null;
        b = MakeButton(holder, "SendButton", "Send to the fair", Orange, () => Confirm(h, b), 24);
    }

    /// <summary>The last check before a horse goes to the fair, with the big warning.</summary>
    static void Confirm(LocalHorse h, Button b)
    {
        if (confirm != null) UnityEngine.Object.Destroy(confirm);
        var dim = Box(root.transform, "Confirm", Vector2.zero, Vector2.one, new Color(0.08f, 0.06f, 0.05f, 0.55f));
        confirm = dim.gameObject;
        var p = Box(dim, "Box", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), PaperColor);
        Paper(p.GetComponent<Image>());
        p.sizeDelta = new Vector2(1000, 560);
        var o = p.gameObject.AddComponent<Outline>(); o.effectColor = Ink; o.effectDistance = new Vector2(4, -4);
        var t = Text(p, "Text", Vector2.zero, Vector2.one, 28, Ink);
        t.margin = new Vector4(40, 34, 40, 120);
        t.text = $"<font=\"Heading LT Comical SDF\"><size=40>Send {Esc(h.Name)} to the fair?</size></font>\n\n" +
                 "<color=#a0461e>" + Warning + "</color>\n\n" +
                 "<size=24>The horse leaves your ferry and stays at the fair for 30 days – every farm can take it home once. " +
                 "You can take it back any time under \"Your horses at the fair\". Horse notes are never shared.</size>";
        var yesHolder = Box(p, "Yes", Vector2.zero, Vector2.one);
        Place(yesHolder, 520, 450, 430, 76);
        MakeButton(yesHolder, "YesButton", "Names are fine – send it", Green, () =>
        {
            UnityEngine.Object.Destroy(confirm); confirm = null;
            b.interactable = false;
            status.text = $"Sending {Esc(h.Name)} to the fair…";
            Fair.Sell(h, err =>
            {
                if (root == null) return;
                if (err != null)
                {
                    status.text = "<color=#a0461e>" + err + "</color>";
                    b.interactable = !err.StartsWith("banned");
                    return;
                }
                status.text = $"<color=#2f6f1f><b>{Esc(h.Name)} is at the fair now!</b></color>";
                Show(true);
            });
        }, 26);
        var noHolder = Box(p, "No", Vector2.zero, Vector2.one);
        Place(noHolder, 50, 450, 300, 76);
        MakeButton(noHolder, "NoButton", "Cancel", Red, () => { UnityEngine.Object.Destroy(confirm); confirm = null; }, 26);
    }

    static void MineRow(MyListing m)
    {
        var row = Row(90);
        var t = Text(row, "Info", Vector2.zero, Vector2.one, 26, Ink);
        Place(t.rectTransform, 24, 14, 1150, 70);
        string homes = m.takes > 0 ? $"<color=#2f6f1f>taken home by {m.takes} farm{(m.takes == 1 ? "" : "s")} ♥</color>" : "<color=#6f655b>nobody yet</color>";
        string what = m.expired ? $"<color=#8a7f74>the fair is over for this horse</color> · {homes}"
                    : m.removed ? $"<color=#8a7f74>taken back</color> · {homes}"
                    : $"<color=#6f655b>at the fair</color> · {homes}";
        t.text = $"<b>{Esc(m.name)}</b>   {what}";
        if (m.removed) return;
        var holder = Box(row, "Back", Vector2.zero, Vector2.one);
        PlaceRight(holder, 14, 12, 270, 64);
        Button b = null;
        b = MakeButton(holder, "BackButton", "Take back", Blue, () =>
        {
            b.interactable = false;
            Fair.Withdraw(m, err =>
            {
                if (root == null) return;
                status.text = err != null ? "<color=#a0461e>" + err + "</color>"
                                          : $"{Esc(m.name)} is back at your ferry (Import Horse).";
                Show(true);
            });
        }, 24);
    }
}
