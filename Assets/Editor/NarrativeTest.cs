using System;
using System.IO;
using System.Linq;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class NarrativeTest
{
    [Serializable] private sealed class Entries { public NarrativeDirector.Entry[] entries; }

    public static void Run()
    {
        try
        {
            EditorSceneManager.OpenScene(StanleyMapImporter.ScenePath);
            var root = GameObject.Find("Map 1 local geometry");
            Check(root != null, "Map root is missing.");
            Check(Array.Exists(root.GetComponentsInChildren<ImportedHingedDoor>(true),
                door => door.name == "427door"), "Door 427 is missing.");
            Check(root.GetComponent<MapAreaVisibility>() != null &&
                root.GetComponent<MapAreaVisibility>().AreaCount >= 10, "Expanded areas are missing.");
            var doors = root.GetComponentsInChildren<ImportedHingedDoor>(true);
            Check(doors.Any(door => door.name == "broomclosetdoor") &&
                doors.Any(door => door.name == "staircasedoor") &&
                doors.Any(door => door.name == "bossentrancedoor"), "Branch doors are missing.");
            var asset = Resources.Load<TextAsset>("Story/Map1Story");
            Check(asset != null, "Local story metadata is missing.");
            var entries = JsonUtility.FromJson<Entries>(asset.text).entries;
            Check(entries != null && entries.Length > 0, "No exported story triggers.");
            var source = new GameObject("Narrative test audio");
            var director = new NarrativeDirector(root.transform, source.AddComponent<AudioSource>());
            Check(director.VolumeCount == entries.Length, "Some trigger paths did not resolve.");
            Check(director.HasBothPassages, "Two-door passage markers are missing.");
            Check(File.Exists("Assets/StreamingAssets/StanleyQuest/intro.mp4"), "Streaming opening movie is missing.");
            var frames = Resources.Load<TextAsset>("StoryVideo/intro-frames");
            Check(frames != null && IntroFrames.ValidHeader(frames.bytes), "Opening frame fallback is missing.");
            var glass = root.GetComponentsInChildren<Renderer>(true)
                .SelectMany(renderer => renderer.sharedMaterials)
                .Where(material => material != null && material.name.IndexOf("glasswindow", StringComparison.OrdinalIgnoreCase) >= 0)
                .Distinct().ToArray();
            Check(glass.Length > 0, "Window glass is missing.");
            Check(glass.All(material => material.color.a > 0 && material.color.a < .3f &&
                material.GetFloat("_ZWrite") == 0 && material.GetFloat("_Cull") == (float)CullMode.Off &&
                material.renderQueue == (int)RenderQueue.Transparent), "Window glass is opaque.");
            Check(Resources.Load<AudioClip>("StoryAudio/intro_1_00") != null, "Opening voice is missing.");
            Check(Resources.Load<AudioClip>("StoryAudio/two_doors_00") != null, "Door narration is missing.");
            Check(Array.Exists(root.GetComponentsInChildren<Transform>(true), t => t.name == "officeCentrance_EasyPortal") &&
                Array.Exists(root.GetComponentsInChildren<Transform>(true), t => t.name == "officeCexit_EasyPortal") &&
                Array.Exists(root.GetComponentsInChildren<Transform>(true), t => t.name == "rightdoor1_EasyPortal") &&
                Array.Exists(root.GetComponentsInChildren<Transform>(true), t => t.name == "rightdoor2_EasyPortal") &&
                Array.Exists(root.GetComponentsInChildren<Transform>(true), t => t.name == "lounge2entrance_EasyPortal") &&
                Array.Exists(root.GetComponentsInChildren<Transform>(true), t => t.name == "lounge2exit_EasyPortal"),
                "Office portal pair is missing.");

            Vector3 outside = new Vector3(10000, 10000, 10000);
            director.Begin();
            director.Tick(outside, 1.6f);
            Check(director.ActiveCue == "intro_1_00" && !string.IsNullOrEmpty(director.Caption),
                "Opening caption did not start.");
            director.SetPaused(true);
            director.Tick(outside, 50f);
            Check(director.ActiveCue == "intro_1_00", "Pause advanced the narration.");
            director.SetPaused(false);
            director.OpeningFinished(true);
            director.Tick(outside, .01f);
            Check(director.ActiveCue == "" && director.Caption == "",
                "Skipping the opening did not stop its narration.");
            director.Tick(outside, 120f);
            director.OpeningFinished(true);
            director.Tick(outside, 1.6f);
            Check(director.ActiveCue == "", "Skipped narration repeated.");

            director.Reset();
            director.Begin();
            director.OpeningFinished(false);
            bool reachedOfficeNarration = false;
            for (int i = 0; i < 1200 && !reachedOfficeNarration; i++)
            {
                director.Tick(outside, .1f);
                reachedOfficeNarration = director.ActiveCue == "intro_2_00";
            }
            Check(reachedOfficeNarration, "Unskipped opening lost its office narration.");

            director.Reset();
            director.Begin();
            director.Tick(outside, .01f);
            var first = entries[0];
            Transform target = root.transform;
            foreach (string part in first.path.Split('/')) target = target.GetChild(int.Parse(part));
            Vector3 inside = target.TransformPoint(first.center) + Vector3.up * .65f;
            director.Tick(inside, .01f);
            Check(director.TriggeredCount == 0, "Scene triggers ran during the opening.");
            director.OpeningFinished(true);
            director.Tick(inside, .01f);
            Check(director.TriggeredCount == 0, "Skip replayed a trigger already surrounding the player.");
            director.Tick(outside, .01f);
            director.Tick(inside, .01f);
            Check(director.TriggeredCount > 0, "Entering the scene volume did not trigger narration.");
            int count = director.TriggeredCount;
            director.Tick(inside, .01f);
            director.Tick(outside, .01f);
            director.Tick(inside, .01f);
            if (first.once) Check(director.TriggeredCount == count, "One-shot trigger repeated.");

            director.Reset();
            director.Begin();
            director.OpeningFinished(true);
            var markers = root.GetComponentsInChildren<Transform>(true);
            var right = Array.Find(markers, t => t.name == "rightdoor1_EasyPortal");
            director.Tick(right.TransformPoint(new Vector3(0, .8f, 0)) + Vector3.up * .65f, .01f);
            Check(director.SelectedPassage == 2, "Right-hand route was not recognized.");

            director.Reset();
            director.Begin();
            director.OpeningFinished(true);
            director.Tick(outside, 120f);
            var kill = Array.Find(entries, entry => entry.action == "kill");
            Check(kill != null, "Scene stop command is missing.");
            target = root.transform;
            foreach (string part in kill.path.Split('/')) target = target.GetChild(int.Parse(part));
            director.Tick(target.TransformPoint(kill.center) + Vector3.up * .65f, .01f);
            Check(director.DisabledCount > 0, "Scene stop command did not disable its cue.");

            director.Reset();
            Check(director.DisabledCount == 0, "Reset did not restore stopped scenes.");
            Check(director.TriggeredCount == 0 && director.ActiveCue == "" && director.Caption == "",
                "Reset did not clear narrative state.");
            director.Begin();
            director.Tick(outside, 1.6f);
            Check(director.ActiveCue == "intro_1_00", "Opening did not restart.");
            UnityEngine.Object.DestroyImmediate(source);
            Debug.Log("[NarrativeTest] PASS: " + entries.Length + " scene links, opening, door 427, pause, trigger, stop and reset.");
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            throw;
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
