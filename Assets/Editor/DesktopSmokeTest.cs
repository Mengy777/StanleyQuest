using System;
using System.Collections.Generic;
using System.Reflection;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Desktop play-mode smoke test. Run in batch mode with graphics enabled.
[InitializeOnLoad]
public static class DesktopSmokeTest
{
    private const string Active = "StanleyQuest.Smoke.Active";
    private const string Stage = "StanleyQuest.Smoke.Stage";
    private const string Result = "StanleyQuest.Smoke.Result";
    private const string Deadline = "StanleyQuest.Smoke.Deadline";
    private const string RuntimeError = "StanleyQuest.Smoke.RuntimeError";

    static DesktopSmokeTest()
    {
        Application.logMessageReceived += OnLog;
        EditorApplication.update += Update;
        EditorApplication.playModeStateChanged += StateChanged;
    }

    public static void Run()
    {
        EditorSceneManager.OpenScene(StanleyMapImporter.ScenePath);
        SessionState.SetBool(Active, true);
        SessionState.SetInt(Stage, 0);
        SessionState.SetInt(Result, -1);
        SessionState.SetBool(RuntimeError, false);
        SessionState.SetFloat(Deadline, (float)EditorApplication.timeSinceStartup + 180f);
        EditorApplication.isPlaying = true;
    }

    private static void OnLog(string message, string stack, LogType type)
    {
        if (!SessionState.GetBool(Active, false)) return;
        if ((type == LogType.Exception || type == LogType.Error || type == LogType.Assert) &&
            stack != null && stack.Contains("OfficeQuest."))
            SessionState.SetBool(RuntimeError, true);
    }

    private static T Field<T>(object instance, string name)
    {
        return (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);
    }

    private static void Update()
    {
        if (!SessionState.GetBool(Active, false) || !EditorApplication.isPlaying) return;
        try
        {
            if (EditorApplication.timeSinceStartup > SessionState.GetFloat(Deadline, 0))
                throw new Exception("Desktop smoke test timed out.");
            var player = UnityEngine.Object.FindFirstObjectByType<OfficeBootstrap>();
            if (player == null) return;
            var menu = player.GetComponent<VrMainMenu>();
            var director = Field<NarrativeDirector>(player, "narrative");
            if (menu == null || director == null) return;
            int stage = SessionState.GetInt(Stage, 0);
            if (stage == 0)
            {
                if (!menu.IsOpen) return;
                menu.Close();
                SessionState.SetInt(Stage, 1);
                return;
            }
            if (stage == 1)
            {
                if (!director.ActiveCue.StartsWith("intro_1_")) return;
                var opening = Field<VrOpening>(player, "opening");
                if (opening == null || !opening.Ready || opening.Finished)
                    throw new Exception("Opening movie did not prepare.");
                opening.Skip();
                SessionState.SetInt(Stage, 2);
                return;
            }
            if (stage == 2)
            {
                if (!Field<bool>(director, "openingFinished")) return;
                var voice = Field<AudioSource>(director, "voice");
                if (director.ActiveCue != "" || director.Caption != "" || voice.isPlaying || voice.clip != null)
                    throw new Exception("Skipping did not stop the opening narration.");
                var door = Array.Find(UnityEngine.Object.FindObjectsByType<ImportedHingedDoor>(FindObjectsSortMode.None),
                    d => d.name == "427door");
                if (door == null) throw new Exception("Door 427 not found.");
                if (door.IsLocked) return; // The authored spawn relay unlocks it after one second.
                using (var frames = new IntroFrames())
                    if (!frames.Load() || !frames.Show(10f) || frames.Texture == null)
                        throw new Exception("Opening frame fallback could not decode.");
                if (!door.IsOpen || door.IsLocked) throw new Exception("Door 427 did not start open and unlock.");
                door.GetComponent<OfficeAction>().InvokeAction();
                if (door.IsOpen) throw new Exception("Door 427 did not close.");
                door.Advance(2f);
                CheckPortal(Field<OfficePortals>(player, "portals"));
                menu.Open(Camera.main.transform);
                SessionState.SetInt(Stage, 3);
                return;
            }
            if (stage == 3)
            {
                if (!menu.IsOpen || !Field<bool>(director, "paused"))
                    throw new Exception("Menu did not pause narration.");
                var root = Field<Transform>(menu, "root");
                var head = Camera.main.transform;
                Click(menu, head, root.TransformPoint(new Vector3(-.98f, -.49f, 0)));
                Click(menu, head, root.TransformPoint(new Vector3(-.91f, -.39f, 0)));
                if (menu.IsOpen || Field<bool>(director, "openingFinished"))
                    throw new Exception("Restart did not close the menu and reset narration.");
                SessionState.SetInt(Stage, 4);
                return;
            }
            if (stage == 4 && director.ActiveCue.StartsWith("intro_1_"))
            {
                Debug.Log("[DesktopSmokeTest] PASS: menu, opening movie, fallback frames, skip, portals, door 427, pause and restart.");
                Finish(0);
            }
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            Finish(1);
        }
    }

    private static void Click(VrMainMenu menu, Transform head, Vector3 point)
    {
        menu.Tick(new Ray(head.position, point - head.position), true, out bool onPanel);
        if (!onPanel) throw new Exception("Synthetic menu ray missed.");
    }

    private static void CheckPortal(OfficePortals portals)
    {
        if (portals == null || !portals.Available || !portals.HasRightPair || !portals.HasLoungePair) throw new Exception("Portal pairs unavailable.");
        var ends = Field<Transform[]>(portals, "ends");
        var centers = Field<Vector3[]>(portals, "centers");
        var targets = Field<int[]>(portals, "targets");
        Transform lounge = ends[5];
        while (lounge.parent != null && lounge.parent.name != "Map 1 local geometry") lounge = lounge.parent;
        if (!portals.IsDestinationNear(lounge, ends[4].position, 10f) ||
            portals.IsDestinationNear(lounge, new Vector3(10000, 10000, 10000), 10f))
            throw new Exception("Lounge area prefetch failed.");
        var rig = new GameObject("Portal test rig");
        var head = new GameObject("Portal test head").transform;
        head.SetParent(rig.transform, false);
        var body = rig.AddComponent<CharacterController>();
        var activated = new List<GameObject>();
        try
        {
            // The synthetic rig is independent of the real player used by area streaming.
            // Temporarily activate the six portal areas for the traversal test.
            for (int i = 0; i < 6; i++)
                for (Transform t = ends[i]; t != null; t = t.parent)
                    if (!t.gameObject.activeSelf) { activated.Add(t.gameObject); t.gameObject.SetActive(true); }
            for (int i = 0; i < 6; i++)
            {
                portals.ResetTracking();
                rig.transform.position = ends[i].TransformPoint(centers[i] + new Vector3(0, 0, .05f));
                portals.Traverse(rig.transform, head, body, .02f);
                var crossing = new Vector3(0, 0, -.05f);
                rig.transform.position = ends[i].TransformPoint(centers[i] + crossing);
                portals.Traverse(rig.transform, head, body, .02f);
                var expected = ends[targets[i]].TransformPoint(centers[targets[i]] + Quaternion.Euler(0, 180, 0) * crossing);
                if (Vector3.Distance(head.position, expected) > .05f)
                    throw new Exception("Portal traversal produced the wrong position for " + i + ".");
            }
        }
        finally
        {
            portals.ResetTracking();
            for (int i = activated.Count - 1; i >= 0; i--) activated[i].SetActive(false);
            UnityEngine.Object.Destroy(rig);
        }
    }

    private static void Finish(int code)
    {
        SessionState.SetInt(Result, code);
        EditorApplication.isPlaying = false;
    }

    private static void StateChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(Active, false)) return;
        int code = SessionState.GetInt(Result, -1);
        if (code < 0) return;
        if (SessionState.GetBool(RuntimeError, false)) code = 1;
        SessionState.SetBool(Active, false);
        if (Application.isBatchMode) EditorApplication.Exit(code);
    }
}
