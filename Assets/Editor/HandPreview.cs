using System.IO;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class HandPreview
{
    [MenuItem("StanleyQuest/Preview articulated arms")]
    public static void RenderArms()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        RenderSettings.ambientLight = new Color(.55f, .55f, .55f);
        var light = new GameObject("Preview light").AddComponent<Light>();
        light.type = LightType.Directional; light.intensity = 1.1f;
        light.transform.rotation = Quaternion.Euler(35, -40, 0);
        var rig = new GameObject("Rig").transform;
        var head = new GameObject("Head").transform;
        head.SetParent(rig, false); head.localPosition = new Vector3(0, 1.65f, 0);
        var left = new GameObject("Left grip").transform;
        var right = new GameObject("Right grip").transform;
        left.SetParent(rig, false); right.SetParent(rig, false);
        var lv = left.gameObject.AddComponent<HandVisual>(); lv.Initialize(true); lv.SetWristFrame(true);
        var rv = right.gameObject.AddComponent<HandVisual>(); rv.Initialize(false); rv.SetWristFrame(false);
        var body = new PlayerBodyVisual(rig);
        var camera = new GameObject("Preview camera").AddComponent<Camera>();
        camera.enabled = false; camera.stereoTargetEye = StereoTargetEyeMask.None;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.12f, .17f, .22f);
        camera.nearClipPlane = .025f; camera.fieldOfView = 90;
        var target = new RenderTexture(1024, 576, 24); camera.targetTexture = target;
        string folder = Path.GetFullPath("Builds/Previews"); Directory.CreateDirectory(folder);
        var poses = new[] {
            new Vector3(.22f, -.22f, .42f), new Vector3(.30f, -.04f, .67f),
            new Vector3(.20f, .20f, .35f), new Vector3(-.12f, -.18f, .36f)
        };
        for (int p = 0; p < poses.Length; p++)
        {
            Vector3 v = poses[p];
            Pose rw = HandAnatomy.WristPose(new Pose(head.position + v, Quaternion.Euler(20, 12, 0)), default, false);
            Pose lw = HandAnatomy.WristPose(new Pose(head.position + new Vector3(-v.x, v.y, v.z),
                Quaternion.Euler(20, -12, 0)), default, true);
            right.SetPositionAndRotation(rw.position, rw.rotation);
            left.SetPositionAndRotation(lw.position, lw.rotation);
            body.Prepare(head, left, right, 1f / 72, 1f);
            body.Tick(head, left, right, 1f / 72);
            camera.transform.SetPositionAndRotation(head.position, head.rotation);
            Save(camera, target, Path.Combine(folder, "ArmsPose-" + p + ".png"));
            if (p == 1)
            {
                camera.transform.position = new Vector3(1.6f, 1.5f, 1.1f);
                camera.transform.rotation = Quaternion.LookRotation(new Vector3(0, 1.3f, .2f) - camera.transform.position);
                Save(camera, target, Path.Combine(folder, "ArmsSide.png"));
            }
        }
        body.Dispose();
        camera.targetTexture = null; target.Release(); Object.DestroyImmediate(target);
        Debug.Log("[HandPreview] Articulated arm previews saved to " + folder);
    }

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
        var l = left.AddComponent<HandVisual>(); l.Initialize(true); l.SetWristFrame(true);
        var r = right.AddComponent<HandVisual>(); r.Initialize(false); r.SetWristFrame(false);
        Pose lw = HandAnatomy.WristPose(new Pose(left.transform.position, left.transform.rotation), default, true);
        Pose rw = HandAnatomy.WristPose(new Pose(right.transform.position, right.transform.rotation), default, false);
        left.transform.SetPositionAndRotation(lw.position, lw.rotation);
        right.transform.SetPositionAndRotation(rw.position, rw.rotation);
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
