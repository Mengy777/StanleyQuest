using System;
using System.Collections.Generic;
using System.Linq;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ExtendedStoryTest
{
    [Serializable] private sealed class Line { public string id; }
    [Serializable] private sealed class Lines { public Line[] lines; }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    public static void RunAll()
    {
        RegressionSuite.Run();
        Run();
    }

    public static void Run()
    {
        try
        {
            int entities = 0, phases = 0, links = 0;
            var unsupported = new HashSet<string>();
            for (int n = 1; n <= StoryMapCatalog.LastMap; n++)
            {
                Check(AssetDatabase.LoadAssetAtPath<SceneAsset>(StoryMapCatalog.ScenePath(n)) != null,
                    "Missing scene " + n);
                EditorSceneManager.OpenScene(StoryMapCatalog.ScenePath(n));
                var root = GameObject.Find("Map " + n + " local geometry");
                Check(root != null && UnityEngine.Object.FindFirstObjectByType<OfficeBootstrap>() != null,
                    "Missing playable root " + n);
                var logic = MapLogicData.Load(n);
                Check(logic?.entities != null, "Missing logic " + n);
                var nodes = logic.entities.ToDictionary(e => e.node);
                var lineAsset = Resources.Load<TextAsset>("Story/Map" + n + "Lines");
                Check(lineAsset != null, "Missing captions " + n);
                var lineIds = new HashSet<string>((JsonUtility.FromJson<Lines>(lineAsset.text)?.lines ??
                    Array.Empty<Line>()).Select(l => l.id), StringComparer.OrdinalIgnoreCase);
                foreach (var e in logic.entities)
                {
                    var target = MapLogicData.Resolve(root.transform, e.path);
                    Check(target != null && target.name == e.name, $"Map {n}: unresolved {e.name}");
                    foreach (var l in e.links ?? Array.Empty<MapLogicData.Link>())
                        Check(nodes.ContainsKey(l.target), $"Map {n}: broken link {l.target}");
                    if (e.kind == "scene")
                        foreach (string cue in e.cues ?? Array.Empty<string>())
                            if (!lineIds.Contains(cue)) Debug.LogWarning($"Map {n}: missing caption {cue}");
                    if (e.kind == "level" && !string.IsNullOrEmpty(e.destination) &&
                        !StoryMapCatalog.TryResolve(e.destination, out _)) unsupported.Add(e.destination);
                }
                entities += nodes.Count;
                if (n < 6) continue;
                var asset = Resources.Load<TextAsset>("Story/Map" + n + "Phases");
                Check(asset != null, "Missing phase graph " + n);
                var graph = JsonUtility.FromJson<MapPhaseRuntime.Graph>(asset.text);
                var motionAsset = Resources.Load<TextAsset>("Story/Map" + n + "Motion");
                Check(motionAsset != null, "Missing motion catalog " + n);
                if (n == 6)
                {
                    var motion = new PhaseMotionPlayer(root.transform, n);
                    var moving = MapLogicData.Resolve(root.transform, "2/0/28/0");
                    Check(moving != null, "Missing escape pod transform");
                    motion.Play(5, "open");
                    var start = moving.localPosition;
                    motion.Tick(1.5f);
                    Check((moving.localPosition - start).sqrMagnitude > .001f, "Escape pod motion did not advance");
                }
                foreach (var t in graph.targets)
                    Check(MapLogicData.Resolve(root.transform, t.path) != null, $"Map {n}: missing phase target {t.id}");
                foreach (var l in graph.links)
                    Check(nodes.ContainsKey(l.source) && l.target >= 0 && l.target < graph.targets.Length,
                        $"Map {n}: invalid phase link");
                phases += graph.phases.Length;
                links += graph.links.Length;
            }
            Debug.Log($"[ExtendedStoryTest] PASS: {StoryMapCatalog.LastMap} scenes, {entities} entities, " +
                $"{phases} phases, {links} phase links. Special destinations: {string.Join(", ", unsupported)}");
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            throw;
        }
    }
}
