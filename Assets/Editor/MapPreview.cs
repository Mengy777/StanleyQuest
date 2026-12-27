using System.IO;
using System.Reflection;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class MapPreview
{
    [MenuItem("StanleyQuest/Preview map lighting")]
    public static void Render()
    {
        EditorSceneManager.OpenScene(StanleyMapImporter.ScenePath);
        foreach (var maps in Object.FindObjectsByType<ImportedLightmaps>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            typeof(ImportedLightmaps).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(maps, null);
        string folder = Path.GetFullPath("Builds/Previews");
        Directory.CreateDirectory(folder);
        var cameraObject = new GameObject("Map preview camera");
        var camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false;
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.cullingMask = ~((1 << MenuBackdrop.Layer) | (1 << MenuBackdrop.OverlayLayer));
        camera.nearClipPlane = .08f;
        camera.farClipPlane = 60;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.12f, .18f, .22f);
        camera.transform.position = new Vector3(-17.36f, 0, -22.56f) * 2f + Vector3.up * 1.65f;
        var target = new RenderTexture(1024, 576, 24);
        camera.targetTexture = target;
        foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
        {
            camera.transform.rotation = Quaternion.Euler(0, yaw, 0);
            Save(camera, target, Path.Combine(folder, "MapSpawn-" + yaw + ".png"));
        }
        var monitor = System.Array.Find(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None),
            t => t.name == "prop_static : computer_monitor01" && Vector3.Distance(t.position, camera.transform.position) < 3f);
        if (monitor != null)
        {
            camera.transform.position = monitor.position + Vector3.left * 1.1f + Vector3.up * .06f;
            camera.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Save(camera, target, Path.Combine(folder, "MapComputer.png"));
        }
        LightmapSettings.lightmaps = System.Array.Empty<LightmapData>();
        foreach (var renderer in Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None)) renderer.lightmapIndex = -1;
        var fill = GameObject.Find("VR fill light");
        if (fill != null) fill.GetComponent<Light>().intensity = 1f;
        camera.transform.rotation = Quaternion.identity;
        Save(camera, target, Path.Combine(folder, "MapSpawn-unbaked.png"));
        camera.targetTexture = null;
        target.Release();
        Object.DestroyImmediate(target);
        Object.DestroyImmediate(cameraObject);
        Debug.Log("[MapPreview] Saved to " + folder);
    }


    private static void Save(Camera camera, RenderTexture target, string path)
    {
        var previous = RenderTexture.active;
        camera.Render();
        RenderTexture.active = target;
        var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
        image.Apply();
        File.WriteAllBytes(path, image.EncodeToPNG());
        Object.DestroyImmediate(image);
        RenderTexture.active = previous;
    }
}
