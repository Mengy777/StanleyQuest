using System;
using System.Collections.Generic;
using UnityEngine;

namespace OfficeQuest
{
    // Local IMA ADPCM narration. Decode only the clips currently being played.
    public static class StoryVoiceBank
    {
        [Serializable] private sealed class Entry { public string key; public int bank, offset, samples; }
        [Serializable] private sealed class Index { public int rate; public Entry[] entries; }
        private static readonly int[] Steps = {
            7,8,9,10,11,12,13,14,16,17,19,21,23,25,28,31,34,37,41,45,50,55,60,66,
            73,80,88,97,107,118,130,143,157,173,190,209,230,253,279,307,337,
            371,408,449,494,544,598,658,724,796,876,963,1060,1166,1282,1411,
            1552,1707,1878,2066,2272,2499,2749,3024,3327,3660,4026,4428,
            4871,5358,5894,6484,7132,7845,8630,9493,10442,11487,12635,
            13899,15289,16818,18500,20350,22385,24623,27086,29794,32767
        };
        private static readonly int[] Adjustment = { -1,-1,-1,-1,2,4,6,8 };
        private static Dictionary<string, Entry> entries;
        private static readonly Dictionary<int, byte[]> banks = new Dictionary<int, byte[]>();
        private static readonly List<int> bankOrder = new List<int>();
        private static int rate;
        private static readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<string> recent = new List<string>();

        public static AudioClip Get(string cue, bool russian)
        {
            if (!Application.isPlaying || string.IsNullOrEmpty(cue)) return null;
            if (entries == null && !Load()) return null;
            string key = (russian ? "ru:" : "en:") + cue;
            if (!entries.TryGetValue(key, out var entry)) return null;
            if (clips.TryGetValue(key, out var cached) && cached != null)
            {
                recent.Remove(key); recent.Add(key);
                return cached;
            }
            byte[] data = GetBank(entry.bank);
            if (data == null) return null;
            int bytes = (entry.samples + 1) / 2;
            if (entry.offset < 0 || entry.samples <= 0 || entry.offset > data.Length - bytes) return null;
            var samples = Decode(data, entry.offset, entry.samples);
            var clip = AudioClip.Create("Narrator " + key, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            clips[key] = clip; recent.Add(key);
            while (recent.Count > 4)
            {
                string oldest = recent[0]; recent.RemoveAt(0);
                if (clips.TryGetValue(oldest, out var old) && old != null) UnityEngine.Object.Destroy(old);
                clips.Remove(oldest);
            }
            return clip;
        }

        public static float[] Decode(byte[] source, int offset, int count)
        {
            var samples = new float[count];
            int predictor = 0, index = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                int packed = source[offset + (i >> 1)];
                int nibble = (i & 1) == 0 ? packed >> 4 : packed & 15;
                int step = Steps[index], delta = step >> 3;
                if ((nibble & 1) != 0) delta += step >> 2;
                if ((nibble & 2) != 0) delta += step >> 1;
                if ((nibble & 4) != 0) delta += step;
                predictor = Math.Max(-32768, Math.Min(32767, predictor + ((nibble & 8) != 0 ? -delta : delta)));
                index = Math.Max(0, Math.Min(88, index + Adjustment[nibble & 7]));
                samples[i] = predictor / 32768f;
            }
            return samples;
        }

        private static bool Load()
        {
            var index = Resources.Load<TextAsset>("StoryVoice/Index");
            if (index == null) return false;
            var parsed = JsonUtility.FromJson<Index>(index.text);
            if (parsed?.entries == null || parsed.rate <= 0) return false;
            rate = parsed.rate;
            entries = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in parsed.entries)
                if (!string.IsNullOrEmpty(entry.key)) entries[entry.key] = entry;
            Resources.UnloadAsset(index);
            return true;
        }

        private static byte[] GetBank(int number)
        {
            if (banks.TryGetValue(number, out var data))
            {
                bankOrder.Remove(number); bankOrder.Add(number);
                return data;
            }
            var asset = Resources.Load<TextAsset>("StoryVoice/Bank" + number.ToString("000"));
            if (asset == null && number == 0) asset = Resources.Load<TextAsset>("StoryVoice/Bank");
            if (asset == null) return null;
            data = asset.bytes;
            Resources.UnloadAsset(asset);
            banks[number] = data; bankOrder.Add(number);
            while (bankOrder.Count > 2)
            {
                int oldest = bankOrder[0]; bankOrder.RemoveAt(0); banks.Remove(oldest);
            }
            return data;
        }
    }
}
