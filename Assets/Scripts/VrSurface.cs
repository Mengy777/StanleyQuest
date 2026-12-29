using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OfficeQuest
{
    public static class VrSurface
    {
        private static Mesh quad;
        private static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();

        public static Color ColorOf(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out Color color);
            return color;
        }

        public static Material MaterialFor(string hex, int layer = 0, bool world = false)
        {
            string key = hex + "/" + layer + "/" + world;
            if (materials.TryGetValue(key, out Material material) && material != null) return material;
            material = new Material(Resources.Load<Shader>(world ? "VrWorldPanel" : "VrPanel"));
            material.SetColor("_Color", ColorOf(hex));
            material.renderQueue = (world ? 3000 : 4000) + layer;
            material.hideFlags = HideFlags.HideAndDontSave;
            materials[key] = material;
            return material;
        }

        public static MeshRenderer Create(Transform parent, Vector3 position, float width, float height,
            string color, int layer = 0, bool world = false)
        {
            if (quad == null)
            {
                quad = new Mesh { name = "VR panel quad" };
                quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f),
                    new Vector3(.5f, .5f), new Vector3(-.5f, .5f) };
                quad.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
                quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                quad.RecalculateBounds();
            }
            var obj = new GameObject("VR panel");
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = new Vector3(width, height, 1);
            obj.AddComponent<MeshFilter>().sharedMesh = quad;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = MaterialFor(color, layer, world);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }
    }
}
