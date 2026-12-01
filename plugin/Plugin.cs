using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace HoofprintHorseFair;

[BepInPlugin(Guid, "Hoofprint Horse Fair", Version)]
public class Plugin : BasePlugin
{
    public const string Guid = "ee.starmoto.hoofprinthorsefair";
    public const string Version = "0.9.0";
    internal static ManualLogSource L;
    internal static ConfigEntry<string> ServerUrl, PlayerId;
    internal static ConfigEntry<bool> Enabled;

    public override void Load()
    {
        L = Log;
        Enabled = Config.Bind("General", "Enabled", true, "The Horse Fair button at the ferry");
        ServerUrl = Config.Bind("General", "ServerUrl", "https://farm.hobbyfarmers.eu", "Horse Fair server");
        PlayerId = Config.Bind("General", "PlayerId", "", "Random secret ID of this install (made automatically, do not share)");
        if (string.IsNullOrWhiteSpace(PlayerId.Value))
            PlayerId.Value = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        AddComponent<Runner>();
        new Harmony(Guid).PatchAll(typeof(Patches));
        L.LogInfo($"Hoofprint Horse Fair v{Version} loaded");
    }
}

/// <summary>Runs work that must happen on the game's thread (answers from the server come back on other threads).</summary>
public class Runner : MonoBehaviour
{
    static readonly ConcurrentQueue<Action> todo = new();
    public static void Main(Action a) => todo.Enqueue(a);

    void Update()
    {
        int n = 0;
        while (n++ < 8 && todo.TryDequeue(out var a))
        {
            try { a(); } catch (Exception e) { Plugin.L.LogError("horse fair: " + e); }
        }
        try { Window.Tick(); } catch (Exception e) { Plugin.L.LogError("horse fair window: " + e); }
    }
}

[HarmonyPatch]
static class Patches
{
    [HarmonyPostfix, HarmonyPatch(typeof(Ferry), nameof(Ferry.UpdateUi))]
    static void FerryUi(Ferry __instance)
    {
        try { Window.FerryButton(__instance); } catch (Exception e) { Plugin.L.LogError("horse fair button: " + e); }
    }

    // diagnostics: does the game's export ask its question, and where does the question window go?
    [HarmonyPrefix, HarmonyPatch(typeof(Ferry), nameof(Ferry.ExportHorseDialog))]
    static void ExportAsked(HorseData __0)
    {
        try { Plugin.L.LogInfo($"horse fair: the game asks to export {__0?.name} (fair window open: {Window.IsOpen})"); } catch { }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NotificationManager), nameof(NotificationManager.ShowConfirmationDialog))]
    static void DialogShown(Notification __result)
    {
        try
        {
            if (__result == null) { Plugin.L.LogInfo("horse fair: the game's question window: none"); return; }
            var c = __result.GetComponentInParent<Canvas>();
            string path = __result.name;
            for (var t = __result.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
            Plugin.L.LogInfo($"horse fair: the game's question window at {path} (canvas '{c?.rootCanvas?.name}' order {c?.rootCanvas?.sortingOrder}, active {__result.gameObject.activeInHierarchy})");
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair: dialog log: " + e.Message); }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Ferry), nameof(Ferry.OnDisable))]
    static void FerryClosed()
    {
        try { Window.Close(); } catch { }
    }
}

/// <summary>One horse at the fair, as the server lists it.</summary>
public class FairHorse
{
    public string id { get; set; }
    public string uuid { get; set; }
    public string name { get; set; }
    public string farm { get; set; }
    public string tag { get; set; }
    public bool edited { get; set; }
    public string gender { get; set; }
    public int age { get; set; }
    public int? trust { get; set; }
    public int? strength { get; set; }
    public int? endurance { get; set; }
    public int? strength_pot { get; set; }
    public int? endurance_pot { get; set; }
    public List<string> personalities { get; set; }
    public int foals { get; set; }
    public int takes { get; set; }
    public int? price { get; set; }
    public int created { get; set; }
}

public class MyListing
{
    public string id { get; set; }
    public string name { get; set; }
    public int takes { get; set; }
    public bool removed { get; set; }
    public bool expired { get; set; }
}

/// <summary>An exported horse in the game's Saves~/Horses folder (.json + .png with the same name).</summary>
public class LocalHorse
{
    public string Uuid, Name, Json, Png, Gender;
    public int Age;
}

/// <summary>What this install sent to the fair and took from it (Saves~/Mods/HoofprintHorseFair/state.json).</summary>
public class FairState
{
    public Dictionary<string, string> Sent { get; set; } = new();     // horse uuid -> fair id
    public List<string> Received { get; set; } = new();               // horse uuids taken from the fair
}

static class Fair
{
    static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(30) };
    static FairState state;

    static string SavesRoot()
    {
        var dir = DataManager.currentSaveDirectory;
        try
        {
            var t = (dir ?? "").TrimEnd('/', '\\');
            if (Path.IsPathRooted(t)) { var r = Path.GetDirectoryName(Path.GetDirectoryName(t)); if (!string.IsNullOrEmpty(r)) return r; }
        }
        catch { }
        return Path.Combine(Application.persistentDataPath, "Saves~");
    }

    /// <summary>The game's folder of exported horses (the ferry's Import Horse reads it).</summary>
    public static string HorsesDir()
    {
        string p = null;
        try { p = DataManager.exportedHorsesPath; } catch { }
        if (string.IsNullOrEmpty(p) || !Path.IsPathRooted(p)) p = Path.Combine(SavesRoot(), "Horses");
        return p;
    }

    static string ModDir => Path.Combine(SavesRoot(), "Mods", "HoofprintHorseFair");
    /// <summary>Horses at the fair are kept here, so they are not at the seller's ferry at the same time.</summary>
    static string AwayDir => Path.Combine(ModDir, "at-the-fair");

    public static FairState State
    {
        get
        {
            if (state != null) return state;
            try
            {
                var f = Path.Combine(ModDir, "state.json");
                state = File.Exists(f) ? JsonSerializer.Deserialize<FairState>(File.ReadAllText(f)) : null;
            }
            catch (Exception e) { Plugin.L.LogWarning("horse fair state: " + e.Message); }
            return state ??= new FairState();
        }
    }

    static void SaveState()
    {
        try
        {
            Directory.CreateDirectory(ModDir);
            File.WriteAllText(Path.Combine(ModDir, "state.json"), JsonSerializer.Serialize(State, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair state: " + e.Message); }
    }

    /// <summary>Exported horses that can go to the fair: both files there, not taken from the fair, not sent already.</summary>
    public static List<LocalHorse> Exported()
    {
        var list = new List<LocalHorse>();
        var dir = HorsesDir();
        if (!Directory.Exists(dir)) return list;
        foreach (var js in Directory.GetFiles(dir, "*.json"))
        {
            var png = Path.ChangeExtension(js, ".png");
            if (!File.Exists(png)) continue;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(js));
                var h = doc.RootElement.GetProperty("horseData");
                var lh = new LocalHorse
                {
                    Uuid = h.GetProperty("uuid").GetString(), Name = h.GetProperty("name").GetString(), Json = js, Png = png,
                    Age = h.TryGetProperty("age", out var a) ? a.GetInt32() : 0,
                    Gender = h.TryGetProperty("gender", out var g) ? g.GetInt32() switch { 0 => "Mare", 1 => "Stallion", _ => "Gelding" } : "",
                };
                if (string.IsNullOrEmpty(lh.Uuid) || State.Received.Contains(lh.Uuid) || State.Sent.ContainsKey(lh.Uuid)) continue;
                list.Add(lh);
            }
            catch (Exception e) { Plugin.L.LogWarning($"horse fair: can't read {Path.GetFileName(js)}: {e.Message}"); }
        }
        return list.OrderBy(x => x.Name).ToList();
    }

    /// <summary>Horses taken from the fair whose files are still at the ferry (not bought there yet, or bought but
    /// the game kept the files).</summary>
    public static List<LocalHorse> AtFerry()
    {
        var list = new List<LocalHorse>();
        var dir = HorsesDir();
        foreach (var uuid in State.Received.ToList())
        {
            var js = Path.Combine(dir, uuid + ".json");
            if (!File.Exists(js)) continue;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(js));
                var h = doc.RootElement.GetProperty("horseData");
                list.Add(new LocalHorse { Uuid = uuid, Name = h.GetProperty("name").GetString(), Json = js, Png = Path.ChangeExtension(js, ".png") });
            }
            catch { }
        }
        return list;
    }

    /// <summary>Sends a horse from the fair away from the ferry again (its files go to the mod's folder).</summary>
    public static void RemoveFromFerry(LocalHorse h)
    {
        var away = Path.Combine(ModDir, "removed-from-ferry");
        Directory.CreateDirectory(away);
        foreach (var f in new[] { h.Json, h.Png })
            if (File.Exists(f)) File.Move(f, Path.Combine(away, Path.GetFileName(f)), true);
        Reload();
        Plugin.L.LogInfo($"horse fair: {h.Name} removed from the ferry");
    }

    /// <summary>Horses exported this session: the game saved the picture, but writes the details file only when it
    /// starts the next time. Their names come from the game's list of exported horses.</summary>
    public static List<string> ExportedNotReady()
    {
        var list = new List<string>();
        var dir = HorsesDir();
        if (!Directory.Exists(dir)) return list;
        foreach (var png in Directory.GetFiles(dir, "*.png"))
        {
            if (File.Exists(Path.ChangeExtension(png, ".json"))) continue;
            var uuid = Path.GetFileNameWithoutExtension(png);
            if (State.Received.Contains(uuid) || State.Sent.ContainsKey(uuid)) continue;
            string name = null;
            try
            {
                var all = DataManager.i?.exportedHorses;
                if (all != null)
                    for (int i = 0; i < all.Count; i++)
                        if (all[i]?.horseData?.uuid == uuid) { name = all[i].horseData.name; break; }
            }
            catch { }
            list.Add(name ?? "A horse you exported");
        }
        return list;
    }

    static string FarmId()
    {
        var s = DataManager.i?.data?.starterHorseUuid;
        if (string.IsNullOrEmpty(s)) return "";
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes("hoofprint-farm:" + s))).ToLowerInvariant();
    }

    static Dictionary<string, object> Who() => new()
    {
        ["player_id"] = Plugin.PlayerId.Value,
        ["farm_id"] = FarmId(),
        ["rider"] = DataManager.i?.data?.player?.name ?? "",
        ["farm"] = DataManager.i?.data?.yardName ?? "",
        ["mod_version"] = Plugin.Version,
        ["game_version"] = Application.version,
    };

    static string Url(string path) => Plugin.ServerUrl.Value.TrimEnd('/') + path;

    /// <summary>POST to the server; done(json root or null, error text) runs on the game's thread.</summary>
    static void Post(string path, Dictionary<string, object> body, Action<JsonElement?, string> done)
    {
        var payload = JsonSerializer.Serialize(body);
        Task.Run(async () =>
        {
            JsonElement? root = null; string err = null;
            try
            {
                var resp = await http.PostAsync(Url(path), new StringContent(payload, Encoding.UTF8, "application/json"));
                var text = await resp.Content.ReadAsStringAsync();
                try { root = JsonDocument.Parse(text).RootElement.Clone(); } catch { }
                if (!resp.IsSuccessStatusCode)
                {
                    err = root?.TryGetProperty("why", out var w) == true ? "banned: " + w.GetString()
                        : root?.TryGetProperty("error", out var e) == true ? e.GetString() : $"server error {(int)resp.StatusCode}";
                    root = null;
                }
            }
            catch (Exception e) { err = "no connection to the Horse Fair (" + e.GetBaseException().Message + ")"; }
            Runner.Main(() => done(root, err));
        });
    }

    public static void Get(string path, Action<string, string> done)
    {
        Task.Run(async () =>
        {
            string text = null, err = null;
            try { text = await http.GetStringAsync(Url(path)); }
            catch (Exception e) { err = "no connection to the Horse Fair (" + e.GetBaseException().Message + ")"; }
            Runner.Main(() => done(text, err));
        });
    }

    /// <summary>A file from the server (null when it can't be loaded). Runs off the game's thread.</summary>
    public static async Task<byte[]> Download(string path)
    {
        try { return await http.GetByteArrayAsync(Url(path)); } catch { return null; }
    }

    public static void List(Action<List<FairHorse>, string> done) => Get("/api/fair", (text, err) =>
    {
        if (err != null) { done(null, err); return; }
        try
        {
            using var doc = JsonDocument.Parse(text);
            done(JsonSerializer.Deserialize<List<FairHorse>>(doc.RootElement.GetProperty("horses").GetRawText()), null);
        }
        catch (Exception e) { done(null, "the fair's answer was not understood: " + e.Message); }
    });

    public static void Mine(Action<List<MyListing>> done) => Post("/api/fair/mine", Who(), (root, err) =>
    {
        try { done(root == null ? new() : JsonSerializer.Deserialize<List<MyListing>>(root.Value.GetProperty("horses").GetRawText())); }
        catch { done(new()); }
    });

    /// <summary>Sends an exported horse to the fair. On success its files move out of the ferry folder.</summary>
    public static void Sell(LocalHorse h, Action<string> done)
    {
        var body = Who();
        try
        {
            body["horse"] = File.ReadAllText(h.Json);
            body["png"] = Convert.ToBase64String(File.ReadAllBytes(h.Png));
        }
        catch (Exception e) { done("can't read the horse's files: " + e.Message); return; }
        var price = Price(h.Uuid);
        if (price != null) body["price"] = price.Value;
        Post("/api/fair/list", body, (root, err) =>
        {
            if (err != null) { Plugin.L.LogWarning($"horse fair: {h.Name} not listed: {err}"); done(err); return; }
            var id = root.Value.GetProperty("id").GetString();
            State.Sent[h.Uuid] = id;
            SaveState();
            try
            {
                Directory.CreateDirectory(AwayDir);
                File.Move(h.Json, Path.Combine(AwayDir, Path.GetFileName(h.Json)), true);
                File.Move(h.Png, Path.Combine(AwayDir, Path.GetFileName(h.Png)), true);
            }
            catch (Exception e) { Plugin.L.LogWarning("horse fair: moving the files: " + e.Message); }
            Reload();
            Plugin.L.LogInfo($"horse fair: {h.Name} is at the fair ({id})");
            done(null);
        });
    }

    /// <summary>The horse's price at the ferry, as the game works it out (null when the game doesn't know the horse).</summary>
    static int? Price(string uuid)
    {
        try
        {
            var list = DataManager.i?.exportedHorses;
            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                var x = list[i]?.horseData;
                if (x != null && x.uuid == uuid) return x.GetTraderValue();
            }
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair: price: " + e.Message); }
        return null;
    }

    /// <summary>Takes a horse from the fair: its files go to the ferry folder, where Import Horse finds it.</summary>
    public static void Take(FairHorse f, Action<string> done)
    {
        var body = Who();
        body["id"] = f.id;
        Post("/api/fair/take", body, (root, err) =>
        {
            if (err != null) { done(err); return; }
            try
            {
                var r = root.Value;
                var uuid = r.GetProperty("uuid").GetString();
                if (string.IsNullOrEmpty(uuid) || uuid.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || uuid.Contains(".."))
                    throw new Exception("bad horse id");
                var png = Convert.FromBase64String(r.GetProperty("png").GetString());
                var json = r.GetProperty("horse").GetString();
                var why = Unsafe(json, png, uuid);
                if (why != null) throw new Exception("the horse file was refused for safety (" + why + ")");
                var dir = HorsesDir();
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, uuid + ".png"), png);
                File.WriteAllText(Path.Combine(dir, uuid + ".json"), json);
                if (!State.Received.Contains(uuid)) State.Received.Add(uuid);
                SaveState();
                Reload();
                Plugin.L.LogInfo($"horse fair: took {f.name} ({f.id})");
                done(null);
            }
            catch (Exception e) { done("the horse could not be saved: " + e.Message); }
        });
    }

    /// <summary>Last check before a horse from the fair is saved for the game: a picture, and a plain horse file without
    /// anything a JSON reader could act on ("$type" and friends), not too big or deep. Null = fine.</summary>
    static string Unsafe(string json, byte[] png, string uuid)
    {
        if (png == null || png.Length < 24 || png.Length > 4 * 1024 * 1024 || png[0] != 0x89 || png[1] != (byte)'P' || png[2] != (byte)'N' || png[3] != (byte)'G')
            return "not a picture";
        if (string.IsNullOrEmpty(json) || json.Length > 400 * 1024) return "size";
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 });
            string bad = null;
            void Walk(JsonElement e)
            {
                if (bad != null) return;
                if (e.ValueKind == JsonValueKind.Object)
                    foreach (var p in e.EnumerateObject())
                    {
                        if (p.Name.StartsWith("$") || p.Name.Length > 48) { bad = "field " + p.Name; return; }
                        Walk(p.Value);
                    }
                else if (e.ValueKind == JsonValueKind.Array)
                    foreach (var x in e.EnumerateArray()) Walk(x);
                else if (e.ValueKind == JsonValueKind.String && e.GetString().Length > 200) bad = "long text";
            }
            Walk(doc.RootElement);
            if (bad != null) return bad;
            if (doc.RootElement.GetProperty("horseData").GetProperty("uuid").GetString() != uuid) return "id";
        }
        catch (Exception e) { return e.GetType().Name; }
        return null;
    }

    /// <summary>Takes an own horse back from the fair (not taken yet): its files come back to the ferry folder.</summary>
    public static void Withdraw(MyListing m, Action<string> done)
    {
        var body = Who();
        body["id"] = m.id;
        Post("/api/fair/withdraw", body, (root, err) =>
        {
            var uuid = State.Sent.FirstOrDefault(kv => kv.Value == m.id).Key;
            if (err != null && !m.expired) { done(err); return; }
            if (uuid != null)
            {
                try
                {
                    foreach (var ext in new[] { ".json", ".png" })
                    {
                        var src = Path.Combine(AwayDir, uuid + ext);
                        if (File.Exists(src)) File.Move(src, Path.Combine(HorsesDir(), uuid + ext), true);
                    }
                }
                catch (Exception e) { Plugin.L.LogWarning("horse fair: moving the files back: " + e.Message); }
                State.Sent.Remove(uuid);
                SaveState();
            }
            Reload();
            done(null);
        });
    }

    /// <summary>The game reads its folder of exported horses again (so the ferry shows the change).</summary>
    static void Reload()
    {
        try { DataManager.i?.LoadExportedHorses(); } catch (Exception e) { Plugin.L.LogWarning("horse fair: reload: " + e.Message); }
        var ferry = UnityEngine.Object.FindAnyObjectByType<Ferry>();
        // the ferry's stalls are filled when the ferry opens: fill them again with the game's (new) list and redraw
        try
        {
            var sel = ferry?.uiHorseSelectionFerryStable;
            var all = DataManager.i?.exportedHorses;
            if (sel != null && all != null && sel.horseDatas != null)
            {
                sel.horseDatas.Clear();
                for (int i = 0; i < all.Count; i++)
                    if (all[i]?.horseData != null) sel.horseDatas.Add(all[i].horseData);
                sel.UpdateData();
                Plugin.L.LogInfo($"horse fair: ferry stalls redrawn ({sel.horseDatas.Count} horses)");
            }
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair: redrawing the ferry: " + e.Message); }
        try { ferry?.UpdateUi(); } catch { }
    }
}
