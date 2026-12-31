using System;
using System.Collections.Generic;
using System.IO;
using OfficeQuest;
using UnityEngine;

public static class StoryVoiceBankTest
{
    [Serializable] private sealed class Entry { public string key; public int bank, offset, samples; }
    [Serializable] private sealed class Index { public int rate; public Entry[] entries; }
    private static HashSet<string> keys;
    public static bool HasEnglish(string cue)
    {
        if (keys == null)
        {
            string path = Path.Combine(Application.dataPath, "ThirdPartyGameData/Resources/StoryVoice/Index.json");
            var index = JsonUtility.FromJson<Index>(File.ReadAllText(path));
            keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in index.entries) keys.Add(entry.key);
        }
        return keys.Contains("en:" + cue);
    }

    public static void Run()
    {
        var samples = StoryVoiceBank.Decode(new byte[] { 0x01, 0x23, 0x45, 0x67 }, 0, 8);
        int[] expected = { 0, 1, 4, 8, 15, 27, 47, 88 };
        for (int i = 0; i < expected.Length; i++)
            if (Mathf.RoundToInt(samples[i] * 32768f) != expected[i])
                throw new Exception("ADPCM decoder failed at sample " + i);
        string root = Path.Combine(Application.dataPath, "ThirdPartyGameData/Resources/StoryVoice");
        var index = JsonUtility.FromJson<Index>(File.ReadAllText(Path.Combine(root, "Index.json")));
        if (index?.entries == null || index.rate != 22050 || index.entries.Length == 0)
            throw new Exception("Narration bank index is invalid.");
        var lengths = new Dictionary<int, long>();
        foreach (var e in index.entries)
        {
            if (!lengths.TryGetValue(e.bank, out long length))
            {
                string path = Path.Combine(root, "Bank" + e.bank.ToString("000") + ".bytes");
                if (!File.Exists(path) && e.bank == 0) path = Path.Combine(root, "Bank.bytes");
                lengths[e.bank] = length = new FileInfo(path).Length;
            }
            if (string.IsNullOrEmpty(e.key) || e.offset < 0 || e.samples <= 0 ||
                (long)e.offset + (e.samples + 1L) / 2 > length)
                throw new Exception("Narration bank entry is invalid: " + e.key);
        }
        Debug.Log("[StoryVoiceBankTest] PASS: decoder and " + index.entries.Length + " entries.");
    }
}
