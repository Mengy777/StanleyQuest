using System;
using System.Collections.Generic;

namespace OfficeQuest
{
    // Unity scene names and the original game's changelevel destinations.
    public static class StoryMapCatalog
    {
        public const int LastMap = 30;
        private static readonly Dictionary<string, int> destinations = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            { "map1", 1 }, { "map2", 2 }, { "freedom", 3 }, { "map_two", 4 }, { "map_one", 5 },
            { "redstairs", 6 }, { "redstair", 6 }, { "tape", 7 }, { "incorrect", 8 }, { "bucket_quiz", 9 },
            { "zending", 10 }, { "map_death", 11 }, { "bucket_confusion_ending", 12 },
            { "apartment_ending", 13 }, { "buttonworld", 14 }, { "firewatch", 15 },
            { "newcontentpartone", 16 }, { "newcontentparttwo", 17 }, { "playtest", 18 },
            { "theonlymap", 19 }, { "thefirstmap", 20 }, { "boss-return-1", 21 },
            { "boss-return-2", 22 }, { "boss-return-3", 23 }, { "memoryzonepartone", 24 },
            { "memoryzoneparttwo", 25 }, { "memoryzonepartthree", 26 },
            { "rocketleague", 27 }, { "babygame", 28 }, { "map", 29 }, { "eight", 30 }
        };

        public static string Scene(int number) => "Map" + number + "VR";
        public static string ScenePath(int number) => "Assets/ThirdPartyGameData/Map" + number + "/" + Scene(number) + ".unity";

        public static bool TryResolve(string destination, out int number)
        {
            string key = (destination ?? "").Trim();
            const string suffix = "_ud_master";
            if (key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                key = key.Substring(0, key.Length - suffix.Length);
            return destinations.TryGetValue(key, out number);
        }
    }
}
