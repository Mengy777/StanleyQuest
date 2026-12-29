using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OfficeQuest
{
    // Source decals are coplanar with the floor and carry transparency in
    // their texture. The source material's opaque mode loses that information.
    public sealed class MapSurfaceRepair : IDisposable
    {
        private readonly Dictionary<Material, Material> decals = new Dictionary<Material, Material>();

        public MapSurfaceRepair(GameObject map)
        {
            if (map == null) return;
            foreach (var renderer in map.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.gameObject.name != "info_overlay") continue;
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    var source = materials[i];
                    if (source == null || !source.HasProperty("_OffsetUnits") || source.mainTexture == null) continue;
                    if (!decals.TryGetValue(source, out var decal))
                    {
                        decal = new Material(source) { name = source.name + " decal" };
                        int order = Order(source.name);
                        decal.SetFloat("_Mode", 2);
                        decal.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                        decal.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                        decal.SetInt("_ZWrite", 0);
                        decal.SetFloat("_OffsetFactor", -1);
                        decal.SetFloat("_OffsetUnits", -2 - order);
                        decal.renderQueue = (int)RenderQueue.AlphaTest + 1 + order;
                        decals.Add(source, decal);
                    }
                    materials[i] = decal; changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }

        private static int Order(string name)
        {
            int at = name.LastIndexOf("_order", StringComparison.OrdinalIgnoreCase);
            if (at < 0 || !int.TryParse(name.Substring(at + 6), out int n)) return 0;
            return Mathf.Clamp(n, 0, 8);
        }

        public void Dispose()
        {
            foreach (var material in decals.Values)
                if (material != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(material);
                    else UnityEngine.Object.DestroyImmediate(material);
                }
            decals.Clear();
        }
    }
}
