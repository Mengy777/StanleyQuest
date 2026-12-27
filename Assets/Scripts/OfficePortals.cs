using UnityEngine;

namespace OfficeQuest
{
    // The office exit and the two-door hall occupy separate parts of Map 1.
    public sealed class OfficePortals : System.IDisposable
    {
        private const int PortalLayer = 10;
        private readonly Transform[] ends = new Transform[4];
        private readonly Renderer[] screens = new Renderer[4];
        private readonly Camera viewer;
        private Camera camera;
        private RenderTexture texture;
        private Material material;
        private Vector3 lastHead;
        private bool tracking;
        private float cooldown;
        private static readonly Quaternion Flip = Quaternion.Euler(0, 180, 0);
        public bool Available => ends[0] != null && ends[1] != null;
        public bool HasRightPair => ends[2] != null && ends[3] != null;

        public OfficePortals(Transform map, Camera viewer)
        {
            this.viewer = viewer;
            if (map == null) return;
            foreach (var child in map.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == "officeCentrance_EasyPortal") ends[0] = child;
                if (child.name == "officeCexit_EasyPortal") ends[1] = child;
                if (child.name == "rightdoor1_EasyPortal") ends[2] = child;
                if (child.name == "rightdoor2_EasyPortal") ends[3] = child;
            }
            if (!Available) { Debug.LogWarning("[StanleyQuest] Office portal pair missing."); return; }
            if (!HasRightPair) Debug.LogWarning("[StanleyQuest] Right-door portal pair missing.");
            var shader = Resources.Load<Shader>("PortalScreen");
            if (shader == null) return;
            texture = new RenderTexture(768, 768, 24, RenderTextureFormat.ARGB32);
            texture.Create();
            material = new Material(shader) { mainTexture = texture };
            for (int i = 0; i < ends.Length; i++)
            {
                if (ends[i] == null || ends[i ^ 1] == null) continue;
                var original = ends[i].Find("Screen");
                if (original != null && original.TryGetComponent<Renderer>(out var renderer)) renderer.enabled = false;
                if (original != null && original.TryGetComponent<Collider>(out var collider)) collider.enabled = false;
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name = "Office portal view";
                quad.layer = PortalLayer;
                quad.transform.SetParent(ends[i], false);
                quad.transform.localPosition = new Vector3(0, .56f, 0);
                quad.transform.localScale = new Vector3(.56f, 1.12f, 1);
                Object.Destroy(quad.GetComponent<Collider>());
                screens[i] = quad.GetComponent<Renderer>();
                screens[i].sharedMaterial = material;
            }
            var go = new GameObject("Office portal camera");
            camera = go.AddComponent<Camera>();
            camera.enabled = false;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
        }

        public void ResetTracking() { tracking = false; cooldown = 0; }

        public void Traverse(Transform rig, Transform head, CharacterController body, float dt)
        {
            if (!Available) return;
            cooldown = Mathf.Max(0, cooldown - dt);
            Vector3 current = head.position;
            if (tracking && cooldown <= 0)
            {
                for (int i = 0; i < ends.Length; i++)
                {
                    Transform from = ends[i], to = ends[i ^ 1];
                    if (from == null || to == null) continue;
                    Vector3 before = from.InverseTransformPoint(lastHead);
                    Vector3 now = from.InverseTransformPoint(current);
                    if (before.z <= 0 || now.z > 0) continue;
                    float t = before.z / (before.z - now.z);
                    Vector3 crossing = Vector3.Lerp(before, now, t);
                    if (Mathf.Abs(crossing.x) > .28f || crossing.y < 0 || crossing.y > 1.12f) continue;
                    Vector3 destination = to.TransformPoint(Flip * now);
                    Quaternion rotation = to.rotation * Flip * Quaternion.Inverse(from.rotation);
                    bool enabled = body.enabled;
                    body.enabled = false;
                    rig.rotation = rotation * rig.rotation;
                    rig.position += destination - head.position;
                    body.enabled = enabled;
                    current = head.position;
                    cooldown = .4f;
                    break;
                }
            }
            lastHead = current;
            tracking = true;
        }

        public void Render()
        {
            if (!Available || camera == null || viewer == null) return;
            int index = -1;
            float nearest = 7f * 7f;
            for (int i = 0; i < ends.Length; i++)
            {
                if (ends[i] == null || ends[i ^ 1] == null) continue;
                Vector3 delta = viewer.transform.position - ends[i].position;
                if (Vector3.Dot(delta, ends[i].forward) <= 0) continue;
                float d = delta.sqrMagnitude;
                if (d < nearest && Vector3.Dot(viewer.transform.forward, -delta.normalized) > .15f)
                { nearest = d; index = i; }
            }
            if (index < 0) return;
            Transform from = ends[index], to = ends[index ^ 1];
            Quaternion rotation = to.rotation * Flip * Quaternion.Inverse(from.rotation);
            camera.CopyFrom(viewer);
            camera.enabled = false;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.targetTexture = texture;
            camera.cullingMask = viewer.cullingMask & ~(1 << PortalLayer);
            camera.transform.SetPositionAndRotation(
                to.TransformPoint(Flip * from.InverseTransformPoint(viewer.transform.position)),
                rotation * viewer.transform.rotation);
            camera.projectionMatrix = viewer.projectionMatrix;
            Vector3 normal = to.forward;
            Vector3 point = to.position + normal * .015f;
            Vector4 plane = new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, point));
            Vector4 cameraPlane = camera.worldToCameraMatrix.inverse.transpose * plane;
            camera.projectionMatrix = camera.CalculateObliqueMatrix(cameraPlane);
            camera.Render();
        }

        public void Dispose()
        {
            if (camera != null) Object.Destroy(camera.gameObject);
            foreach (var screen in screens) if (screen != null) Object.Destroy(screen.gameObject);
            if (material != null) Object.Destroy(material);
            if (texture != null) { texture.Release(); Object.Destroy(texture); }
        }
    }
}
