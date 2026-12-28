using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class MapLogicTest
{
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); }

    public static void Run()
    {
        try
        {
            EditorSceneManager.OpenScene(StanleyMapImporter.ScenePath);
            var root = GameObject.Find("Map 1 local geometry").transform;
            var data = MapLogicData.Load();
            Check(data?.entities != null && data.entities.Length >= 560, "Map logic is missing.");
            var byNode = data.entities.ToDictionary(e => e.node);
            var mazeExit = data.entities.First(e => e.kind == "portal" && e.name == "officeMZexit_EasyPortal");
            Check(byNode.TryGetValue(mazeExit.target, out var mazeEntry) && mazeEntry.name == "officeMZentry_EasyPortal",
                "The starting corridor portal has no Memory Zone destination.");
            foreach (var portal in data.entities.Where(e => e.kind == "portal" &&
                (e.name == "officeMZexit_EasyPortal" || e.name == "officeMZentry_EasyPortal")))
                Check(MapLogicData.Resolve(root, portal.path).gameObject.activeInHierarchy, "Starting portal was hidden: " + portal.name);
            foreach (var e in data.entities)
            {
                var t = MapLogicData.Resolve(root, e.path);
                Check(t != null && t.name == e.name, "Unresolved entity " + e.name);
                foreach (var link in e.links) Check(byNode.ContainsKey(link.target), "Unresolved output.");
                if (e.kind == "door") Check(t.GetComponent<ImportedHingedDoor>() != null, "Door missing: " + e.name);
                if (e.kind == "scene")
                    foreach (string cue in e.cues)
                        if (data.entities.Any(src => src.links.Any(l => l.target == e.node && (l.input == 0 || l.input == 1))))
                            Check(File.Exists("Assets/ThirdPartyGameData/Resources/StoryAudio/" + cue.ToLowerInvariant() + ".wav"),
                                "Missing voice: " + cue);
            }
            var office = data.entities.First(e => e.kind == "door" && e.name == "427door");
            var door = MapLogicData.Resolve(root, office.path).GetComponent<ImportedHingedDoor>();
            door.Initialize();
            Check(door.IsOpen && door.IsLocked && Mathf.Abs(door.Angle - office.spawnAngle) < .01f,
                "Office door did not use the source spawn state.");
            door.ApplyInput(7); door.ApplyInput(6);
            Check(!door.IsOpen, "A locked door opened.");
            door.ApplyInput(9); door.ApplyInput(6); door.Advance(2);
            Check(door.IsOpen && Mathf.Abs(door.Angle - office.openAngle) < .01f, "Unlock/open failed.");
            door.ApplyInput(8); door.ApplyInput(7); door.Advance(2);
            Check(!door.IsOpen && door.IsLocked, "Scripted close/lock failed.");
            door.ResetDoor();

            var audio = new GameObject("Map logic test audio");
            var narrative = new NarrativeDirector(root, audio.AddComponent<AudioSource>()) { ExternalLogic = true };
            narrative.Begin(); narrative.OpeningFinished(true);
            var logic = new MapLogicRuntime(root, data, narrative, null);
            logic.Begin(true);
            logic.Tick(Vector3.one * 10000, 1.1f); // The source relay unlocks after one second.
            Check(!door.IsLocked && door.IsOpen, "Map spawn relay did not unlock the office door.");
            var brush = data.entities.First(e => e.kind == "brush" && !e.enabled &&
                MapLogicData.Resolve(root, e.path).GetComponent<MeshRenderer>() != null);
            var brushRenderer = MapLogicData.Resolve(root, brush.path).GetComponent<MeshRenderer>();
            Check(!brushRenderer.enabled, "An initially disabled brush is visible.");
            logic.SendInput(brush.node, 12);
            Check(brushRenderer.enabled, "Brush enable failed.");
            logic.SendInput(brush.node, 13);
            Check(!brushRenderer.enabled, "Brush disable failed.");
            var linear = data.entities.First(e => e.kind == "linear" && e.distance > 0 && !e.locked);
            var linearTransform = MapLogicData.Resolve(root, linear.path);
            var mover = linearTransform.GetComponent<ImportedLinearMover>();
            Vector3 closed = linearTransform.localPosition;
            logic.SendInput(linear.node, 6); mover.Advance(100);
            Check(Vector3.Distance(closed, linearTransform.localPosition) > .01f, "Sliding door did not open.");
            logic.SendInput(linear.node, 7); mover.Advance(100);
            Check(Vector3.Distance(closed, linearTransform.localPosition) < .01f, "Sliding door did not close.");
            var compound = data.entities.First(e => e.kind == "trigger" && e.shapes.Any(s => !string.IsNullOrEmpty(s.path)));
            var compoundRoot = MapLogicData.Resolve(root, compound.path);
            Check(compound.shapes.All(s => MapLogicData.Resolve(compoundRoot, s.path) != null), "Compound trigger shape missing.");
            logic.Tick(Vector3.one * 10000, .01f);
            var trigger = data.entities.First(e => e.kind == "trigger" && e.name == "trigger_multiple" &&
                e.links.Any(l => byNode[l.target].name == "theroomrightdoor" && l.input == 7) && e.enabled);
            var targetLink = trigger.links.First(l => byNode[l.target].name == "theroomrightdoor" && l.input == 7);
            var target = MapLogicData.Resolve(root, byNode[targetLink.target].path).GetComponent<ImportedHingedDoor>();
            var triggerTransform = MapLogicData.Resolve(root, trigger.path);
            int before = logic.FiredTriggers;
            logic.Tick(triggerTransform.TransformPoint(trigger.shapes[0].center) + Vector3.up * .65f, .02f);
            Check(logic.FiredTriggers > before && !target.IsOpen, "Story trigger did not close the hall door.");
            logic.Reset();
            narrative.Reset(); narrative.Begin(); narrative.OpeningFinished(true);
            var scene = data.entities.First(e => e.kind == "scene" && e.cues.Length > 0 &&
                data.entities.Any(src => src.links.Any(l => l.target == e.node && (l.input == 0 || l.input == 1))));
            narrative.PlayScene(scene.node, scene.cues);
            narrative.Tick(Vector3.one * 10000, .01f);
            Check(!string.IsNullOrEmpty(narrative.ActiveCue), "Scene narration did not start.");
            narrative.StopScene(scene.node);
            Check(narrative.ActiveCue == "", "Scene cancellation did not stop narration.");
            logic.Dispose();
            UnityEngine.Object.DestroyImmediate(audio);
            Debug.Log("[MapLogicTest] PASS: " + data.entities.Length + " entities, door states, relay, trigger and scene cancellation.");
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            throw;
        }
    }
}
