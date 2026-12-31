using System;
using System.Collections.Generic;
using UnityEngine;

namespace OfficeQuest
{
    // Checkpoints are written at scene boundaries. Physics and transient
    // puzzle state are intentionally recreated from the scene on reload.
    public static class StoryProgress
    {
        private const string CheckpointKey = "StanleyQuest.Checkpoint.v1";
        private const string EndingsKey = "StanleyQuest.Endings.v1";
        [Serializable] private sealed class EndingList { public int[] maps; }

        public static int Checkpoint
        {
            get
            {
                int map = PlayerPrefs.GetInt(CheckpointKey, 0);
                return map >= 1 && map <= StoryMapCatalog.LastMap ? map : 0;
            }
        }

        public static void SaveCheckpoint(int map)
        {
            if (map < 1 || map > StoryMapCatalog.LastMap) return;
            PlayerPrefs.SetInt(CheckpointKey, map);
            PlayerPrefs.Save();
        }

        private static HashSet<int> ReadEndings()
        {
            var result = new HashSet<int>();
            try
            {
                var list = JsonUtility.FromJson<EndingList>(PlayerPrefs.GetString(EndingsKey, "{}"));
                foreach (int map in list?.maps ?? Array.Empty<int>())
                    if (map >= 1 && map <= StoryMapCatalog.LastMap) result.Add(map);
            }
            catch (ArgumentException) { }
            return result;
        }

        public static int VisitedEndingCount => ReadEndings().Count;
        public static bool HasVisitedEnding(int map) => ReadEndings().Contains(map);

        public static void MarkEnding(int map)
        {
            if (map < 1 || map > StoryMapCatalog.LastMap) return;
            var endings = ReadEndings();
            if (!endings.Add(map)) return;
            var values = new int[endings.Count];
            endings.CopyTo(values);
            Array.Sort(values);
            PlayerPrefs.SetString(EndingsKey, JsonUtility.ToJson(new EndingList { maps = values }));
            PlayerPrefs.Save();
        }
    }
}
