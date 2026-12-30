using System;
using System.IO;
using System.Linq;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class StoryRouteTest
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    public static void Run()
    {
        try
        {
            for (int number = 1; number <= 3; number++)
            {
                string scene = number == 1 ? StanleyMapImporter.ScenePath :
                    number == 2 ? StanleyMapImporter.Map2Scene : StanleyMapImporter.Map3Scene;
                EditorSceneManager.OpenScene(scene);
                var root = GameObject.Find("Map " + number + " local geometry").transform;
                var data = MapLogicData.Load(number);
                Check(data?.entities != null, "Missing map logic " + number);
                var nodes = data.entities.ToDictionary(e => e.node);
                foreach (var e in data.entities)
                {
                    var transform = MapLogicData.Resolve(root, e.path);
                    Check(transform != null && transform.name == e.name, "Unresolved map entity " + e.name);
                    foreach (var link in e.links ?? Array.Empty<MapLogicData.Link>())
                        Check(nodes.ContainsKey(link.target), "Unresolved story link.");
                }
                var audio = new GameObject("Story route test audio");
                var narrative = new NarrativeDirector(root, audio.AddComponent<AudioSource>(), number) { ExternalLogic = true };
                narrative.BeginLevel();
                var logic = new MapLogicRuntime(root, data, narrative, null);
                string destination = null;
                logic.LevelChangeRequested += value => destination = value;
                logic.Begin(false, number == 3);
                if (number < 3)
                {
                    if (number == 2)
                    {
                        var trainSpec = data.entities.First(e => e.kind == "train" && e.name == "freedomelevator");
                        var train = MapLogicData.Resolve(root, trainSpec.path).GetComponent<ImportedTrackTrain>();
                        Check(train != null && nodes[trainSpec.target].kind == "path", "Elevator path is missing.");
                        var player = UnityEngine.Object.FindFirstObjectByType<OfficeBootstrap>();
                        Vector3 spawn = new SerializedObject(player).FindProperty("spawnPosition").vector3Value;
                        Physics.SyncTransforms();
                        Check(Physics.RaycastAll(spawn + Vector3.up * .3f, Vector3.down, .8f, ~0,
                            QueryTriggerInteraction.Ignore).Any(h => h.collider.GetComponentInParent<ImportedTrackTrain>() == train),
                            "Elevator spawn has no supporting collider.");
                        Vector3 start = train.transform.position;
                        for (int step = 0; step < 1000 && !train.GateIsOpen; step++)
                        {
                            logic.Tick(Vector3.one * 10000, .1f);
                            train.Advance(.1f);
                        }
                        var blocker = train.GetComponentsInChildren<Transform>(true)
                            .First(t => t.name == "Door Blocker").GetComponent<Collider>();
                        Check(Vector3.Distance(start, train.transform.position) > 40 && !blocker.enabled,
                            "Freedom elevator did not reach and open its exit.");
                    }
                    var button = data.entities.First(e => e.kind == "button" &&
                        e.name == (number == 1 ? "freedombutton" : "freedom_enable") && e.enabled);
                    logic.Press(button.node);
                    logic.Tick(Vector3.one * 10000, 10f);
                    Check(destination == (number == 1 ? "map2_UD_MASTER" : "freedom_UD_MASTER"),
                        "Freedom transition failed on map " + number);
                    if (number == 1)
                    {
                        foreach (string name in new[] { "narratortheroom1", "narratortheroom3" })
                        {
                            var sceneSpec = data.entities.First(e => e.name == name && e.kind == "scene");
                            Check(data.entities.Any(e => e.kind == "trigger" &&
                                (e.links ?? Array.Empty<MapLogicData.Link>()).Any(l => l.target == sceneSpec.node)),
                                "Missing choice trigger for " + name);
                            narrative.Reset(); narrative.BeginLevel();
                            logic.SendInput(sceneSpec.node, 1);
                            narrative.Tick(Vector3.one * 10000, .01f);
                            Check(narrative.ActiveCue == sceneSpec.cues[0], "Choice narration failed: " + name);
                        }
                        destination = null;
                        var confusion = data.entities.First(e => e.kind == "button" && e.name == "confusionbutton");
                        logic.Press(confusion.node);
                        logic.Tick(Vector3.one * 10000, 10f);
                        Check(destination == "map_two_UD_MASTER", "Confusion transition failed.");
                    }
                }
                else
                {
                    logic.Tick(Vector3.one * 10000, 10f);
                    narrative.Tick(Vector3.one * 10000, .01f);
                    Check(!string.IsNullOrEmpty(narrative.ActiveCue), "Freedom narration did not start.");
                    var trigger = data.entities.First(e => e.name == "walkscene_trigger");
                    var shape = trigger.shapes[0];
                    var tr = MapLogicData.Resolve(root, trigger.path);
                    logic.Tick(tr.TransformPoint(shape.center) + Vector3.up * .65f, .01f);
                    Check(logic.FiredTriggers > 0, "Freedom walk trigger did not fire.");
                    var door = data.entities.First(e => e.kind == "linear" && e.name == "bigdoor");
                    var mover = MapLogicData.Resolve(root, door.path).GetComponent<ImportedLinearMover>();
                    Vector3 closed = mover.transform.localPosition;
                    logic.SendInput(door.node, 6);
                    mover.Advance(12);
                    Check(Vector3.Distance(closed, mover.transform.localPosition) > 5,
                        "The Freedom door did not open.");
                }
                logic.Dispose();
                UnityEngine.Object.DestroyImmediate(audio);
            }
            CheckExpansion(4, StanleyMapImporter.Map4Scene, "map_one_UD_MASTER");
            CheckExpansion(5, StanleyMapImporter.Map5Scene, null);
            Debug.Log("[StoryRouteTest] PASS: office to Map 2, Freedom transition, ending narration and walk trigger.");
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            throw;
        }
    }

    private static void CheckExpansion(int number, string scene, string next)
    {
        EditorSceneManager.OpenScene(scene);
        var root = GameObject.Find("Map " + number + " local geometry").transform;
        var data = MapLogicData.Load(number);
        var nodes = data.entities.ToDictionary(e => e.node);
        foreach (var entity in data.entities)
        {
            var target = MapLogicData.Resolve(root, entity.path);
            Check(target != null && target.name == entity.name, "Unresolved expansion entity " + entity.name);
            foreach (var link in entity.links ?? Array.Empty<MapLogicData.Link>())
                Check(nodes.ContainsKey(link.target), "Unresolved expansion link.");
        }
        var audio = new GameObject("Expansion test audio");
        var narrative = new NarrativeDirector(root, audio.AddComponent<AudioSource>(), number) { ExternalLogic = true };
        narrative.BeginLevel();
        var logic = new MapLogicRuntime(root, data, narrative, null);
        string destination = null;
        logic.LevelChangeRequested += value => destination = value;
        logic.Begin(false);
        if (next != null)
        {
            var level = data.entities.First(e => e.kind == "level" && e.destination == next);
            logic.SendInput(level.node, 10);
            logic.SendInput(level.node, 26);
            Check(destination == next, "Expansion transition failed on map " + number);
        }
        else
        {
            var sceneSpec = data.entities.First(e => e.kind == "scene" && e.name == "con5");
            logic.SendInput(sceneSpec.node, 1);
            narrative.Tick(Vector3.one * 10000, .01f);
            Check(narrative.ActiveCue == sceneSpec.cues[0], "Confusion restart narration failed.");
        }
        logic.Dispose();
        UnityEngine.Object.DestroyImmediate(audio);
    }
}
