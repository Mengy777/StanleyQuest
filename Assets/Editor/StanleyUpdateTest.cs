using System;
using System.Linq;
using OfficeQuest;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class StanleyUpdateTest
{
    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception("[StanleyUpdateTest] " + message);
    }

    public static void Run()
    {
        var avatar = StanleyAvatar.Create();
        Check(avatar != null, "2013 Stanley avatar resources failed to load");
        avatar.Dispose();
        var panel = new GameObject("Keypad test");
        var keypad = new BossKeypad(panel.transform);
        for (int i = 0; i < 3; i++) Check(keypad.Press(1, 0) == 0, "Premature keypad result");
        Check(keypad.Press(1, 0) == -1 && keypad.Digits == "1111", "Incorrect code feedback");
        keypad.Tick(2);
        Check(keypad.Digits == "", "Incorrect code did not clear");
        foreach (int digit in new[] { 2, 8, 4 }) Check(keypad.Press(digit, 3) == 0, "Premature acceptance");
        Check(keypad.Press(5, 3) == 1 && keypad.Solved, "Correct code was rejected");
        keypad.Press(1, 4);
        Check(keypad.Digits == "2845", "Solved keypad changed");
        UnityEngine.Object.DestroyImmediate(panel);

        EditorSceneManager.OpenScene(StanleyMapImporter.ScenePath);
        var root = GameObject.Find("Map 1 local geometry").transform;
        var data = MapLogicData.Load();
        var voice = new GameObject("Boss route test");
        var narrative = new NarrativeDirector(root, voice.AddComponent<AudioSource>()) { ExternalLogic = true };
        narrative.Begin(); narrative.OpeningFinished(true);
        var logic = new MapLogicRuntime(root, data, narrative, null);
        logic.Begin(true);
        logic.Tick(Vector3.one * 10000, .01f); // Consume the initial trigger suppression.
        var entry = data.entities.First(e => e.node == 5864);
        var entryTransform = MapLogicData.Resolve(root, entry.path);
        logic.Tick(entryTransform.TransformPoint(entry.shapes[0].center) + Vector3.up * .65f, .01f);
        logic.Tick(Vector3.one * 10000, 1f);
        narrative.Tick(Vector3.one * 10000, .01f);
        Check(narrative.ActiveCue.StartsWith("boss_1_"), "Boss introduction did not play");
        foreach (char digit in "1111")
            logic.Press(data.entities.First(e => e.name == "kb" + digit).node);
        narrative.Tick(Vector3.one * 10000, .01f);
        Check(narrative.ActiveCue.StartsWith("boss_incorrect_"), "Incorrect code narration missing");
        var door = data.entities.First(e => e.name == "bossofficedoor");
        var doorTransform = MapLogicData.Resolve(root, door.path);
        var mover = doorTransform.GetComponent<ImportedLinearMover>();
        var second = data.entities.First(e => e.name == "bossofficedoor2");
        var secondTransform = MapLogicData.Resolve(root, second.path);
        var secondMover = secondTransform.GetComponent<ImportedLinearMover>();
        var window = MapLogicData.Resolve(root, "17/0/0/37");
        Check(window != null && window.GetComponent<Collider>() != null, "Passage glass collider missing");
        Vector3 before = doorTransform.localPosition;
        Vector3 secondBefore = secondTransform.localPosition;
        Vector3 glassBefore = window.position, panelBefore = doorTransform.position;
        foreach (char digit in "2845")
            logic.Press(data.entities.First(e => e.name == "kb" + digit).node);
        logic.Tick(Vector3.one * 10000, .7f); // Deliver the delayed second panel.
        mover.Advance(10);
        secondMover.Advance(10);
        narrative.Tick(Vector3.one * 10000, .01f);
        Check(narrative.ActiveCue.StartsWith("boss_success_"), "Success narration missing");
        Check(Vector3.Distance(before, doorTransform.localPosition) > 3f, "First passage panel did not clear");
        Check(Vector3.Distance(secondBefore, secondTransform.localPosition) > 3f, "Second passage panel did not clear");
        Check(Vector3.Distance(window.position - glassBefore, doorTransform.position - panelBefore) < .001f,
            "Glass collider did not follow the panel");
        Physics.SyncTransforms();
        var glass = window.GetComponent<Collider>();
        Check(Vector3.Distance(glass.bounds.center, glassBefore) > 2f, "Glass collider still blocks the opening");
        var fire = data.entities.First(e => e.name == "bossofficefireup");
        var fireTransform = MapLogicData.Resolve(root, fire.path);
        var fireMover = fireTransform.GetComponent<ImportedLinearMover>();
        Check(fireMover != null, "Fireplace mover missing");
        Vector3 fireBefore = fireTransform.localPosition;
        for (int i = 0; i < 100; i++)
        {
            logic.Tick(Vector3.one * 10000, .05f);
            fireMover.Advance(.05f);
        }
        Check(logic.FireplaceSoundPlayed, "Fireplace sound was not scheduled");
        Check(Vector3.Distance(fireBefore, fireTransform.localPosition) > .1f,
            "Correct code did not open the fireplace");
        logic.Reset();
        Check(!logic.FireplaceSoundPlayed, "Fireplace did not reset");
        logic.Dispose();
        UnityEngine.Object.DestroyImmediate(voice);
        Debug.Log("[StanleyUpdateTest] PASS: keypad, boss narration and passage.");
    }
}
