using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using HarmonyLib;
using UnityEngine;
using Course = CourseManager.Course;
using CompetitionResult = CourseManager.CompetitionResult;

namespace HoofprintHorseFair;

/// <summary>One task of a seller's challenge (numbers only; the server checks them).</summary>
public class ChallengeTask
{
    public string type { get; set; }
    public int value { get; set; }
    public int count { get; set; }
    public int rank { get; set; }
    public string disc { get; set; }
}

/// <summary>A seller's challenge: tasks, the days to do them in, and whether the horse must be given back if not.</summary>
public class ChallengeSpec
{
    public int days { get; set; }
    public bool giveBack { get; set; }
    public List<ChallengeTask> tasks { get; set; } = new();
}

/// <summary>A horse taken from the fair, waiting at the ferry: what comes with it when it is bought.</summary>
public class Pending
{
    public string FairId { get; set; }
    public string Farm { get; set; }
    public string Story { get; set; }
    public ChallengeSpec Challenge { get; set; }
    public bool Rescue { get; set; }          // Rescue Horses adds its own note too
}

/// <summary>A challenge horse at this farm.</summary>
public class Tracked
{
    public string Uuid { get; set; }
    public string Name { get; set; }
    public string FairId { get; set; }
    public string Farm { get; set; }
    public string Story { get; set; }
    public int Start { get; set; }
    public int Days { get; set; }
    public bool GiveBack { get; set; }
    public List<ChallengeTask> Tasks { get; set; } = new();
    public Dictionary<string, int> Count { get; set; } = new();       // task type -> times / days counted
    public Dictionary<string, int> LastDay { get; set; } = new();     // task type -> last day that counted (once a day)
    public List<string> TaskDone { get; set; } = new();
    public int StartPrize { get; set; }
    public int StartFoals { get; set; }
    public List<string> StartInjuries { get; set; } = new();
    public string Status { get; set; } = "running";                  // running, done, failed, leaving (failed, to give back)
    public string Why { get; set; }
    public int End { get; set; }
    public bool Reported { get; set; }
    public int Deadline => Start + Days;          // the last day: it ends when that day is over
}

public class SaveChallenges
{
    public List<string> Arrived { get; set; } = new();               // fair horses already handled in this save
    public List<Tracked> Horses { get; set; } = new();
}

/// <summary>The seller's stories and challenges in the buyer's game, and the Horse Fair fees.</summary>
static class Challenges
{
    // ---------------------------------------------------------------- the list of tasks (same ids as the server)

    public record Kind(string Id, string Label, string Param, int Min, int Max, int Default, string Who, string Hint);

    public static readonly Kind[] Kinds =
    {
        new("conf", "Confidence", "value", 1, 100, 80, null, "Grows with brushing, scritches, treats and riding together."),
        new("str", "Strength", "value", 1, 100, 50, null, "Grows with training rides – up to its potential, not more."),
        new("end", "Endurance", "value", 1, 100, 50, null, "Grows with training rides – up to its potential, not more."),
        new("pot", "% of potential (Strength and Endurance)", "value", 1, 100, 80, null, "100% = fully trained."),
        new("brush", "Brush it yourself on … days", "count", 1, 365, 5, null, "Staff brushing doesn't count."),
        new("feed", "Feed it yourself on … days", "count", 1, 365, 5, null, "Staff feeding doesn't count."),
        new("treats", "Scritches or treats on … days", "count", 1, 365, 5, null, "A scritch or a treat, once a day is enough."),
        new("heal", "Heal all its medical conditions", null, 0, 0, 0, null, "The vet and rest."),
        new("noinjury", "No new injuries", null, 0, 0, 0, null, "For the whole challenge."),
        new("rest", "No riding for the first … days", "count", 1, 365, 3, null, "Groundwork and walks on foot are fine."),
        new("train", "Train it … times", "count", 1, 999, 10, null, "Your own training rides (staff training doesn't count)."),
        new("lessons", "Use it in … riding lessons", "count", 1, 999, 5, null, "Lessons by you or your staff."),
        new("trail", "Finish … trail rides", "count", 1, 999, 3, null, "Walks on foot don't count."),
        new("place", "Place in competitions … times", "count", 1, 999, 2, null, "The farm's normal competitions."),
        new("prize", "Win … coins of prize money", "value", 1, 10_000_000, 1000, null, "Counted from the day it arrives."),
        new("foal", "Have … foals", "count", 1, 50, 1, "nogelding", "A pregnancy takes a while – give it enough days."),
        new("semen", "Sell its semen … times", "count", 1, 999, 3, "stallion", "Fresh or frozen semen sales."),
        new("personality", "Find out its personality", null, 0, 0, 0, null, "The personality test."),
    };

    public static Kind KindOf(string id) => Kinds.FirstOrDefault(k => k.Id == id);
    /// <summary>A task's name and hint in the seller's form, in the game's language (keys task.&lt;id&gt; and task.&lt;id&gt;.hint).</summary>
    public static string Label(Kind k) => Tr.T("task." + k.Id, k.Label);
    public static string HintOf(Kind k) => Tr.T("task." + k.Id + ".hint", k.Hint);
    public static readonly string[] Discs = { "any", "caprilli", "showjumping", "crosscountry" };
    public static string DiscName(string d) => d switch
    {
        "caprilli" => GameWord("Discipline.CAPRILLI", "Caprilli"), "showjumping" => GameWord("Discipline.SHOWJUMPING", "Show jumping"),
        "crosscountry" => GameWord("Discipline.CROSSCOUNTRY", "Cross-country"), _ => Tr.T("chal.anyclass", "any class"),
    };

    /// <summary>A word the game itself has (its language files, also a language mod's); in English the mod's own
    /// spelling stays (so English players see exactly what they saw before).</summary>
    public static string GameWord(string key, string en)
    {
        var s = Tr.Game(key, en);
        return Tr.Code == "EN" ? en : s;
    }

    public static string Text(ChallengeTask t)
    {
        bool one = t.count == 1;
        (string, object) n = ("n", t.count);
        return t.type switch
        {
            "conf" => Tr.F("chal.conf", "Confidence {n}", ("n", t.value)), "str" => Tr.F("chal.str", "Strength {n}", ("n", t.value)),
            "end" => Tr.F("chal.end", "Endurance {n}", ("n", t.value)),
            "pot" => Tr.F("chal.pot", "Strength and Endurance at {n}% of their potential", ("n", t.value)),
            "brush" => one ? Tr.F("chal.brush1", "Brush it yourself on {n} day", n) : Tr.F("chal.brush", "Brush it yourself on {n} days", n),
            "feed" => one ? Tr.F("chal.feed1", "Feed it yourself on {n} day", n) : Tr.F("chal.feed", "Feed it yourself on {n} days", n),
            "treats" => one ? Tr.F("chal.treats1", "Scritches or treats on {n} day", n) : Tr.F("chal.treats", "Scritches or treats on {n} days", n),
            "heal" => Tr.T("chal.heal", "Heal all its medical conditions"),
            "noinjury" => Tr.T("chal.noinjury", "No new injuries"),
            "rest" => one ? Tr.F("chal.rest1", "No riding for the first {n} day", n) : Tr.F("chal.rest", "No riding for the first {n} days", n),
            "train" => one ? Tr.F("chal.train1", "Train it {n} time", n) : Tr.F("chal.train", "Train it {n} times", n),
            "lessons" => one ? Tr.F("chal.lessons1", "Use it in {n} riding lesson", n) : Tr.F("chal.lessons", "Use it in {n} riding lessons", n),
            "trail" => one ? Tr.F("chal.trail1", "Finish {n} trail ride", n) : Tr.F("chal.trail", "Finish {n} trail rides", n),
            "place" => t.rank == 1
                ? (one ? Tr.F("chal.win1", "Win {n} time ({class})", n, ("class", DiscName(t.disc))) : Tr.F("chal.win", "Win {n} times ({class})", n, ("class", DiscName(t.disc))))
                : (one ? Tr.F("chal.top1", "Place in the top 3 {n} time ({class})", n, ("class", DiscName(t.disc))) : Tr.F("chal.top", "Place in the top 3 {n} times ({class})", n, ("class", DiscName(t.disc)))),
            "prize" => Tr.F("chal.prize", "Win {coins} coins of prize money", ("coins", t.value.ToString("N0").Replace(",", " "))),
            "foal" => one ? Tr.F("chal.foal1", "Have {n} foal", n) : Tr.F("chal.foal", "Have {n} foals", n),
            "semen" => one ? Tr.F("chal.semen1", "Sell its semen {n} time", n) : Tr.F("chal.semen", "Sell its semen {n} times", n),
            "personality" => Tr.T("chal.personality", "Find out its personality"),
            _ => "?",
        };
    }

    /// <summary>"3 tasks in 14 days" (also for 1 task / 1 day).</summary>
    public static string TasksInDays(int tasks, int days) =>
        tasks == 1 ? (days == 1 ? Tr.F("chal.tasksdays.1.1", "{n} task in {days} day", ("n", tasks), ("days", days)) : Tr.F("chal.tasksdays.1.n", "{n} task in {days} days", ("n", tasks), ("days", days)))
                   : (days == 1 ? Tr.F("chal.tasksdays.n.1", "{n} tasks in {days} day", ("n", tasks), ("days", days)) : Tr.F("chal.tasksdays.n.n", "{n} tasks in {days} days", ("n", tasks), ("days", days)));

    /// <summary>A rough guess how hard the numbers are for this horse (only a hint – the seller decides).</summary>
    public static string Difficulty(ChallengeTask t, int days, HorseData h)
    {
        double need;          // about how many days it takes
        switch (t.type)
        {
            case "conf": need = Math.Max(0, t.value - (h?.trust ?? 0)) / 3.0; break;
            case "str": need = Math.Max(0, t.value - (h?.strength ?? 0)) / 1.5; if (h != null && t.value > h.strengthPotential) return "<color=#a0461e>" + Tr.T("hint.abovepot", "above its potential – impossible") + "</color>"; break;
            case "end": need = Math.Max(0, t.value - (h?.endurance ?? 0)) / 1.5; if (h != null && t.value > h.endurancePotential) return "<color=#a0461e>" + Tr.T("hint.abovepot", "above its potential – impossible") + "</color>"; break;
            case "pot":
                if (h == null) return "";
                need = Math.Max(Math.Max(0, h.strengthPotential * t.value / 100.0 - h.strength), Math.Max(0, h.endurancePotential * t.value / 100.0 - h.endurance)) / 1.5; break;
            case "brush": case "feed": case "treats":
                if (t.count > days) return "<color=#a0461e>" + Tr.T("hint.moredays", "more days than the challenge has – impossible") + "</color>";
                need = t.count; break;
            case "rest": if (t.count > days) return "<color=#a0461e>" + Tr.T("hint.longer", "longer than the challenge") + "</color>"; return "";
            case "train": case "lessons": need = t.count / 2.0; break;
            case "trail": need = t.count; break;
            case "place": need = t.count * (t.rank == 1 ? 3.0 : 1.5); break;
            case "prize": need = t.value / 400.0; break;
            case "foal": need = 30 + (t.count - 1) * 45; break;
            case "semen": need = t.count / 2.0; break;
            default: return "";
        }
        double r = need / Math.Max(1, days);
        return r <= 0.01 ? "<color=#2f6f1f>" + Tr.T("hint.done", "done already") + "</color>" : r < 0.4 ? "<color=#2f6f1f>" + Tr.T("hint.easy", "easy") + "</color>"
             : r < 0.8 ? Tr.T("hint.ok", "OK")
             : r < 1.2 ? "<color=#b8682a>" + Tr.T("hint.hard", "hard") + "</color>" : "<color=#a0461e>" + Tr.T("hint.veryhard", "very hard") + "</color>";
    }

    // ---------------------------------------------------------------- this save's challenges

    static string loadedFor;
    static SaveChallenges data;

    static string SaveName() => Path.GetFileName((DataManager.currentSaveDirectory ?? "").TrimEnd('/', '\\'));
    static string Dir => Path.Combine(Fair.ModDirPublic, "challenges");

    public static SaveChallenges Current
    {
        get
        {
            var s = SaveName();
            if (string.IsNullOrEmpty(s) || s == "NoSave") return null;
            if (s == loadedFor && data != null) return data;
            loadedFor = s; data = null;
            try
            {
                var f = Path.Combine(Dir, s + ".json");
                if (File.Exists(f)) data = JsonSerializer.Deserialize<SaveChallenges>(File.ReadAllText(f));
            }
            catch (Exception e) { Plugin.L.LogWarning("horse fair challenges: " + e.Message); Fair.KeepBroken(Path.Combine(Dir, s + ".json")); }
            return data ??= new SaveChallenges();
        }
    }

    static void Save()
    {
        if (data == null || string.IsNullOrEmpty(loadedFor)) return;
        try
        {
            Directory.CreateDirectory(Dir);
            Fair.WriteSafely(Path.Combine(Dir, loadedFor + ".json"), JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair challenges: " + e.Message); }
    }

    static HorseData Owned(string uuid)
    {
        var list = DataManager.i?.data?.GetListOfAllHorsesCurrentlyOwned();
        if (list == null) return null;
        for (int i = 0; i < list.Count; i++) if (list[i]?.uuid == uuid) return list[i];
        return null;
    }

    static Tracked Running(string uuid) => Current?.Horses.FirstOrDefault(t => t.Uuid == uuid && t.Status == "running");

    static void Toast(string text, float secs = 8f)
    {
        try { NotificationManager.i?.ShowToast(text, secs, 0f); } catch { }
        Plugin.L.LogInfo("horse fair: " + System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", ""));
    }

    static void AddNote(HorseData h, string note, int reserve = 0)
    {
        try
        {
            var old = h.notes ?? "";
            int room = NotesLimit() - old.Length - (old.Length > 0 ? 2 : 0) - reserve;
            if (note.Length > room)
            {
                Plugin.L.LogInfo($"horse fair: {h.name}'s notes are nearly full – a shorter note ({room} letters left)");
                note = room >= 40 ? note.Substring(0, room - 1) + "…" : null;
            }
            if (note != null) h.notes = old.Length == 0 ? note : old + "\n\n" + note;
        }
        catch { }
    }

    static int notesLimit;

    /// <summary>How long a horse's notes may be: the game's notes field says (read once); 1000 when not found.</summary>
    public static int NotesLimit()
    {
        if (notesLimit > 0) return notesLimit;
        try
        {
            foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppInterop.Runtime.Il2CppType.Of<TMPro.TMP_InputField>()))
            {
                var f = o?.TryCast<TMPro.TMP_InputField>();
                if (f == null || f.characterLimit <= 0) continue;
                var p = f.transform; string path = "";
                for (int i = 0; i < 4 && p != null; i++, p = p.parent) path = p.name + "/" + path;
                if (path.IndexOf("note", StringComparison.OrdinalIgnoreCase) < 0) continue;
                notesLimit = f.characterLimit;
                Plugin.L.LogInfo($"horse fair: the game's notes field '{path}' takes {notesLimit} letters");
                return notesLimit;
            }
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair: notes limit: " + e.Message); }
        return 1000;
    }

    static int Round => DataManager.i?.data?.round ?? 0;

    // ---------------------------------------------------------------- fees

    /// <summary>Takes a Horse Fair fee (a percentage of the horse's value, set in the config) the game's own way.</summary>
    public static int Fee(int value, int percent, string what)
    {
        var d = DataManager.i?.data;
        int fee = (int)Math.Round(Math.Max(0, value) * Math.Clamp(percent, 0, 100) / 100.0);
        if (d == null || fee <= 0) return 0;
        try { fee = Math.Min(fee, Math.Max(0, d.Money)); } catch { }       // never into debt
        if (fee <= 0) return 0;
        try
        {
            d.ChangeMoney(-fee, MoneyMultiplier.NONE, MoneyCategory.HORSES_BUY_SELL, false);
            Plugin.L.LogInfo($"horse fair: {what} fee {fee} coins ({percent}% of {value})");
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair fee: " + e.Message); return 0; }
        try { UnityEngine.Object.FindAnyObjectByType<Ferry>()?.UpdateUi(); } catch { }
        return fee;
    }

    // ---------------------------------------------------------------- a fair horse arrives (bought at the ferry)

    /// <summary>Fair horses bought at the ferry since the last look: the import fee, the story in its notes, and the
    /// challenge starts. Cheap when nothing is waiting.</summary>
    static bool checking;

    public static void CheckArrivals()
    {
        if (checking) return;
        checking = true;
        try { Arrivals(); } finally { checking = false; }
    }

    static void Arrivals()
    {
        var pend = Fair.State.Pending;
        if (pend == null || pend.Count == 0) return;
        var cur = Current;
        if (cur == null) return;
        bool changed = false;
        foreach (var kv in pend.ToList())
        {
            if (cur.Arrived.Contains(kv.Key)) continue;
            var h = Owned(kv.Key);
            if (h == null) continue;
            var p = kv.Value;
            cur.Arrived.Add(kv.Key);
            pend.Remove(kv.Key);
            changed = true;
            int fee = 0;
            try { fee = Fee(h.GetTraderValue(), Plugin.ImportFee.Value, "import"); } catch { }
            var spec = Valid(p.Challenge);
            // the game's notes hold only a few lines, and Rescue Horses needs room for its own note: a short line here,
            // the story and the challenge are in the Horse Fair (tab "My fair horses")
            var note = Tr.F("note.from", "FROM THE HORSE FAIR – {farm}", ("farm", Fair.Plain(p.Farm)));
            bool more = !string.IsNullOrEmpty(p.Story) || spec?.tasks?.Count > 0;
            if (spec != null && spec.tasks?.Count > 0)
            {
                var t = new Tracked
                {
                    Uuid = h.uuid, Name = h.name, FairId = p.FairId, Farm = p.Farm, Start = Round, Days = spec.days,
                    GiveBack = spec.giveBack, Tasks = spec.tasks, StartPrize = h.competitionPrizeMoney, StartFoals = Foals(h),
                    StartInjuries = Injuries(h), Story = p.Story,
                };
                cur.Horses.Add(t);
                note += "\n" + (spec.tasks.Count == 1
                    ? (spec.giveBack ? Tr.F("note.challenge1.back", "Challenge: {n} task until the end of day {day} (or back to the fair)", ("n", 1), ("day", t.Deadline))
                                     : Tr.F("note.challenge1", "Challenge: {n} task until the end of day {day}", ("n", 1), ("day", t.Deadline)))
                    : (spec.giveBack ? Tr.F("note.challenge.back", "Challenge: {n} tasks until the end of day {day} (or back to the fair)", ("n", spec.tasks.Count), ("day", t.Deadline))
                                     : Tr.F("note.challenge", "Challenge: {n} tasks until the end of day {day}", ("n", spec.tasks.Count), ("day", t.Deadline))));
                var tasks = TasksInDays(spec.tasks.Count, spec.days);
                Toast(Tr.F("toast.begins", "<b>{name}'s challenge begins!</b>", ("name", Fair.Plain(h.name))) + "\n" +
                      (spec.giveBack ? Tr.F("toast.begins.back", "{tasks} – or it goes back to the fair. Press {key} to see how it goes.", ("tasks", tasks), ("key", Plugin.JournalKey.Value))
                                     : Tr.F("toast.begins.line", "{tasks}. Press {key} to see how it goes.", ("tasks", tasks), ("key", Plugin.JournalKey.Value))), 12f);
            }
            else if (!string.IsNullOrEmpty(p.Story))
                cur.Horses.Add(new Tracked { Uuid = h.uuid, Name = h.name, FairId = p.FairId, Farm = p.Farm, Start = Round, Story = p.Story, Status = "story", End = Round });
            if (more) note += "\n" + Tr.T("note.more", "Story and challenge: Horse Fair at the ferry → My fair horses.");
            AddNote(h, note, 0);
            if (fee > 0) Toast(Tr.F("toast.fee", "Horse Fair fee for {name}: {fee} coins\n({pct}% of its value, on top of the price you paid at the ferry)",
                                    ("name", Fair.Plain(h.name)), ("fee", fee), ("pct", Plugin.ImportFee.Value)), 8f);
            Plugin.L.LogInfo($"horse fair: {h.name} arrived from the fair ({p.FairId})" + (spec != null ? $", challenge {spec.tasks.Count} tasks / {spec.days} days" : ""));
        }
        if (changed) { Fair.SaveStatePublic(); Save(); Evaluate(false); }
    }

    /// <summary>A challenge from the internet, checked again here: 1-365 days, at most 6 known tasks (each once) with
    /// numbers in their ranges. Null when nothing is left.</summary>
    public static ChallengeSpec Valid(ChallengeSpec s)
    {
        if (s?.tasks == null || s.days < 1 || s.days > 365) return null;
        var seen = new HashSet<string>();
        var tasks = new List<ChallengeTask>();
        foreach (var x in s.tasks)
        {
            var k = x == null ? null : KindOf(x.type);
            if (k == null || !seen.Add(x.type) || tasks.Count >= 6) continue;
            if (k.Param == "value" && (x.value < k.Min || x.value > k.Max)) continue;
            if (k.Param == "count" && (x.count < k.Min || x.count > k.Max)) continue;
            if (x.type == "place" && x.rank != 1 && x.rank != 3) continue;
            if (x.type == "place" && Array.IndexOf(Discs, x.disc) < 0) x.disc = "any";
            tasks.Add(x);
        }
        return tasks.Count == 0 ? null : new ChallengeSpec { days = s.days, giveBack = s.giveBack, tasks = tasks };
    }

    // ---------------------------------------------------------------- progress

    static int Foals(HorseData h)
    {
        int n = 0;
        var l = h?.uuidOffsprings;
        if (l != null) for (int i = 0; i < l.Count; i++) if (l[i] != "customer") n++;
        return n;
    }

    static readonly MedicalCondition[] injuries =
    {
        MedicalCondition.ABRASION, MedicalCondition.INFECTED_ABRASION, MedicalCondition.CUT, MedicalCondition.INFECTED_CUT,
        MedicalCondition.LAME, MedicalCondition.SADDLE_SORES, MedicalCondition.HOOF_ABSCESS, MedicalCondition.TENDON_INJURY,
        MedicalCondition.LAMINITIS, MedicalCondition.SEPSIS, MedicalCondition.THRUSH,
    };

    static bool Active(MedicalConditionData m, int round)
    {
        if (m == null || m.type == MedicalCondition.NONE) return false;
        try
        {
            if (!m.CanBeRidden()) return true;
            return !m.treated && round < m.aquiredInRound + m.GetDuration();
        }
        catch { return !m.treated; }
    }

    static List<string> Injuries(HorseData h)
    {
        var r = new List<string>();
        var l = h?.medicalConditions;
        if (l != null)
            for (int i = 0; i < l.Count; i++)
                if (Active(l[i], Round) && Array.IndexOf(injuries, l[i].type) >= 0) r.Add(l[i].type.ToString());
        return r;
    }

    static bool Healthy(HorseData h)
    {
        var l = h?.medicalConditions;
        if (l != null)
            for (int i = 0; i < l.Count; i++)
                if (Active(l[i], Round) && l[i].type != MedicalCondition.HUNGRY && l[i].type != MedicalCondition.THIRSTY
                    && l[i].type != MedicalCondition.EXHAUSTED) return false;
        return true;
    }

    static int Cnt(Tracked t, string k) => t.Count.TryGetValue(k, out var v) ? v : 0;

    /// <summary>Counts once (or once a day) for the horse's running challenge.</summary>
    static void Bump(string uuid, string type, bool oncePerDay)
    {
        var t = Running(uuid);
        if (t == null || !t.Tasks.Any(x => x.type == type)) return;
        if (oncePerDay)
        {
            if (t.LastDay.TryGetValue(type, out var d) && d == Round) return;
            t.LastDay[type] = Round;
        }
        t.Count[type] = Cnt(t, type) + 1;
        Save();
        Evaluate(false);
    }

    /// <summary>"12/20" style progress of one task (for the window); done tasks say so.</summary>
    public static string Progress(Tracked t, ChallengeTask x)
    {
        if (t.TaskDone.Contains(x.type) || t.Status == "done") return "<color=#2f6f1f>" + Tr.T("progress.done", "✓ done") + "</color>";
        if (t.Status != "running") return "<color=#a0461e>" + Tr.T("progress.notdone", "not done") + "</color>";
        var h = Owned(t.Uuid);
        int days = Round - t.Start;
        return x.type switch
        {
            "conf" => $"{h?.trust}/{x.value}", "str" => $"{h?.strength}/{x.value}", "end" => $"{h?.endurance}/{x.value}",
            "pot" => h == null ? "" : Tr.F("progress.pot", "{str}% / {end}% of {n}%", ("str", Pct(h.strength, h.strengthPotential)), ("end", Pct(h.endurance, h.endurancePotential)), ("n", x.value)),
            "rest" => Tr.F("progress.rest", "{a}/{b} days", ("a", Math.Min(days, x.count)), ("b", x.count)),
            "noinjury" => Tr.T("progress.noinjury", "so far so good"),
            "heal" => Tr.T("progress.heal", "not healed yet"),
            "prize" => $"{Math.Max(0, (h?.competitionPrizeMoney ?? t.StartPrize) - t.StartPrize)}/{x.value}",
            "foal" => $"{Math.Max(0, Foals(h) - t.StartFoals)}/{x.count}",
            "personality" => Tr.T("progress.personality", "not known yet"),
            _ => $"{Cnt(t, x.type)}/{x.count}",
        };
    }

    static int Pct(int v, int pot) => pot <= 0 ? 0 : (int)Math.Floor(v * 100.0 / pot);

    static bool Reached(Tracked t, ChallengeTask x, HorseData h)
    {
        switch (x.type)
        {
            case "conf": return h.trust >= x.value;
            case "str": return h.strength >= x.value;
            case "end": return h.endurance >= x.value;
            case "pot": return Pct(h.strength, h.strengthPotential) >= x.value && Pct(h.endurance, h.endurancePotential) >= x.value;
            case "heal": return Healthy(h);
            case "prize": return h.competitionPrizeMoney - t.StartPrize >= x.value;
            case "foal": return Foals(h) - t.StartFoals >= x.count;
            case "personality": return h.personalitiesTested;
            case "rest": return Round - t.Start >= x.count;
            case "noinjury": return false;          // only at the end
            default: return Cnt(t, x.type) >= x.count;
        }
    }

    /// <summary>Checks every running challenge of this save. dayEnded: the game just started a new day (deadlines).</summary>
    public static void Evaluate(bool dayEnded)
    {
        var cur = Current;
        if (cur == null) return;
        bool changed = false;
        foreach (var t in cur.Horses.Where(x => x.Status == "running").ToList())
        {
            var h = Owned(t.Uuid);
            if (h == null)
            {
                // sold, died or gone: after its time it simply counts as not done (no horse to give back)
                if (Round > t.Deadline) { t.Status = "failed"; t.End = Round; t.Why = Tr.T("why.left", "the horse left the farm"); Report(t, false); changed = true; }
                continue;
            }
            // a new injury ends "no new injuries" (and the challenge)
            if (t.Tasks.Any(x => x.type == "noinjury"))
            {
                var now = Injuries(h);
                var fresh = now.Where(i => !t.StartInjuries.Contains(i)).ToList();
                if (fresh.Count > 0)
                {
                    var what = GameWord("MedicalCondition." + fresh[0], fresh[0].ToLowerInvariant().Replace('_', ' '));
                    Finish(t, h, false, Tr.F("why.hurt", "it got hurt ({what})", ("what", what))); changed = true; continue;
                }
                t.StartInjuries.RemoveAll(i => !now.Contains(i));     // healed ones may not come back
            }
            foreach (var x in t.Tasks)
                if (x.type != "noinjury" && !t.TaskDone.Contains(x.type) && Reached(t, x, h))
                {
                    t.TaskDone.Add(x.type); changed = true;
                    if (t.Tasks.Count > 1) Toast(Tr.F("toast.task", "{name}: <b>{task}</b> ✓", ("name", Fair.Plain(h.name)), ("task", Text(x))), 6f);
                }
            var rest = t.Tasks.Where(x => x.type != "noinjury").ToList();
            bool allDone = rest.All(x => t.TaskDone.Contains(x.type));
            bool timeUp = Round > t.Deadline;           // N whole days after the day it was bought
            if (allDone && (rest.Count > 0 || timeUp)) { Finish(t, h, true, null); changed = true; }
            else if (timeUp) { Finish(t, h, false, Tr.T("why.time", "the time ran out")); changed = true; }
        }
        if (changed) Save();
    }

    static void Finish(Tracked t, HorseData h, bool ok, string why)
    {
        t.End = Round; t.Why = why;
        if (ok)
        {
            t.Status = "done";
            AddNote(h, Tr.F("note.done", "Fair challenge completed on day {day}!", ("day", Round)));
            int took = Round - t.Start;
            Toast(took == 1
                ? Tr.F("toast.done1", "<b>{name}'s challenge is done!</b>\nAll tasks from {farm} completed in {n} day.", ("name", Fair.Plain(h.name)), ("farm", Fair.Plain(t.Farm)), ("n", took))
                : Tr.F("toast.done", "<b>{name}'s challenge is done!</b>\nAll tasks from {farm} completed in {n} days.", ("name", Fair.Plain(h.name)), ("farm", Fair.Plain(t.Farm)), ("n", took)), 12f);
        }
        else
        {
            t.Status = t.GiveBack ? "leaving" : "failed";
            AddNote(h, Tr.F("note.failed", "Fair challenge not completed (day {day}).", ("day", Round)));
            Toast(Tr.F("toast.failed", "<b>{name}'s challenge failed</b> – {why}.", ("name", Fair.Plain(h.name)), ("why", why)) +
                  (t.GiveBack ? "\n" + Tr.F("toast.failed.back", "{name} goes back to the fair tonight.", ("name", Fair.Plain(h.name))) : ""), 12f);
        }
        Report(t, ok);
        // the horse leaves at the next day change (Leaving), never while it's being ridden or used in a lesson
    }

    static void Report(Tracked t, bool ok)
    {
        if (t.Reported || string.IsNullOrEmpty(t.FairId)) return;
        Fair.Result(t.FairId, ok ? "done" : "failed", err => { if (err == null) { t.Reported = true; Save(); } });
    }

    /// <summary>The horse leaves the farm the game's own way – exactly like Export Horse at the ferry. A mare in foal
    /// stays until the foal is born.</summary>
    static void GiveBack(Tracked t, HorseData h)
    {
        var d = DataManager.i?.data;
        if (d == null || h == null) return;
        if (Pregnant(d, h))
        {
            Plugin.L.LogInfo($"horse fair: {h.name} is in foal – goes back to the fair after the foal is born");
            return;
        }
        try
        {
            d.RemoveHorseFromYardOrBoarding(h, WhereaboutsType.EXPORTED);
            t.Status = "failed";
            Plugin.L.LogInfo($"horse fair: {h.name} went back to the fair (challenge failed)");
        }
        catch (Exception e) { Plugin.L.LogWarning($"horse fair: giving {h.name} back: {e.Message}"); }
    }

    static bool Pregnant(SaveGameData d, HorseData h)
    {
        try
        {
            var l = d.foalsAndPregnancies;
            if (l == null) return false;
            for (int i = 0; i < l.Count; i++)
                if (l[i] != null && l[i].uuidMother == h.uuid) return true;
        }
        catch (Exception e) { Plugin.L.LogWarning("horse fair: pregnancy check: " + e.Message); }
        return false;
    }

    /// <summary>At the day change: failed must-give-back horses leave the farm (a mare in foal after the birth).
    /// Also a horse that is back after the save was loaded again without saving leaves again.</summary>
    static void Leaving()
    {
        var cur = Current;
        if (cur == null) return;
        foreach (var t in cur.Horses.Where(x => x.GiveBack && (x.Status == "leaving" || x.Status == "failed")).ToList())
        {
            var h = Owned(t.Uuid);
            if (h == null) { if (t.Status == "leaving") { t.Status = "failed"; Save(); } continue; }
            bool waited = t.Status == "leaving" && Round - t.End > 1;
            GiveBack(t, h);
            if (t.Status == "failed")
            {
                Toast(waited ? Tr.F("toast.foalborn", "{name}'s foal is born – {name} went back to the fair.", ("name", Fair.Plain(h.name)))
                             : Tr.F("toast.wentback", "{name} went back to the fair (the challenge wasn't done in time).", ("name", Fair.Plain(h.name))), 10f);
                Save();
            }
        }
    }

    /// <summary>Results the fair hasn't heard yet (no connection at the time): sent again.</summary>
    static void RetryReports()
    {
        var cur = Current;
        if (cur == null) return;
        foreach (var t in cur.Horses.Where(x => !x.Reported && (x.Status == "done" || x.Status == "failed" || x.Status == "leaving")))
            Report(t, t.Status == "done");
    }

    /// <summary>Newest first (the latest bought on top); finished ones stay until removed.</summary>
    public static IEnumerable<Tracked> ForWindow() =>
        Current?.Horses.Select((t, i) => (t, i)).OrderByDescending(x => x.t.Start).ThenByDescending(x => x.i).Select(x => x.t) ?? Enumerable.Empty<Tracked>();

    /// <summary>Removes a finished challenge from the list (the horse and its notes stay as they are).</summary>
    public static void Remove(Tracked t)
    {
        if (t == null || t.Status == "running" || t.Status == "leaving") return;     // finished ones and stories
        Current?.Horses.Remove(t);
        Save();
    }

    public static int Today => Round;

    // ---------------------------------------------------------------- the game's events

    static int staff;          // > 0 while the stable staff work (their care doesn't count as "yourself")

    static bool Groundwork(string course)
    {
        if (string.IsNullOrEmpty(course)) return false;
        var c = course.ToLowerInvariant();
        return c.Contains("tutorial") || c.Contains(".leading") || c.Contains(".lunge") || c.Contains(".desensiti")
            || (c.StartsWith("course.trail.") && c.EndsWith("walk"));
    }

    static void Safe(string what, Action a)
    {
        try { a(); } catch (Exception e) { Plugin.L.LogWarning($"horse fair challenge ({what}): {e.Message}"); }
    }

    [HarmonyPatch]
    internal static class Hooks
    {
        [HarmonyPrefix, HarmonyPatch(typeof(SaveGameData), nameof(SaveGameData.StaffCareForHorsesMorning))] static void S1() => staff++;
        [HarmonyFinalizer, HarmonyPatch(typeof(SaveGameData), nameof(SaveGameData.StaffCareForHorsesMorning))] static void E1() => staff = Math.Max(0, staff - 1);
        [HarmonyPrefix, HarmonyPatch(typeof(SaveGameData), nameof(SaveGameData.StaffCareForHorsesEvening))] static void S2() => staff++;
        [HarmonyFinalizer, HarmonyPatch(typeof(SaveGameData), nameof(SaveGameData.StaffCareForHorsesEvening))] static void E2() => staff = Math.Max(0, staff - 1);
        [HarmonyPrefix, HarmonyPatch(typeof(SaveGameData), nameof(SaveGameData.StaffTrainHorses))] static void S3() => staff++;
        [HarmonyFinalizer, HarmonyPatch(typeof(SaveGameData), nameof(SaveGameData.StaffTrainHorses))] static void E3() => staff = Math.Max(0, staff - 1);
        [HarmonyPrefix, HarmonyPatch(typeof(SaveGameData), nameof(SaveGameData.StaffGiveLessons))] static void S4() => staff++;
        [HarmonyFinalizer, HarmonyPatch(typeof(SaveGameData), nameof(SaveGameData.StaffGiveLessons))] static void E4() => staff = Math.Max(0, staff - 1);

        [HarmonyPrefix, HarmonyPatch(typeof(HorseData), nameof(HorseData.AddActivity))]
        static void Activity(HorseData __instance, ActivityType __0) => Safe("activity", () =>
        {
            var h = __instance;
            if (h == null || Fair.State.Pending == null) return;
            var t = Running(h.uuid);
            if (t == null) return;
            bool own = staff == 0;
            Plugin.L.LogInfo($"horse fair: activity {__0} for {h.name}{(own ? "" : " (staff)")}");
            switch (__0)
            {
                case ActivityType.BRUSH: if (own) Bump(h.uuid, "brush", true); break;
                case ActivityType.FEED: if (own) Bump(h.uuid, "feed", true); break;
                case ActivityType.LESSON: Rode(t, h); Bump(h.uuid, "lessons", false); break;
                case ActivityType.COMPETITION: Rode(t, h); break;
                case ActivityType.TRADE_SEMEN: Bump(h.uuid, "semen", false); break;
            }
        });

        internal static void Rode(Tracked t, HorseData h)
        {
            var r = t.Tasks.FirstOrDefault(x => x.type == "rest");
            if (r == null || t.TaskDone.Contains("rest") || Round - t.Start >= r.count) return;
            Finish(t, h, false, Tr.F("why.ridden", "it was ridden on day {day} of its rest", ("day", Round - t.Start + 1)));
            Save();
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Sidescroller), nameof(Sidescroller.FinishCourse))]
        static void CourseDone(Sidescroller __instance) => Safe("course", () =>
        {
            var h = DataManager.i?.currentlySelectedHorse;
            var course = __instance.selectedCourse;
            var t = h == null ? null : Running(h.uuid);
            if (t == null || course == null || Groundwork(course.name)) return;
            var trails = CourseManager.i?.trails;
            bool trail = false;
            if (trails != null) for (int i = 0; i < trails.Length; i++) if (trails[i] != null && trails[i].name == course.name) trail = true;
            Plugin.L.LogInfo($"horse fair: {h.name} rode {course.name} (trail {trail}, finished {__instance.courseFinished})");
            bool competition = course.name.StartsWith("course.competition.");
            Rode(t, h);                                    // any ride ends "no riding" days
            if (Running(h.uuid) == null || !__instance.courseFinished) return;
            if (trail) Bump(h.uuid, "trail", false);
            else if (!competition) Bump(h.uuid, "train", false);
        });

        // The place is only final when the results table is shown (other riders, penalties); at RideDone it could come
        // out too good (1st instead of 6th), and the game calls RideDone twice. So RideDone only notes our result and
        // the place is worked out when the player presses OK on the results.
        static CompetitionResult pending;
        static Course pendingCourse;

        [HarmonyPostfix, HarmonyPatch(typeof(CompetitionResult), nameof(CompetitionResult.RideDone))]
        static void RideDone(CompetitionResult __instance, Course __0) => Safe("competition", () =>
        {
            if (__instance == null || string.IsNullOrEmpty(__instance.horseUuid)) return;
            if (Running(__instance.horseUuid)?.Tasks.Any(x => x.type == "place") != true) return;
            pending = __instance;
            pendingCourse = __0;
        });

        [HarmonyPrefix, HarmonyPatch(typeof(Sidescroller), nameof(Sidescroller.ContinueAfterCompetitionResult))]
        static void ResultsClosed() => Safe("competition", () =>
        {
            var mine = pending;
            var __0 = pendingCourse;
            pending = null; pendingCourse = null;
            if (mine == null || string.IsNullOrEmpty(mine.horseUuid) || mine.eliminated) return;
            var t = Running(mine.horseUuid);
            var task = t?.Tasks.FirstOrDefault(x => x.type == "place");
            if (task == null) return;
            var all = new List<CompetitionResult>();
            var list = DataManager.i?.competitionResults;
            if (list != null)
                for (int i = 0; i < list.Count; i++)
                    if (list[i] != null) all.Add(list[i]);
            if (!all.Any(x => x.Pointer == mine.Pointer)) all.Add(mine);
            // the game's own order of results (its comparison), best first
            all.Sort((a, b) => a.CompareTo(b));
            if (all.Count > 1 && all[0].eliminated && !all[^1].eliminated) all.Reverse();
            int rank = all.FindIndex(x => x.Pointer == mine.Pointer) + 1;
            string disc = __0 == null ? "any" : __0.discipline switch
            {
                Discipline.CAPRILLI => "caprilli", Discipline.SHOWJUMPING => "showjumping", Discipline.CROSSCOUNTRY => "crosscountry", _ => "any",
            };
            Plugin.L.LogInfo($"horse fair: {mine.horseName} placed {rank} of {all.Count} in {__0?.name} ({disc}) – first: {all[0].riderName} {all[0].time:0.0}s/{all[0].penalties}");
            if (rank <= task.rank && (task.disc == "any" || task.disc == disc)) Bump(mine.horseUuid, "place", false);
        });

        /// <summary>The day ends: scritches/treats today count, then deadlines and the new day's checks.</summary>
        [HarmonyPrefix, HarmonyPatch(typeof(SaveGameData), nameof(SaveGameData.IncreaseRound))]
        static void DayEnds() => Safe("day end", () =>
        {
            var cur = Current;
            if (cur == null) return;
            foreach (var t in cur.Horses.Where(x => x.Status == "running" && x.Tasks.Any(k => k.type == "treats")))
            {
                var h = Owned(t.Uuid);
                if (h != null && (h.scritchesAmountToday > 0 || h.treatsAmountToday > 0)) Bump(t.Uuid, "treats", true);
            }
        });

        [HarmonyPostfix, HarmonyPatch(typeof(SaveGameData), nameof(SaveGameData.IncreaseRound))]
        static void NewDay() => Safe("new day", () => { staff = 0; CheckArrivals(); Evaluate(true); Leaving(); RetryReports(); });

        [HarmonyPostfix, HarmonyPatch(typeof(Ferry), nameof(Ferry.OnDisable))]
        static void FerryClosed() => Safe("ferry", () => { CheckArrivals(); RetryReports(); });

        [HarmonyPostfix, HarmonyPatch(typeof(Ferry), nameof(Ferry.UpdateUi))]
        static void FerryChanged() => Safe("ferry", CheckArrivals);
    }
}
