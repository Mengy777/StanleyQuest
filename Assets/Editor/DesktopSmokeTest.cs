using System;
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
                var door = Array.Find(UnityEngine.Object.FindObjectsByType<ImportedHingedDoor>(FindObjectsSortMode.None),
                    d => d.name == "427door");
                if (door == null) throw new Exception("Door 427 not found.");
                door.GetComponent<OfficeAction>().InvokeAction();
                if (!Field<bool>(door, "open") || !Field<bool>(director, "officeOpened"))
                    throw new Exception("Door did not open or trigger narration.");
                menu.Open(Camera.main.transform);
                SessionState.SetInt(Stage, 2);
                return;
            }
            if (stage == 2)
            {
                if (!menu.IsOpen || !Field<bool>(director, "paused"))
                    throw new Exception("Menu did not pause narration.");
                var root = Field<Transform>(menu, "root");
                var head = Camera.main.transform;
                Click(menu, head, root.TransformPoint(new Vector3(-.98f, -.49f, 0)));
                Click(menu, head, root.TransformPoint(new Vector3(-.91f, -.39f, 0)));
                if (menu.IsOpen || Field<bool>(director, "officeOpened"))
                    throw new Exception("Restart did not close the menu and reset narration.");
                SessionState.SetInt(Stage, 3);
                return;
            }
            if (stage == 3 && director.ActiveCue.StartsWith("intro_1_"))
            {
                Debug.Log("[DesktopSmokeTest] PASS: menu, opening, door 427, pause and restart.");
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
