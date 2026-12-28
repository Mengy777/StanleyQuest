using System;
using System.IO;
using System.Linq;
using System.Reflection;
using OfficeQuest;
using UnityEngine;

public static class MapVisualAudit
{
    private static T[] Field<T>(OfficePortals portals, string name) =>
        (T[])typeof(OfficePortals).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(portals);

    public static void Capture(OfficePortals portals, MapAreaVisibility areas)
    {
        var ends = Field<Transform>(portals, "ends");
        var centers = Field<Vector3>(portals, "centers");
        var targets = Field<int>(portals, "targets");
        int source = Array.FindIndex(ends, t => t != null && t.name == "officeCentrance_EasyPortal");
        if (source < 0 || targets[source] < 0) throw new Exception("Main corridor portal is missing.");
        int destination = targets[source];
        var view = Camera.main;
        var head = view.transform;
        Vector3 oldPosition = head.localPosition;
        Quaternion oldRotation = head.localRotation;
        var rt = new RenderTexture(1280, 720, 24);
        var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        var oldTarget = view.targetTexture;
        string dir = "Builds/Previews/MapAudit";
        Directory.CreateDirectory(dir);
        try
        {
            void Shot(string name, Vector3 pos, Vector3 direction)
            {
                head.SetPositionAndRotation(pos, Quaternion.LookRotation(direction, Vector3.up));
                areas?.UpdateVisible(pos, portals);
                Physics.SyncTransforms();
                portals.Render();
                view.targetTexture = rt; view.Render(); RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); image.Apply();
                File.WriteAllBytes(dir + "/" + name + ".png", image.EncodeToPNG());
            }
            Vector3 a = ends[source].TransformPoint(centers[source]);
            Vector3 b = ends[destination].TransformPoint(centers[destination]);
            Vector3 af = Vector3.ProjectOnPlane(ends[source].forward, Vector3.up).normalized;
            Vector3 bf = Vector3.ProjectOnPlane(ends[destination].forward, Vector3.up).normalized;
            a.y = ends[source].position.y + 1.65f; b.y = ends[destination].position.y + 1.65f;
            void CheckPortalImage()
            {
                var texture = Field<RenderTexture>(portals, "textures")[source];
                if (texture == null || !texture.IsCreated())
                    throw new Exception("The corridor portal did not render.");
                var pixel = new Texture2D(1, 1, TextureFormat.RGB24, false);
                var active = RenderTexture.active;
                try
                {
                    RenderTexture.active = texture;
                    pixel.ReadPixels(new Rect(texture.width / 2, texture.height / 2, 1, 1), 0, 0);
                    pixel.Apply();
                    if (pixel.GetPixel(0, 0).maxColorComponent < .02f)
                        throw new Exception("The corridor portal rendered black.");
                }
                finally { RenderTexture.active = active; UnityEngine.Object.Destroy(pixel); }
            }
            Shot("01-far", a + af * 12, -af);
            CheckPortalImage();
            Shot("02-near", a + af * 3, -af);
            CheckPortalImage();
            Shot("03-hall", b + bf * 2, bf);
            Shot("04-fork", b + bf * 6, bf);
            Vector3 side = Vector3.Cross(Vector3.up, bf);
            Shot("05-left-floor", b + bf * 4 - side * .15f - Vector3.up * .45f,
                (-side - Vector3.up * .9f + bf * .4f).normalized);
            Shot("06-right-floor", b + bf * 4 + side * .15f - Vector3.up * .45f,
                (side - Vector3.up * .9f + bf * .4f).normalized);
            Shot("07-entry-floor", a + af * 3 + Vector3.up * -.45f,
                (Vector3.Cross(Vector3.up, af) - Vector3.up + af * .35f).normalized);
            var lines = new System.Collections.Generic.List<string>();
            Vector3 right = Vector3.Cross(Vector3.up, bf);
            for (int z = 1; z <= 9; z++) for (int x = -3; x <= 3; x++)
            {
                Vector3 p = b + bf * z + right * (x * .3f);
                var hits = Physics.RaycastAll(p + Vector3.up * 2, Vector3.down, 5, ~0, QueryTriggerInteraction.Ignore)
                    .Where(h => h.normal.y > .5f).OrderByDescending(h => h.point.y).Take(4);
                lines.Add(z + "," + x + " " + string.Join(" | ", hits.Select(h => h.collider.name + " y=" + h.point.y.ToString("F3"))));
            }
            File.WriteAllLines(dir + "/floor.txt", lines);
        }
        finally
        {
            head.localPosition = oldPosition; head.localRotation = oldRotation;
            view.targetTexture = oldTarget; RenderTexture.active = previous;
            areas?.UpdateVisible(head.position, portals);
            rt.Release(); UnityEngine.Object.Destroy(rt); UnityEngine.Object.Destroy(image);
        }
    }
}
