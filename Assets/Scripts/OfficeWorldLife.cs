using System.Collections.Generic;
using UnityEngine;

namespace OfficeQuest
{
    // Animate only authored screen overlays, leaving the original monitor meshes intact.
    public sealed class OfficeWorldLife
    {
        private readonly List<Renderer> screens = new List<Renderer>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private float nextUpdate;

        public OfficeWorldLife(GameObject map)
        {
            if (map == null) return;
            foreach (var r in map.GetComponentsInChildren<MeshRenderer>(true))
            {
                string n = r.name.ToLowerInvariant();
                if (n.Contains("computerflash") || n.Contains("monitor_screen")) screens.Add(r);
            }
        }

        public void Tick(float time)
        {
            if (time < nextUpdate) return;
            nextUpdate = time + .1f;
            for (int i = 0; i < screens.Count; i++)
            {
                var r = screens[i];
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                r.GetPropertyBlock(block);
                float pulse = .015f + .012f * Mathf.Sin(time * 1.7f + i * 2.1f);
                block.SetFloat("_Emission", pulse);
                r.SetPropertyBlock(block);
            }
        }
    }
}
