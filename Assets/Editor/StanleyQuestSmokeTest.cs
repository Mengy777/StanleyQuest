using System;
using System.Linq;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class StanleyQuestSmokeTest
{
    private const string Running = "StanleyQuest.Smoke.Running";
    private const string Started = "StanleyQuest.Smoke.Started";
    private const string Error = "StanleyQuest.Smoke.Error";

    public static void Run()
    {
        if (!Application.isBatchMode)
            throw new InvalidOperationException("Run this test in a separate batch-mode editor.");
        EditorSceneManager.OpenScene("Assets/Scenes/OfficeTest.unity");
        SessionState.SetString(Error, "");
        SessionState.SetString(Started, DateTime.UtcNow.Ticks.ToString());
        SessionState.SetBool(Running, true);
        Install();
        EditorApplication.EnterPlaymode();
    }

    [InitializeOnLoadMethod]
    private static void Install()
    {
        if (!SessionState.GetBool(Running, false)) return;
        Application.logMessageReceived -= Capture;
        Application.logMessageReceived += Capture;
        EditorApplication.update -= Check;
        EditorApplication.update += Check;
    }

    private static void Capture(string message, string stack, LogType type)
    {
        if (!EditorApplication.isPlaying || (stack != null && stack.Contains("UnityEditor.Search."))) return;
        if ((type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            && string.IsNullOrEmpty(SessionState.GetString(Error, "")))
            SessionState.SetString(Error, message);
    }

    private static void Check()
    {
        long started = long.Parse(SessionState.GetString(Started, "0"));
        if (TimeSpan.FromTicks(DateTime.UtcNow.Ticks - started).TotalSeconds > 120)
        {
            Finish(false, "Timed out: " + SessionState.GetString(Error, ""));
            return;
        }
        if (!EditorApplication.isPlaying || Time.frameCount < 10) return;
        string error = SessionState.GetString(Error, "");
        var doors = Object.FindObjectsByType<SwingDoor>(FindObjectsSortMode.None);
        var actions = Object.FindObjectsByType<OfficeAction>(FindObjectsSortMode.None);
        bool ready = string.IsNullOrEmpty(error)
            && Object.FindObjectsByType<OfficeBootstrap>(FindObjectsSortMode.None).Length == 1
            && Camera.main != null
            && doors.Length == 2
            && actions.Length == 2;
        if (ready)
        {
            var action = actions[0];
            var door = action.GetComponent<SwingDoor>();
            action.InvokeAction();
            ready = door != null && door.IsOpen;
            action.InvokeAction();
            ready &= door != null && !door.IsOpen;
        }
        Finish(ready, string.IsNullOrEmpty(error) ? "Scene and door interaction checked." : error);
    }

    private static void Finish(bool success, string message)
    {
        SessionState.SetBool(Running, false);
        EditorApplication.update -= Check;
        Application.logMessageReceived -= Capture;
        Debug.Log("[StanleyQuestSmoke] " + (success ? "PASS " : "FAIL ") + message);
        EditorApplication.Exit(success ? 0 : 1);
    }
}
