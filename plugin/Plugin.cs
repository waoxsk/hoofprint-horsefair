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
    public const string Version = "0.11.1";
    internal static ManualLogSource L;
    internal static ConfigEntry<string> ServerUrl, PlayerId;
    internal static ConfigEntry<bool> Enabled;
    internal static ConfigEntry<int> ExportFee, ImportFee;
    internal static ConfigEntry<string> JournalKey;

    public override void Load()
    {
        L = Log;
        Enabled = Config.Bind("General", "Enabled", true, "The Horse Fair button at the ferry");
        ServerUrl = Config.Bind("General", "ServerUrl", "https://farm.hobbyfarmers.eu", "Horse Fair server");
        PlayerId = Config.Bind("General", "PlayerId", "", "Random secret ID of this install (made automatically, do not share)");
        if (string.IsNullOrWhiteSpace(PlayerId.Value))
            PlayerId.Value = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        ExportFee = Config.Bind("Fees", "ExportFeePercent", 5, new ConfigDescription(
            "Fee when you send a horse to the Horse Fair, in % of its value (0 = no fee). Only for the fair, not for the game's own export.",
            new AcceptableValueRange<int>(0, 100)));
        ImportFee = Config.Bind("Fees", "ImportFeePercent", 10, new ConfigDescription(
            "Fee when you buy a horse from the Horse Fair at the ferry, in % of its value, on top of its price (0 = no fee).",
            new AcceptableValueRange<int>(0, 100)));
        JournalKey = Config.Bind("General", "ChallengeKey", "F11",
            "Key that shows / hides your Horse Fair challenges (F1-F12). F2-F6, F9 and F10 are used by other mods, F7 and F8 by the game.");
        AddComponent<Runner>();
        var harmony = new Harmony(Guid);
        harmony.PatchAll(typeof(Patches));
        harmony.PatchAll(typeof(Challenges.Hooks));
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
        try { Journal.Tick(); } catch (Exception e) { Plugin.L.LogError("horse fair journal: " + e); }
    }
}

[HarmonyPatch]
static class Patches
{
    [HarmonyPostfix, HarmonyPatch(typeof(Ferry), nameof(Ferry.UpdateUi))]
    static void FerryUi(Ferry __instance)
    {
        try { Window.FerryOpened(__instance); } catch (Exception e) { Plugin.L.LogError("horse fair button: " + e); }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Ferry), nameof(Ferry.OnEnable))]
    static void FerryOpened(Ferry __instance)
    {
        try { Window.FerryOpened(__instance); } catch (Exception e) { Plugin.L.LogError("horse fair button: " + e); }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Ferry), nameof(Ferry.OnDisable))]
    static void FerryClosed()
    {
        try { Window.Close(); } catch { }
    }

    // the game's own Export / Import: nothing of the fair may stay in front of its windows and dialogs
    [HarmonyPrefix, HarmonyPatch(typeof(Ferry), nameof(Ferry.OpenExportHorse))]
    static void ExportOpens() { try { Window.CloseAll("export"); } catch { } }

    [HarmonyPrefix, HarmonyPatch(typeof(Ferry), nameof(Ferry.OpenImportHorse))]
    static void ImportOpens() { try { Window.CloseAll("import"); } catch { } }

    [HarmonyPrefix, HarmonyPatch(typeof(Ferry), nameof(Ferry.ExportHorseDialog))]
    static void ExportDialog() { try { Window.CloseAll("export dialog"); } catch { } }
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
    public FairRescue rescue { get; set; }
    /// <summary>Coat packs from the Paint the Bay mod (names), when the horse has some.</summary>
    public List<string> paint { get; set; }
    /// <summary>The seller's story and challenge (both optional).</summary>
    public string story { get; set; }
    public ChallengeSpec challenge { get; set; }
    public int chal_done { get; set; }
    public int chal_failed { get; set; }
}

/// <summary>The horse's rescue story (Hoofprint Rescue Horses), when it has one.</summary>
public class FairRescue
{
    public string origin { get; set; }
    public string title { get; set; }
    public bool rescued { get; set; }
    public string by { get; set; }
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
    public Dictionary<string, Pending> Pending { get; set; } = new();  // taken, not bought yet: what comes with it
    public Dictionary<string, Draft> Drafts { get; set; } = new();     // own horse uuid -> story and challenge written for it
}

/// <summary>What the seller wrote for an exported horse (kept, also after sending: Take back brings it back).</summary>
public class Draft
{
    public string Story { get; set; }
    public ChallengeSpec Spec { get; set; }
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

    /// <summary>Text from other players as plain text: no rich-text tags (shown as ‹ ›).</summary>
    public static string Plain(string s) => (s ?? "").Replace("<", "‹").Replace(">", "›");

    /// <summary>Writes a file so a crash or a full disk can't leave half a file: a new file first, then swapped in
    /// (the old one is kept as .bak).</summary>
    public static void WriteSafely(string path, string text)
    {
        var tmp = path + ".new";
        File.WriteAllText(tmp, text);
        if (File.Exists(path)) File.Replace(tmp, path, path + ".bak");
        else File.Move(tmp, path);
    }

    /// <summary>A file that couldn't be read is kept aside (not overwritten by an empty one).</summary>
    public static void KeepBroken(string path)
    {
        try { if (File.Exists(path)) File.Copy(path, path + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true); } catch { }
    }
    public static string ModDirPublic => ModDir;
    public static void SaveStatePublic() => SaveState();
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
                if (state == null && File.Exists(f + ".bak")) state = JsonSerializer.Deserialize<FairState>(File.ReadAllText(f + ".bak"));
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning("horse fair state: " + e.Message);
                KeepBroken(Path.Combine(ModDir, "state.json"));
                try { state = JsonSerializer.Deserialize<FairState>(File.ReadAllText(Path.Combine(ModDir, "state.json.bak"))); } catch { }
            }
            state ??= new FairState();
            state.Pending ??= new();
            state.Drafts ??= new();
            return state;
        }
    }

    static void SaveState()
    {
        try
        {
            Directory.CreateDirectory(ModDir);
            WriteSafely(Path.Combine(ModDir, "state.json"), JsonSerializer.Serialize(State, new JsonSerializerOptions { WriteIndented = true }));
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
        // not taken any more: the horse shows up at the fair again (taking it again doesn't count as a new take)
        State.Received.Remove(h.Uuid);
        State.Pending.Remove(h.Uuid);
        SaveState();
        try { File.Delete(Path.Combine(SavesRoot(), "Mods", "HoofprintRescue", "incoming", h.Uuid + ".json")); } catch { }
        // the ferry may still show it (selected, Buy button active): close its horse details and forget it in the game too
        try
        {
            var all = DataManager.i?.exportedHorses;
            if (all != null)
                for (int i = all.Count - 1; i >= 0; i--)
                    if (all[i]?.horseData?.uuid == h.Uuid) all.RemoveAt(i);
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair: forgetting the horse: " + e.Message); }
        try { UnityEngine.Object.FindAnyObjectByType<Ferry>()?.CloseBuyHorseDetails(); } catch { }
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
            list.Add(name ?? Tr.T("sell.unnamed", "A horse you exported"));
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
        ["lang"] = Language(),
    };

    static string Language()
    {
        try { return (Lang.gs("LanguageKey") ?? "").Trim(); } catch { return ""; }
    }

    static string Url(string path) => Plugin.ServerUrl.Value.TrimEnd('/') + path;

    /// <summary>POST to the server; done(json root or null, error text) runs on the game's thread.</summary>
    static void Post(string path, Dictionary<string, object> body, Action<JsonElement?, string> done)
    {
        var payload = JsonSerializer.Serialize(body);
        Task.Run(async () =>
        {
            JsonElement? root = null; string err = null, offline = null; int code = 0;
            try
            {
                var resp = await http.PostAsync(Url(path), new StringContent(payload, Encoding.UTF8, "application/json"));
                var text = await resp.Content.ReadAsStringAsync();
                try { root = JsonDocument.Parse(text).RootElement.Clone(); } catch { }
                if (!resp.IsSuccessStatusCode)
                {
                    // "banned: " is a marker the window checks (the server's reason stays as the server wrote it)
                    err = root?.TryGetProperty("why", out var w) == true ? "banned: " + w.GetString()
                        : root?.TryGetProperty("error", out var e) == true ? e.GetString() : null;
                    if (err == null) code = (int)resp.StatusCode;
                    root = null;
                }
            }
            catch (Exception e) { offline = e.GetBaseException().Message; }
            // texts of the mod are made on the game's thread (the language file is read there)
            Runner.Main(() => done(root, offline != null ? NoConnection(offline) : code != 0 ? Tr.F("error.server", "server error {code}", ("code", code)) : err));
        });
    }

    public static void Get(string path, Action<string, string> done)
    {
        Task.Run(async () =>
        {
            string text = null, offline = null;
            try { text = await http.GetStringAsync(Url(path)); }
            catch (Exception e) { offline = e.GetBaseException().Message; }
            Runner.Main(() => done(text, offline != null ? NoConnection(offline) : null));
        });
    }

    static string NoConnection(string why) => Tr.F("error.connection", "no connection to the Horse Fair ({why})", ("why", why));

    static readonly System.Threading.SemaphoreSlim downloads = new(3);

    /// <summary>A file from the server (null when it can't be loaded). Runs off the game's thread, at most 3 at once.</summary>
    public static async Task<byte[]> Download(string path)
    {
        await downloads.WaitAsync();
        try { return await http.GetByteArrayAsync(Url(path)); } catch { return null; }
        finally { downloads.Release(); }
    }

    public static void List(bool past, Action<List<FairHorse>, string> done) => Get(past ? "/api/fair?view=past" : "/api/fair", (text, err) =>
    {
        if (err != null) { done(null, err); return; }
        try
        {
            using var doc = JsonDocument.Parse(text);
            done(JsonSerializer.Deserialize<List<FairHorse>>(doc.RootElement.GetProperty("horses").GetRawText()), null);
        }
        catch (Exception e) { done(null, Tr.F("error.answer", "the fair's answer was not understood: {why}", ("why", e.Message))); }
    });

    public static void Mine(Action<List<MyListing>, string> done) => Post("/api/fair/mine", Who(), (root, err) =>
    {
        if (root == null) { done(new(), err ?? Tr.T("error.noanswer", "no answer from the Horse Fair")); return; }
        try { done(JsonSerializer.Deserialize<List<MyListing>>(root.Value.GetProperty("horses").GetRawText()), null); }
        catch (Exception e) { done(new(), Tr.F("error.answer", "the fair's answer was not understood: {why}", ("why", e.Message))); }
    });

    /// <summary>Sends an exported horse to the fair. On success its files move out of the ferry folder.</summary>
    public static void Sell(LocalHorse h, string story, ChallengeSpec challenge, Action<string> done)
    {
        var body = Who();
        if (!string.IsNullOrWhiteSpace(story)) body["story"] = story.Trim();
        if (challenge != null && challenge.tasks.Count > 0) body["challenge"] = challenge;
        try
        {
            body["horse"] = File.ReadAllText(h.Json);
            body["png"] = Convert.ToBase64String(File.ReadAllBytes(h.Png));
        }
        catch (Exception e) { done(Tr.F("error.files", "can't read the horse's files: {why}", ("why", e.Message))); return; }
        var price = Price(h.Uuid);
        if (price != null) body["price"] = price.Value;
        var rescue = RescueRecord(h.Uuid);
        if (rescue != null) body["rescue"] = rescue;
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
            int fee = price != null ? Challenges.Fee(price.Value, Plugin.ExportFee.Value, "export") : 0;
            done(fee > 0 ? $"fee:{fee}" : null);
        });
    }

    static bool RescueInstalled()
    {
        try { return Directory.Exists(Path.Combine(BepInEx.Paths.PluginPath, "HoofprintRescue")); } catch { return false; }
    }

    /// <summary>The horse's rescue record from Hoofprint Rescue Horses' file for this save (null when it has none):
    /// its story, whether the rescue is finished, and the goals – so a buyer with that mod can continue it.</summary>
    public static Dictionary<string, object> RescueRecord(string uuid)
    {
        try
        {
            var save = Path.GetFileName((DataManager.currentSaveDirectory ?? "").TrimEnd('/', '\\'));
            if (string.IsNullOrEmpty(save)) return null;
            var f = Path.Combine(SavesRoot(), "Mods", "HoofprintRescue", save + ".json");
            if (!File.Exists(f)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(f));
            if (!doc.RootElement.TryGetProperty("Cases", out var cases) || cases.ValueKind != JsonValueKind.Array) return null;
            foreach (var c in cases.EnumerateArray())
            {
                if (!c.TryGetProperty("Uuid", out var u) || u.GetString() != uuid) continue;
                string St(string k) => c.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                int In(string k) => c.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
                bool Bo(string k) => c.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
                var state = St("State");
                if (state == "trader" || state == "start") return null;          // never really owned
                if (Bo("RescuedElsewhere")) return new() { ["origin"] = St("Origin"), ["rescued"] = true, ["by"] = St("FromFair") ?? "" };
                bool done = state == "done" || In("DoneRound") > 0;     // rescued, then exported ("lost" in the seller's save)
                return new()
                {
                    ["origin"] = St("Origin"), ["rescued"] = done,
                    ["settleDays"] = In("SettleDays"), ["rideTrust"] = In("RideTrust"), ["staffTrust"] = In("StaffTrust"),
                    ["goalTrust"] = In("GoalTrust"), ["goalStrength"] = In("GoalStrength"), ["goalEndurance"] = In("GoalEndurance"),
                    ["needTrail"] = Bo("NeedTrail") && !Bo("TrailDone"),
                };
            }
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair: rescue record: " + e.Message); }
        return null;
    }

    /// <summary>Buyer side: a note for Hoofprint Rescue Horses, which turns the horse into a rescue horse once it is bought
    /// at the ferry. Without that mod the horse is simply a normal horse.</summary>
    static void RescueNote(string uuid, JsonElement r)
    {
        if (!RescueInstalled() || r.ValueKind != JsonValueKind.Object || !Guid.TryParse(uuid, out _)) return;
        try
        {
            var dir = Path.Combine(SavesRoot(), "Mods", "HoofprintRescue", "incoming");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, uuid + ".json"), r.GetRawText());
            Plugin.L.LogInfo("horse fair: rescue story passed on to Hoofprint Rescue Horses");
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair: rescue note: " + e.Message); }
    }

    /// <summary>The game's data of an exported horse (for the challenge hints), or null.</summary>
    public static HorseData ExportedData(string uuid)
    {
        try
        {
            var list = DataManager.i?.exportedHorses;
            if (list != null)
                for (int i = 0; i < list.Count; i++)
                    if (list[i]?.horseData?.uuid == uuid) return list[i].horseData;
        }
        catch { }
        return null;
    }

    public static int? PriceOf(string uuid) => Price(uuid);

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
                string Str(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
                var uuid = Str("uuid");
                if (!Guid.TryParse(uuid, out _)) throw new Exception(Tr.T("error.badid", "bad horse id"));
                if (OwnedNow(uuid)) throw new Exception(Tr.T("error.owned", "this horse is already on your farm"));
                var png = Convert.FromBase64String(Str("png") ?? "");
                var json = Str("horse");
                var why = Unsafe(json, png, uuid);
                if (why != null) throw new Exception(Tr.F("error.unsafe", "the horse file was refused for safety ({why})", ("why", why)));
                // what comes with it – read before anything is written
                ChallengeSpec chal = null;
                if (r.TryGetProperty("challenge", out var ch) && ch.ValueKind == JsonValueKind.Object)
                    chal = Challenges.Valid(JsonSerializer.Deserialize<ChallengeSpec>(ch.GetRawText()));
                var pend = new Pending
                {
                    FairId = f.id, Farm = Str("farm") ?? f.farm, Story = Str("story"), Challenge = chal,
                    Rescue = r.TryGetProperty("rescue", out var rs2) && rs2.ValueKind == JsonValueKind.Object,
                };
                var dir = HorsesDir();
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir, uuid + ".png"), png);
                File.WriteAllText(Path.Combine(dir, uuid + ".json"), json);
                if (r.TryGetProperty("rescue", out var resc)) RescueNote(uuid, resc);
                if (!State.Received.Contains(uuid)) State.Received.Add(uuid);
                State.Pending[uuid] = pend;
                SaveState();
                Reload();
                Plugin.L.LogInfo($"horse fair: took {f.name} ({f.id})");
                done(null);
            }
            catch (Exception e) { done(Tr.F("error.notsaved", "the horse could not be saved: {why}", ("why", e.Message))); }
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

    /// <summary>Tells the fair how the challenge went (done / failed), so the seller and others can see it.</summary>
    public static void Result(string fairId, string result, Action<string> done)
    {
        var body = Who();
        body["id"] = fairId; body["result"] = result;
        Post("/api/fair/result", body, (root, err) => done(err));
    }

    /// <summary>Reports a story or a whole horse (picture, name) that isn't OK – the admin looks at it; after reports
    /// from a few different players it is hidden until then.</summary>
    public static void Report(string fairId, string kind, Action<string> done)
    {
        var body = Who();
        body["id"] = fairId; body["kind"] = kind;
        Post("/api/fair/report", body, (root, err) => done(err));
    }

    static bool OwnedNow(string uuid)
    {
        try
        {
            var list = DataManager.i?.data?.GetListOfAllHorsesCurrentlyOwned();
            if (list != null) for (int i = 0; i < list.Count; i++) if (list[i]?.uuid == uuid) return true;
        }
        catch { }
        return false;
    }

    /// <summary>Is this horse of ours still waiting in the mod's folder (e.g. the admin took it off the fair)?</summary>
    public static bool StillAway(string fairId)
    {
        var uuid = State.Sent.FirstOrDefault(kv => kv.Value == fairId).Key;
        return uuid != null && File.Exists(Path.Combine(AwayDir, uuid + ".json"));
    }

    /// <summary>Takes an own horse back from the fair (not taken yet): its files come back to the ferry folder.</summary>
    public static void Withdraw(MyListing m, Action<string> done)
    {
        var body = Who();
        body["id"] = m.id;
        Post("/api/fair/withdraw", body, (root, err) =>
        {
            var uuid = State.Sent.FirstOrDefault(kv => kv.Value == m.id).Key;
            if (err != null && !m.expired && !m.removed) { done(err); return; }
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
