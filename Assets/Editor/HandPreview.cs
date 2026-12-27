using System.IO;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class HandPreview
{
    [MenuItem("StanleyQuest/Preview controller hands")]
    public static void Render()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var cameraObject = new GameObject("Hand preview camera");
        var camera = cameraObject.AddComponent<Camera>();
        camera.enabled = false;
        camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.12f, .17f, .22f);
        camera.nearClipPlane = .03f;
        RenderSettings.ambientLight = new Color(.55f, .55f, .55f);
        var light = new GameObject("Preview light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.1f;
        light.transform.rotation = Quaternion.Euler(35, -40, 0);
        var left = new GameObject("Left grip");
        var right = new GameObject("Right grip");
        left.transform.SetPositionAndRotation(new Vector3(-.20f, -.16f, .49f), Quaternion.Euler(20, -12, 0));
        right.transform.SetPositionAndRotation(new Vector3(.20f, -.16f, .49f), Quaternion.Euler(20, 12, 0));
        left.AddComponent<HandVisual>().Initialize(true);
        right.AddComponent<HandVisual>().Initialize(false);
        var target = new RenderTexture(1024, 576, 24);
        camera.targetTexture = target;
        string folder = Path.GetFullPath("Builds/Previews");
        Directory.CreateDirectory(folder);
        camera.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Save(camera, target, Path.Combine(folder, "HandsFirstPerson.png"));
        left.SetActive(false);
        foreach (float angle in new[] { 0f, 90f, 180f })
        {
            Vector3 center = right.transform.TransformPoint(new Vector3(.025f, 0, 0));
            Vector3 direction = Quaternion.Euler(12, angle, 0) * Vector3.forward;
            camera.transform.SetPositionAndRotation(center - direction * .55f,
                Quaternion.LookRotation(direction, Vector3.up));
            Save(camera, target, Path.Combine(folder, "HandsAngle-" + angle + ".png"));
        }
        var hand = right.GetComponentInChildren<SkinnedMeshRenderer>();
        hand.SetBlendShapeWeight(0, 100);
        hand.SetBlendShapeWeight(1, 100);
        Vector3 gripCenter = right.transform.TransformPoint(new Vector3(.02f, 0, .02f));
        Vector3 side = right.transform.TransformDirection(Vector3.left);
        camera.transform.SetPositionAndRotation(gripCenter - side * .45f,
            Quaternion.LookRotation(side, right.transform.up));
        Save(camera, target, Path.Combine(folder, "HandsClosed.png"));
        camera.targetTexture = null;
        target.Release();
        Object.DestroyImmediate(target);
        Debug.Log("[HandPreview] Saved previews to " + folder);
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
