using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace OfficeQuest
{
    // Portal destinations are taken from the local map. Unavailable destinations
    // are blocked so the player cannot walk into an unimported space.
    public sealed class OfficePortals : IDisposable
    {
        private const int PortalLayer = 10;
        private static readonly Quaternion Flip = Quaternion.Euler(0, 180, 0);
        private static readonly string[] MainNames = {
            "officeCentrance_EasyPortal", "officeCexit_EasyPortal",
            "rightdoor1_EasyPortal", "rightdoor2_EasyPortal",
            "lounge2entrance_EasyPortal", "lounge2exit_EasyPortal"
        };
        private readonly Transform[] ends;
        private readonly int[] targets;
        private readonly int[] nodes;
        private readonly Vector3[] centers, sizes;
        private readonly Renderer[] screens;
        private readonly RenderTexture[] textures;
        private readonly RenderTexture[] rightTextures;
        private readonly Material[] materials;
        private readonly GameObject[] surfaces;
        private readonly GameObject[] boundaries;
        private readonly Material boundaryMaterial;
        private readonly bool[] enabled;
        private readonly Camera viewer;
        private Camera camera;
        private Vector3 lastHead;
        private bool tracking;
        private float cooldown;
        private readonly Plane[] frustum = new Plane[6];
        private readonly List<PortalView> views = new List<PortalView>();
        private struct PortalView
        {
            public int index;
            public Rect left, right;
            public float priority;
        }
        public bool Available => ends.Length >= 2 && ends[0] != null && ends[1] != null && targets[0] == 1;
        public bool HasRightPair => ends.Length >= 4 && targets[2] == 3 && targets[3] == 2;
        public bool HasLoungePair => ends.Length >= 6 && targets[4] == 5 && targets[5] == 4;

        public OfficePortals(Transform map, Camera viewer, MapLogicData data)
        {
            this.viewer = viewer;
            var specs = (data?.entities ?? Array.Empty<MapLogicData.Entity>())
                .Where(e => e.kind == "portal")
                .OrderBy(e => { int i = Array.IndexOf(MainNames, e.name); return i < 0 ? MainNames.Length + e.node : i; })
                .ToArray();
            int n = specs.Length;
            ends = new Transform[n]; targets = new int[n]; nodes = new int[n];
            centers = new Vector3[n]; sizes = new Vector3[n]; screens = new Renderer[n];
            textures = new RenderTexture[n]; rightTextures = new RenderTexture[n];
            materials = new Material[n]; surfaces = new GameObject[n];
            boundaries = new GameObject[n];
            enabled = new bool[n];
            var indices = new Dictionary<int, int>();
            for (int i = 0; i < n; i++)
            {
                nodes[i] = specs[i].node; indices[nodes[i]] = i;
                ends[i] = MapLogicData.Resolve(map, specs[i].path);
                enabled[i] = specs[i].enabled;
            }
            var shader = Resources.Load<Shader>("PortalScreen");
            if (shader != null) boundaryMaterial = new Material(shader) { mainTexture = Texture2D.blackTexture };
            for (int i = 0; i < n; i++)
            {
                targets[i] = indices.TryGetValue(specs[i].target, out int target) ? target : -1;
                if (ends[i] == null) { targets[i] = -1; continue; }
                Measure(i);
                var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                boundaries[i] = block; block.name = "Closed portal boundary";
                block.transform.SetParent(ends[i], false);
                block.transform.localPosition = centers[i];
                block.transform.localScale = new Vector3(sizes[i].x, sizes[i].y, .06f);
                if (boundaryMaterial != null) block.GetComponent<Renderer>().sharedMaterial = boundaryMaterial;
                block.SetActive(!enabled[i] || targets[i] < 0 || ends[targets[i]] == null);
                if (targets[i] < 0 || ends[targets[i]] == null)
                {
                    targets[i] = -1;
                    continue;
                }
                if (shader == null) continue;
                var original = ends[i].Find("Screen");
                if (original != null && original.TryGetComponent<Renderer>(out var r)) r.enabled = false;
                if (original != null && original.TryGetComponent<Collider>(out var c)) c.enabled = false;
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                surfaces[i] = quad; quad.name = "Portal view"; quad.layer = PortalLayer;
                quad.transform.SetParent(ends[i], false);
                quad.transform.localPosition = centers[i];
                // Unity's quad faces -Z. The portal is visible from its +Z side only.
                quad.transform.localRotation = Flip;
                quad.transform.localScale = new Vector3(sizes[i].x, sizes[i].y, 1);
                UnityEngine.Object.Destroy(quad.GetComponent<Collider>());
                screens[i] = quad.GetComponent<Renderer>();
                materials[i] = new Material(shader) { mainTexture = Texture2D.blackTexture };
                screens[i].sharedMaterial = materials[i];
                quad.SetActive(enabled[i]);
            }
            var go = new GameObject("Portal camera");
            camera = go.AddComponent<Camera>();
            camera.enabled = false;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
        }

        private void Measure(int i)
        {
            centers[i] = new Vector3(0, .56f, 0);
            sizes[i] = new Vector3(.56f, 1.12f, 0);
            var screen = ends[i].Find("Screen");
            if (screen == null || !screen.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) return;
            Bounds bounds = filter.sharedMesh.bounds;
            var local = new Bounds(ends[i].InverseTransformPoint(screen.TransformPoint(bounds.center)), Vector3.zero);
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                    for (int z = -1; z <= 1; z += 2)
                    {
                        Vector3 corner = bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z));
                        local.Encapsulate(ends[i].InverseTransformPoint(screen.TransformPoint(corner)));
                    }
            if (local.size.x > .1f && local.size.y > .1f && local.size.x < 20 && local.size.y < 20)
            { centers[i] = local.center; sizes[i] = local.size; }
        }

        public void SetEnabled(int node, bool value)
        {
            int i = Array.IndexOf(nodes, node);
            if (i < 0) return;
            enabled[i] = value;
            if (surfaces[i] != null && targets[i] >= 0) surfaces[i].SetActive(value);
            if (boundaries[i] != null) boundaries[i].SetActive(!value || targets[i] < 0);
        }

        public void ResetTracking() { tracking = false; cooldown = 0; }

        public bool IsDestinationNear(Transform area, Vector3 position, float distance)
        {
            // A destination must be ready while its portal is still visible down a hall.
            float preload = Mathf.Max(distance, viewer != null ? Mathf.Min(viewer.farClipPlane, 45f) : distance);
            float limit = preload * preload;
            for (int i = 0; i < ends.Length; i++)
                if (enabled[i] && ends[i] != null && targets[i] >= 0 && ends[targets[i]] != null &&
                    ends[targets[i]].IsChildOf(area) && (ends[i].position - position).sqrMagnitude < limit) return true;
            return false;
        }

        private bool Crossing(int i, Vector3 beforeWorld, Vector3 afterWorld, out Vector3 local)
        {
            local = Vector3.zero;
            if (!enabled[i] || targets[i] < 0 || ends[i] == null || ends[targets[i]] == null ||
                !ends[i].gameObject.activeInHierarchy || !ends[targets[i]].gameObject.activeInHierarchy) return false;
            Vector3 before = ends[i].InverseTransformPoint(beforeWorld) - centers[i];
            local = ends[i].InverseTransformPoint(afterWorld) - centers[i];
            if (before.z <= 0 || local.z > 0) return false;
            Vector3 hit = Vector3.Lerp(before, local, before.z / (before.z - local.z));
            return Mathf.Abs(hit.x) <= sizes[i].x * .5f && Mathf.Abs(hit.y) <= sizes[i].y * .5f;
        }

        public bool CanCross(Vector3 before, Vector3 after)
        {
            for (int i = 0; i < ends.Length; i++) if (Crossing(i, before, after, out _)) return true;
            return false;
        }

        public void Traverse(Transform rig, Transform head, CharacterController body, float dt)
        {
            cooldown = Mathf.Max(0, cooldown - dt);
            Vector3 current = head.position;
            if (tracking && cooldown <= 0)
            {
                for (int i = 0; i < ends.Length; i++)
                {
                    if (!Crossing(i, lastHead, current, out Vector3 local)) continue;
                    int j = targets[i];
                    Vector3 destination = ends[j].TransformPoint(centers[j] + Flip * local);
                    if (targets[j] < 0) destination += ends[j].forward * .3f;
                    Quaternion rotation = ends[j].rotation * Flip * Quaternion.Inverse(ends[i].rotation);
                    bool wasEnabled = body.enabled;
                    body.enabled = false;
                    rig.rotation = rotation * rig.rotation;
                    rig.position += destination - head.position;
                    body.enabled = wasEnabled;
                    current = head.position;
                    cooldown = .4f;
                    break;
                }
            }
            lastHead = current; tracking = true;
        }

        public void Render()
        {
            if (camera == null || viewer == null) return;
            bool stereo = viewer.stereoEnabled && UnityEngine.XR.XRSettings.enabled;
            GeometryUtility.CalculateFrustumPlanes(viewer, frustum);
            views.Clear();
            for (int i = 0; i < ends.Length; i++)
            {
                if (!enabled[i] || targets[i] < 0 || screens[i] == null ||
                    !screens[i].gameObject.activeInHierarchy || !ends[targets[i]].gameObject.activeInHierarchy) continue;
                Vector3 delta = viewer.transform.position - ends[i].position;
                if (Vector3.Dot(delta, ends[i].forward) <= 0) continue;
                if (!GeometryUtility.TestPlanesAABB(frustum, screens[i].bounds)) continue;
                if (delta.sqrMagnitude > 1 && !MayBeVisible(i)) continue;
                Rect left = Project(i, stereo ? Camera.MonoOrStereoscopicEye.Left : Camera.MonoOrStereoscopicEye.Mono);
                Rect right = stereo ? Project(i, Camera.MonoOrStereoscopicEye.Right) : left;
                if (left.width <= 0 && right.width <= 0) continue;
                views.Add(new PortalView { index = i, left = left, right = right,
                    priority = Mathf.Max(left.width * left.height, right.width * right.height) });
            }
            views.Sort((a, b) => b.priority.CompareTo(a.priority));
            int updated = 0;
            foreach (var view in views)
            {
                // Initialize every visible portal before applying the per-frame budget.
                if (updated >= 3 && textures[view.index] != null && (!stereo || rightTextures[view.index] != null)) continue;
                Draw(view.index, view.left, false, stereo);
                if (stereo) Draw(view.index, view.right, true, true);
                materials[view.index].SetFloat("_Stereo", stereo ? 1 : 0);
                updated++;
            }
        }

        private bool MayBeVisible(int index)
        {
            // Only discard a portal when every sample is behind visible geometry.
            // Colliders without a visible renderer must not hide a view.
            Vector3 origin = viewer.transform.position;
            for (int sample = 0; sample < 5; sample++)
            {
                float x = sample == 0 ? 0 : (sample <= 2 ? -.4f : .4f);
                float y = sample == 0 ? 0 : (sample == 1 || sample == 3 ? -.4f : .4f);
                Vector3 point = ends[index].TransformPoint(centers[index] +
                    new Vector3(x * sizes[index].x, y * sizes[index].y, 0));
                Vector3 ray = point - origin;
                float distance = ray.magnitude;
                if (distance < .2f || !Physics.Raycast(origin, ray / distance, out RaycastHit hit,
                    distance - .15f, ~(1 << PortalLayer), QueryTriggerInteraction.Ignore)) return true;
                var renderer = hit.collider.GetComponent<Renderer>();
                if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) return true;
                var material = renderer.sharedMaterial;
                if (material == null || material.shader == null ||
                    material.shader.name.IndexOf("Invisible", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        private Rect Project(int index, Camera.MonoOrStereoscopicEye eye)
        {
            float x0 = 1, y0 = 1, x1 = 0, y1 = 0;
            for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                {
                    Vector3 point = ends[index].TransformPoint(centers[index] +
                        new Vector3(x * sizes[index].x * .5f, y * sizes[index].y * .5f, 0));
                    Vector3 p = viewer.WorldToViewportPoint(point, eye);
                    if (p.z <= viewer.nearClipPlane) return new Rect(0, 0, 1, 1);
                    x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x);
                    y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
                }
            // A small border prevents sampling beyond the texture at the edges.
            x0 = Mathf.Clamp01(x0 - .003f); y0 = Mathf.Clamp01(y0 - .003f);
            x1 = Mathf.Clamp01(x1 + .003f); y1 = Mathf.Clamp01(y1 + .003f);
            if (x1 <= x0 || y1 <= y0) return Rect.zero;
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        private void Draw(int index, Rect rect, bool right, bool stereo)
        {
            if (rect.width <= 0 || rect.height <= 0) return;
            int j = targets[index];
            Transform from = ends[index], to = ends[j];
            var bank = right ? rightTextures : textures;
            int width = stereo ? UnityEngine.XR.XRSettings.eyeTextureWidth : viewer.pixelWidth;
            int height = stereo ? UnityEngine.XR.XRSettings.eyeTextureHeight : viewer.pixelHeight;
            int w = Mathf.Clamp(Mathf.CeilToInt(rect.width * width * 1.2f / 64) * 64, 128, 1536);
            int h = Mathf.Clamp(Mathf.CeilToInt(rect.height * height * 1.2f / 64) * 64, 128, 1536);
            var texture = bank[index];
            if (texture == null || texture.width < w || texture.height < h ||
                texture.width > w * 2 || texture.height > h * 2)
            {
                if (texture != null) { texture.Release(); UnityEngine.Object.Destroy(texture); }
                texture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32)
                { name = "Portal view", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                texture.Create(); bank[index] = texture;
            }
            materials[index].SetTexture(right ? "_RightTex" : "_MainTex", texture);
            materials[index].SetVector(right ? "_RightViewportRect" : "_ViewportRect",
                new Vector4(rect.x, rect.y, rect.width, rect.height));
            Quaternion rotation = to.rotation * Flip * Quaternion.Inverse(from.rotation);
            camera.CopyFrom(viewer); camera.enabled = false; camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.targetTexture = texture; camera.cullingMask = viewer.cullingMask & ~(1 << PortalLayer);
            camera.transform.SetPositionAndRotation(to.TransformPoint(centers[j] +
                Flip * (from.InverseTransformPoint(viewer.transform.position) - centers[index])),
                rotation * viewer.transform.rotation);
            camera.ResetWorldToCameraMatrix();
            var eye = right ? Camera.StereoscopicEye.Right : Camera.StereoscopicEye.Left;
            Matrix4x4 projection = viewer.projectionMatrix;
            if (stereo)
            {
                var mapping = Matrix4x4.TRS(to.TransformPoint(centers[j]), to.rotation * Flip, Vector3.one) *
                    Matrix4x4.TRS(from.TransformPoint(centers[index]), from.rotation, Vector3.one).inverse;
                camera.worldToCameraMatrix = viewer.GetStereoViewMatrix(eye) * mapping.inverse;
                projection = viewer.GetStereoProjectionMatrix(eye);
            }
            var crop = Matrix4x4.identity;
            crop.m00 = 1 / rect.width; crop.m03 = (1 - 2 * rect.x - rect.width) / rect.width;
            crop.m11 = 1 / rect.height; crop.m13 = (1 - 2 * rect.y - rect.height) / rect.height;
            camera.projectionMatrix = crop * projection;
            Vector3 normal = to.forward, point = to.TransformPoint(centers[j]) + normal * .015f;
            Vector4 plane = new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, point));
            camera.projectionMatrix = camera.CalculateObliqueMatrix(camera.worldToCameraMatrix.inverse.transpose * plane);
            camera.Render();
            camera.ResetWorldToCameraMatrix();
        }

        public void Dispose()
        {
            if (camera != null) UnityEngine.Object.Destroy(camera.gameObject);
            foreach (var surface in surfaces) if (surface != null) UnityEngine.Object.Destroy(surface);
            foreach (var block in boundaries) if (block != null) UnityEngine.Object.Destroy(block);
            if (boundaryMaterial != null) UnityEngine.Object.Destroy(boundaryMaterial);
            foreach (var material in materials) if (material != null) UnityEngine.Object.Destroy(material);
            foreach (var texture in textures)
                if (texture != null) { texture.Release(); UnityEngine.Object.Destroy(texture); }
            foreach (var texture in rightTextures)
                if (texture != null) { texture.Release(); UnityEngine.Object.Destroy(texture); }
        }
    }
}
