using System;
using UnityEngine;

namespace OfficeQuest
{
    // Keep distant map sections inactive, including their colliders. Portal
    // destinations are activated before the player can see or enter them.
    public sealed class MapAreaVisibility : MonoBehaviour
    {
        [Serializable] private struct Area
        {
            public Transform root;
            public Bounds bounds;
        }

        [SerializeField] private Area[] areas = Array.Empty<Area>();
        [SerializeField] private float enterDistance = 22f, leaveDistance = 28f;
        public int AreaCount => areas.Length;
        public void SetLongSightlines() { enterDistance = 150f; leaveDistance = 165f; }

        public void Configure(Transform[] roots, bool longSightlines = false, float enter = 22f, float leave = 28f)
        {
            enterDistance = Mathf.Max(1, enter);
            leaveDistance = Mathf.Max(enterDistance, leave);
            if (longSightlines) SetLongSightlines();
            var result = new Area[roots.Length];
            for (int i = 0; i < roots.Length; i++)
            {
                var renderers = roots[i].GetComponentsInChildren<Renderer>(true);
                bool found = false;
                var bounds = new Bounds(roots[i].position, Vector3.zero);
                foreach (var renderer in renderers)
                {
                    if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                    if (!found) { bounds = renderer.bounds; found = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
                // Trigger-only sections still need a small activation region.
                if (!found) bounds = new Bounds(roots[i].position, Vector3.one * 4f);
                result[i] = new Area { root = roots[i], bounds = bounds };
            }
            areas = result;
        }

        public void UpdateVisible(Vector3 position, OfficePortals portals)
        {
            foreach (var area in areas)
            {
                if (area.root == null) continue;
                float distance = area.root.gameObject.activeSelf ? leaveDistance : enterDistance;
                bool needed = area.bounds.SqrDistance(position) <= distance * distance ||
                    (portals != null && portals.IsDestinationNear(area.root, position, distance));
                if (area.root.gameObject.activeSelf != needed) area.root.gameObject.SetActive(needed);
            }
        }
    }
}
