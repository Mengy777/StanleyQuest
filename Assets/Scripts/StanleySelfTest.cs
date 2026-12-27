#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace OfficeQuest
{
    // Opt in by placing run-stanley-self-test in persistentDataPath.
    public static class StanleySelfTest
    {
        private static string DirectoryPath => Application.persistentDataPath;
        private static string Flag => Path.Combine(DirectoryPath, "run-stanley-self-test");
        public static bool Requested() => File.Exists(Flag);

        public static IEnumerator Run(Camera source, Transform head, VrMainMenu menu, GameObject map, Action finished)
        {
            var report = new StringBuilder();
            GameObject cameraObject = null;
            RenderTexture target = null;
            try
            {
                File.Delete(Flag);
                yield return new WaitForSecondsRealtime(1f);
                cameraObject = new GameObject("Stanley self-test camera");
                var camera = cameraObject.AddComponent<Camera>();
                camera.CopyFrom(source);
                camera.enabled = false;
                camera.stereoTargetEye = StereoTargetEyeMask.None;
                camera.useOcclusionCulling = false;
                camera.allowHDR = false;
                target = new RenderTexture(768, 432, 24);
                target.Create();
                camera.targetTexture = target;

                menu.Open(head);
                yield return null;
                yield return null;
                report.AppendLine("Menu open: " + menu.IsOpen);
                report.AppendLine("Map hidden in menu: " + (map != null && !map.activeInHierarchy));
                camera.transform.SetPositionAndRotation(head.position, head.rotation);
                Capture(camera, target, "menu", report);

                menu.Close();
                yield return null;
                report.AppendLine("Map visible after close: " + (map != null && map.activeInHierarchy));
                Vector3 position = new Vector3(-17.36f, 0, -22.56f) * 2f + Vector3.up * 1.65f;
                foreach (int yaw in new[] { 0, 90, 180, 270 })
                {
                    camera.transform.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
                    Capture(camera, target, "map-" + yaw, report);
                }
                if (map != null)
                {
                    Transform monitor = null;
                    foreach (var item in map.GetComponentsInChildren<Transform>())
                        if (item.name == "prop_static : computer_monitor01" && Vector3.Distance(item.position, position) < 3f)
                        { monitor = item; break; }
                    if (monitor != null)
                    {
                        camera.transform.SetPositionAndRotation(monitor.position + Vector3.left * 1.1f + Vector3.up * .06f,
                            Quaternion.LookRotation(Vector3.right, Vector3.up));
                        Capture(camera, target, "computer", report);
                    }
                }

                ImportedHingedDoor closest = null;
                float distance = float.PositiveInfinity;
                foreach (var door in UnityEngine.Object.FindObjectsByType<ImportedHingedDoor>(FindObjectsSortMode.None))
                {
                    float d = (door.transform.position - position).sqrMagnitude;
                    if (d < distance) { distance = d; closest = door; }
                }
                if (closest != null)
                {
                    var action = closest.GetComponent<OfficeAction>();
                    Quaternion closed = closest.transform.localRotation;
                    action.InvokeAction();
                    yield return new WaitForSecondsRealtime(.5f);
                    report.AppendLine("Door moves: " + (Quaternion.Angle(closed, closest.transform.localRotation) > 10f));
                    action.InvokeAction();
                    yield return new WaitForSecondsRealtime(.5f);
                }
                else report.AppendLine("Door moves: no door found");
                menu.Open(head);
                report.AppendLine("Self-test completed");
            }
            finally
            {
                if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); }
                if (cameraObject != null) UnityEngine.Object.Destroy(cameraObject);
                try { File.WriteAllText(Path.Combine(DirectoryPath, "self-test.txt"), report.ToString()); }
                catch (Exception e) { Debug.LogError("[StanleySelfTest] " + e.Message); }
                Debug.Log("[StanleySelfTest] " + report);
                finished();
            }
        }

        private static void Capture(Camera camera, RenderTexture target, string name, StringBuilder report)
        {
            var previous = RenderTexture.active;
            camera.Render();
            RenderTexture.active = target;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            var pixels = image.GetPixels32();
            float total = 0;
            for (int i = 0; i < pixels.Length; i += 32)
                total += .2126f * pixels[i].r + .7152f * pixels[i].g + .0722f * pixels[i].b;
            float mean = total / ((pixels.Length + 31) / 32);
            report.AppendLine(name + " mean luminance: " + mean.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
            File.WriteAllBytes(Path.Combine(DirectoryPath, "test-" + name + ".png"), image.EncodeToPNG());
            UnityEngine.Object.Destroy(image);
            RenderTexture.active = previous;
        }
    }
}
#endif
