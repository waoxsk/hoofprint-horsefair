using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace HoofprintHorseFair;

/// <summary>Translations (shared by all Hoofprint mods: ~/hoofprint-tools/lang/Tr.cs.template). Every text the player sees goes through T/F with a key and its English text.
/// A file lang/&lt;CODE&gt;.txt next to the DLL (CODE = the game's language, e.g. DE, FR, PT-BR) replaces
/// the English text key by key; lines that are missing or empty stay English.
/// File format: "key = text", # starts a comment, \n is a new line.</summary>
static class Tr
{
    /// <summary>The game's English language names (Lang "LanguageKey") and their language-file codes.</summary>
    public static readonly (string code, string name)[] Languages =
    {
        ("EN", "English"), ("DE", "German"), ("FR", "French"), ("ES-ES", "Spanish (Spain)"),
        ("ES-LA", "Spanish (Latin America)"), ("IT", "Italian"), ("NL", "Dutch"), ("PT-PT", "Portuguese (Portugal)"),
        ("PT-BR", "Brazilian Portuguese"), ("PL", "Polish"), ("CZ", "Czech"), ("SK", "Slovak"), ("HU", "Hungarian"),
        ("RO", "Romanian"), ("DK", "Danish"), ("NO", "Norwegian"), ("SW", "Swedish"), ("FI", "Finnish"),
        ("CH", "Swiss German"), ("TR", "Turkish"), ("RU", "Russian"), ("UK", "Ukrainian"),
        ("JA", "Japanese"), ("KO", "Korean"), ("ZH-CN", "Simplified Chinese"),
    };

    static Dictionary<string, string> map = new();
    static string loaded;          // language code of 'map'
    static float nextCheck;
    static DateTime loadedStamp;

    public static string Code { get; private set; } = "EN";

    /// <summary>Folders searched for the language file: "lang" next to the DLL, then the usual install folder
    /// (a mod manager may have put the DLL somewhere else), then the plugins folder itself.</summary>
    static IEnumerable<string> Dirs()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string dll = null;
        try { dll = Path.GetDirectoryName(typeof(Tr).Assembly.Location); } catch { }
        string plugins = null;
        try { plugins = BepInEx.Paths.PluginPath; } catch { }
        foreach (var d in new[] {
            string.IsNullOrEmpty(dll) ? null : Path.Combine(dll, "lang"),
            string.IsNullOrEmpty(plugins) ? null : Path.Combine(plugins, "HoofprintHorseFair", "lang"),
            string.IsNullOrEmpty(plugins) ? null : Path.Combine(plugins, "lang"),
        })
        {
            if (d == null) continue;
            string full; try { full = Path.GetFullPath(d); } catch { full = d; }
            if (seen.Add(full)) yield return full;
        }
    }

    /// <summary>The language file for 'code': CZ.txt, also when Windows made it CZ.txt.txt, or named after the
    /// language (Czech.txt). Null when there is none.</summary>
    static string FindFile(string code, string name)
    {
        foreach (var d in Dirs())
        {
            string[] files;
            try { if (!Directory.Exists(d)) continue; files = Directory.GetFiles(d); } catch { continue; }
            foreach (var want in new[] { code, name })
            {
                if (string.IsNullOrEmpty(want)) continue;
                // the exact name first: an old "CZ.txt.txt" next to a new "CZ.txt" must not win
                foreach (var f in files)
                    if (string.Equals(Path.GetFileName(f), want + ".txt", StringComparison.OrdinalIgnoreCase)) return f;
                foreach (var f in files)
                {
                    var n = Path.GetFileName(f);
                    while (n.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                    if (n.Length != Path.GetFileName(f).Length && string.Equals(n.Trim(), want, StringComparison.OrdinalIgnoreCase)) return f;
                }
            }
        }
        return null;
    }

    static string langName;   // the game's language name in English ("Czech")

    /// <summary>The game's current language as a file code ("EN" when unknown).</summary>
    static string GameLanguage()
    {
        try
        {
            var n = Lang.gs("LanguageKey")?.Trim();
            langName = n;
            if (string.IsNullOrEmpty(n)) return "EN";
            foreach (var (code, name) in Languages)
                if (string.Equals(name, n, StringComparison.OrdinalIgnoreCase)) return code;
            // a language added by a language mod: the file is named after the language ("Estonian.txt")
            foreach (var ch in Path.GetInvalidFileNameChars()) n = n.Replace(ch, '_');
            return n;
        }
        catch { return "EN"; }
    }

    /// <summary>Follows the game's language and reloads the file when it changed (checked at most once a second).</summary>
    static void Refresh()
    {
        float now;
        try { now = Time.unscaledTime; } catch { now = 0; }
        if (loaded != null && now < nextCheck) return;
        nextCheck = now + 1f;
        Code = GameLanguage();
        var f = FindFile(Code, langName);
        DateTime stamp = DateTime.MinValue;
        try { if (f != null) stamp = File.GetLastWriteTimeUtc(f); } catch { }
        if (loaded == Code && stamp == loadedStamp) return;
        if (loaded != Code)
        {
            Plugin.L.LogInfo($"[FAIR] game language: {Code} ({langName})");
            if (f == null && Code != "EN")
                Plugin.L.LogInfo($"[FAIR] no {Code}.txt found, using English. Looked in: " + string.Join(" | ", Dirs()));
        }
        loaded = Code; loadedStamp = stamp;
        map = new();
        if (stamp == DateTime.MinValue) return;
        try
        {
            foreach (var raw in File.ReadAllLines(f))
            {
                var line = raw.TrimStart('﻿');
                if (line.TrimStart().StartsWith("#")) continue;
                int i = line.IndexOf('=');
                if (i <= 0) continue;
                var k = line.Substring(0, i).Trim();
                var v = line.Substring(i + 1).Trim();
                if (k.Length == 0 || v.Length == 0) continue;
                map[k] = v.Replace("\\n", "\n");
            }
            Plugin.L.LogInfo($"[FAIR] language {Code}: {map.Count} translated line(s) from {f}");
        }
        catch (Exception e) { Plugin.L.LogWarning($"[FAIR] language file {f}: {e.Message}"); }
    }

    /// <summary>The text for 'key' in the game's language, or the English text.</summary>
    public static string T(string key, string en)
    {
        Refresh();
        return map.TryGetValue(key, out var s) ? s : en;
    }

    /// <summary>T with {name} placeholders filled in.</summary>
    public static string F(string key, string en, params (string name, object value)[] args)
    {
        var s = T(key, en);
        foreach (var (n, v) in args) s = s.Replace("{" + n + "}", v?.ToString() ?? "");
        return s;
    }

    /// <summary>A text of the game itself (its own language files, also a language mod's), or 'en' when the
    /// game has no such key. Our own file can still override it with the same key.</summary>
    public static string Game(string key, string en)
    {
        Refresh();
        if (map.TryGetValue(key, out var mine)) return mine;
        try
        {
            var s = Lang.gs(key);
            if (!string.IsNullOrWhiteSpace(s) && s != key && !s.StartsWith("#")) return s;
        }
        catch { }
        return en;
    }

    /// <summary>he/she, him/her, his/her in the game's language.</summary>
    public static string He(bool mare) => mare ? T("word.she", "she") : T("word.he", "he");
    public static string HeCap(bool mare) => mare ? T("word.She", "She") : T("word.He", "He");
    public static string Him(bool mare) => mare ? T("word.her", "her") : T("word.him", "him");
    public static string His(bool mare) => mare ? T("word.her.possessive", "her") : T("word.his", "his");
}
