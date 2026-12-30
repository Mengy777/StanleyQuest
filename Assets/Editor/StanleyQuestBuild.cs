using System;
using System.IO;
using System.Linq;
using OfficeQuest;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class StanleyQuestBuild
{
    private const string ScenePath = "Assets/Scenes/OfficeTest.unity";

    [MenuItem("StanleyQuest/Configure Android tools")]
    public static void ConfigureAndroidTools()
    {
        string tools = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines", "AndroidPlayer");
        AndroidExternalToolsSettings.sdkRootPath = Path.Combine(tools, "SDK");
        AndroidExternalToolsSettings.ndkRootPath = Path.Combine(tools, "NDK");
        AndroidExternalToolsSettings.jdkRootPath = Path.Combine(tools, "OpenJDK");
        AndroidExternalToolsSettings.gradlePath = string.Empty;
        string gradleHome = Environment.GetEnvironmentVariable("GRADLE_USER_HOME");
        if (string.IsNullOrWhiteSpace(gradleHome))
            gradleHome = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Library", "GradleUserHome"));
        Directory.CreateDirectory(gradleHome);
        EditorPrefs.SetString("AndroidGradleUserHomePath", gradleHome);
        Debug.Log("[StanleyQuestBuild] Android tools configured under " + tools);
    }

    [MenuItem("StanleyQuest/Prepare test scene")]
    public static void PrepareScene()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
            AssetDatabase.CreateFolder("Assets", "Scenes");

        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
        {
            bool useSingle = string.IsNullOrEmpty(SceneManager.GetActiveScene().path);
            if (useSingle && !Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                throw new OperationCanceledException("Scene preparation canceled.");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, useSingle ? NewSceneMode.Single : NewSceneMode.Additive);
            var root = new GameObject("Office test runtime");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.AddComponent<OfficeBootstrap>();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new Exception("Could not save the test scene.");
            if (!useSingle) EditorSceneManager.CloseScene(scene, true);
        }

        var scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(s => s.path == ScenePath))
        {
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[StanleyQuestBuild] Test scene ready.");
    }

    [MenuItem("StanleyQuest/Build StanleyQuest Android APK")]
    public static void BuildStanleyQuestAndroid()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(StanleyMapImporter.ScenePath) == null)
            throw new FileNotFoundException("Import local Map 1 first.");
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(StanleyMapImporter.Map2Scene) == null ||
            AssetDatabase.LoadAssetAtPath<SceneAsset>(StanleyMapImporter.Map3Scene) == null ||
            AssetDatabase.LoadAssetAtPath<SceneAsset>(StanleyMapImporter.Map4Scene) == null ||
            AssetDatabase.LoadAssetAtPath<SceneAsset>(StanleyMapImporter.Map5Scene) == null)
            throw new FileNotFoundException("Import local Map 2 and the Freedom ending first.");
        BuildScene(StanleyMapImporter.ScenePath, "com.stanleyquest.prototype", "StanleyQuest", "StanleyQuest.apk");
    }

    private static void BuildScene(string scenePath, string identifier, string product, string filename)
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new Exception("Switch the active build target to Android first.");
        ConfigureAndroidTools();
        string previousIdentifier = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
        string previousProduct = PlayerSettings.productName;
        string previousIl2CppArgs = PlayerSettings.GetAdditionalIl2CppArgs();
        bool previousCustomKeystore = PlayerSettings.Android.useCustomKeystore;
        string previousKeystore = PlayerSettings.Android.keystoreName;
        string previousKeystorePass = PlayerSettings.Android.keystorePass;
        string previousAlias = PlayerSettings.Android.keyaliasName;
        string previousAliasPass = PlayerSettings.Android.keyaliasPass;
        try
        {
        string localKey = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Signing", "debug.keystore"));
        if (File.Exists(localKey))
        {
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = localKey;
            PlayerSettings.Android.keystorePass = "android";
            PlayerSettings.Android.keyaliasName = "androiddebugkey";
            PlayerSettings.Android.keyaliasPass = "android";
        }
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, identifier);
        PlayerSettings.productName = product;
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        // Android NDK LLD can hang with multithreaded linking on Windows.
        if (Application.platform == RuntimePlatform.WindowsEditor &&
            (string.IsNullOrEmpty(previousIl2CppArgs) || !previousIl2CppArgs.Contains("--linker-flags")))
        {
            PlayerSettings.SetAdditionalIl2CppArgs(((previousIl2CppArgs ?? "") +
                " --linker-flags=\"-Wl,--threads=1\"").Trim());
        }
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Android"));
        Directory.CreateDirectory(directory);
        string apk = Path.Combine(directory, filename);
        string staging = Path.Combine(directory, Path.GetFileNameWithoutExtension(filename) + ".building.apk");
        EditorUserBuildSettings.buildAppBundle = false;
        var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = scenePath == StanleyMapImporter.ScenePath
                ? new[] { scenePath, StanleyMapImporter.Map2Scene, StanleyMapImporter.Map3Scene,
                    StanleyMapImporter.Map4Scene, StanleyMapImporter.Map5Scene }
                : new[] { scenePath },
            locationPathName = staging,
            target = BuildTarget.Android,
            options = BuildOptions.Development
        });
        if (report.summary.result != BuildResult.Succeeded)
            throw new Exception("Android build failed: " + report.summary.result + ", errors " + report.summary.totalErrors);
        if (!File.Exists(staging) || new FileInfo(staging).Length < 1024 * 1024)
            throw new IOException("The new APK is missing or unexpectedly small: " + staging);
        string previous = apk + ".previous";
        if (File.Exists(apk))
        {
            if (File.Exists(previous)) File.Delete(previous);
            File.Move(apk, previous);
        }
        try { File.Move(staging, apk); }
        catch
        {
            if (!File.Exists(apk) && File.Exists(previous)) File.Move(previous, apk);
            throw;
        }
        Debug.Log("[StanleyQuestBuild] APK ready at " + apk);
        }
        finally
        {
            PlayerSettings.SetAdditionalIl2CppArgs(previousIl2CppArgs ?? "");
            PlayerSettings.Android.useCustomKeystore = previousCustomKeystore;
            PlayerSettings.Android.keystoreName = previousKeystore;
            PlayerSettings.Android.keystorePass = previousKeystorePass;
            PlayerSettings.Android.keyaliasName = previousAlias;
            PlayerSettings.Android.keyaliasPass = previousAliasPass;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, previousIdentifier);
            PlayerSettings.productName = previousProduct;
            AssetDatabase.SaveAssets();
        }
    }
}

// Existing local scenes may still contain the old, disabled PC office.
// It is no longer used by the standalone monitor menu.
public sealed class StripLegacyMenuScene : IProcessSceneWithReport
{
    public int callbackOrder => 0;
    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null || !scene.IsValid()) return;
        foreach (var root in scene.GetRootGameObjects())
            if (root.GetComponent<OfficeQuest.MenuBackdrop>() != null)
                UnityEngine.Object.DestroyImmediate(root);
    }
}
