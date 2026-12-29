using System;
using System.IO;
using System.Linq;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class StoryVisualAudit
{
    public static void Run()
    {
        string directory = "Builds/Previews/StoryAudit";
        Directory.CreateDirectory(directory);
        for (int number = 2; number <= 3; number++)
        {
            EditorSceneManager.OpenScene(number == 2 ? StanleyMapImporter.Map2Scene : StanleyMapImporter.Map3Scene);
            var map = GameObject.Find("Map " + number + " local geometry");
            var player = UnityEngine.Object.FindFirstObjectByType<OfficeBootstrap>();
            if (map == null || player == null) throw new Exception("Missing story scene objects.");
            var settings = new SerializedObject(player);
            Vector3 spawn = settings.FindProperty("spawnPosition").vector3Value;
            float yaw = settings.FindProperty("spawnYaw").floatValue;
            map.GetComponent<ImportedLightmaps>()?.SendMessage("Awake");
            map.GetComponent<MapAreaVisibility>()?.UpdateVisible(spawn, null);
            var logic = new MapLogicRuntime(map.transform, MapLogicData.Load(number), null, null);
            logic.Begin(false, number == 3);
            logic.Tick(spawn + Vector3.up * 1.65f, .01f);
            var go = new GameObject("Story preview camera");
            var camera = go.AddComponent<Camera>();
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            Material sky = number == 3 ? FreedomSky.Create() : null;
            Material oldSky = RenderSettings.skybox;
            if (sky != null) { RenderSettings.skybox = sky; camera.clearFlags = CameraClearFlags.Skybox; }
            camera.backgroundColor = new Color(.12f, .18f, .22f);
            camera.cullingMask &= ~((1 << MenuBackdrop.Layer) | (1 << MenuBackdrop.OverlayLayer));
            var target = new RenderTexture(1280, 720, 24);
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                for (int turn = 0; turn < 4; turn++)
                {
                    camera.transform.SetPositionAndRotation(spawn + Vector3.up * 1.65f, Quaternion.Euler(0, yaw + turn * 90, 0));
                    if (turn == 0)
                    {
                        var ray = new Ray(camera.transform.position, camera.transform.forward);
                        foreach (var hit in Physics.RaycastAll(ray, 10, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance).Take(8))
                            Debug.Log("[StoryVisualAudit] Ray " + number + " " + hit.collider.name + " " + hit.distance);
                        foreach (var renderer in map.GetComponentsInChildren<Renderer>(true)
                            .Where(r => r.enabled && r.gameObject.activeInHierarchy && r.bounds.Contains(ray.origin)).Take(20))
                            Debug.Log("[StoryVisualAudit] Contains " + number + " " + renderer.name + " " + renderer.sharedMaterial?.name + " " + renderer.bounds);
                        foreach (var item in map.GetComponentsInChildren<Renderer>(true)
                            .Where(r => r.enabled && r.gameObject.activeInHierarchy)
                            .Select(r => new { r, distance = r.bounds.IntersectRay(ray, out float d) ? d : float.MaxValue })
                            .Where(x => x.distance < 100).OrderBy(x => x.distance).Take(18))
                            Debug.Log("[StoryVisualAudit] Bounds " + number + " " + item.distance + " " + item.r.name + " " +
                                string.Join(",", item.r.sharedMaterials.Select(m => m != null ? m.name : "")));
                    }
                    camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
                    File.WriteAllBytes(directory + "/map" + number + "-spawn-" + turn + ".png", image.EncodeToPNG());
                }
                if (number == 2)
                {
                    var train = map.GetComponentsInChildren<ImportedTrackTrain>(true).First(t => t.name == "freedomelevator");
                    Vector3 offset = spawn - train.transform.position;
                    var blocker = train.GetComponentsInChildren<Transform>(true).First(t => t.name == "Door Blocker");
                    int steps = 0;
                    for (; steps < 1000 && !train.GateIsOpen; steps++)
                    {
                        logic.Tick(Vector3.one * 10000, .1f);
                        train.Advance(.1f);
                    }
                    if (!train.GateIsOpen) throw new Exception("Elevator exit never opened.");
                    Vector3 eye = train.transform.position + offset + Vector3.up * 1.65f;
                    map.GetComponent<MapAreaVisibility>()?.UpdateVisible(eye, null);
                    Vector3 direction = Vector3.ProjectOnPlane(blocker.position - eye, Vector3.up).normalized;
                    camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(direction, Vector3.up));
                    camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
                    image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
                    File.WriteAllBytes(directory + "/map2-elevator-exit.png", image.EncodeToPNG());
                    Debug.Log("[StoryVisualAudit] Elevator exit at " + eye + " after " + steps * .1f + " seconds");
                }
                Debug.Log("[StoryVisualAudit] Captured map " + number + " at " + spawn + " yaw " + yaw);
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(image);
                target.Release(); UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(go);
                logic.Dispose();
                if (sky != null) { RenderSettings.skybox = oldSky; UnityEngine.Object.DestroyImmediate(sky); }
            }
        }
    }
}
