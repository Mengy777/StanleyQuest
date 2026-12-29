using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace OfficeQuest
{
    // Inferred lower-body pose. Feet are planted in world space between steps;
    // only the head and controllers are tracked.
    public sealed class PlayerLegsVisual : IDisposable
    {
        private sealed class Leg
        {
            public Transform upper, lower, shoe;
            public Vector3 planted, start, end;
            public Quaternion facing, startFacing, endFacing;
            public float progress = 1f;
        }

        private readonly Transform root, space;
        private readonly Leg left, right;
        private readonly Mesh segment, shoeMesh;
        private readonly Material shoeMaterial;
        private readonly RaycastHit[] hits = new RaycastHit[12];
        private bool initialized, nextLeft = true;
        private float nextGroundSample;
        private Vector3 leftGoal, rightGoal;

        public PlayerLegsVisual(Transform rig)
        {
            space = rig;
            root = new GameObject("Inferred legs").transform;
            root.SetParent(rig, false);
            segment = MakeSegment();
            shoeMesh = MakeShoe();
            shoeMaterial = new Material(Resources.Load<Shader>("HandSkin")) { name = "Shoe leather" };
            shoeMaterial.SetTexture("_MainTex", Texture2D.whiteTexture);
            shoeMaterial.SetColor("_Tint", new Color(.055f, .065f, .075f));
            shoeMaterial.SetFloat("_Smoothness", .38f);
            left = MakeLeg("Left");
            right = MakeLeg("Right");
            root.gameObject.SetActive(false);
        }

        private Leg MakeLeg(string name) => new Leg {
            upper = Part(name + " thigh", segment, SleeveVisual.Jacket),
            lower = Part(name + " shin", segment, SleeveVisual.Jacket),
            shoe = Part(name + " shoe", shoeMesh, shoeMaterial)
        };

        private Transform Part(string name, Mesh mesh, Material material)
        {
            var part = new GameObject(name).transform;
            part.SetParent(root, false);
            part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return part;
        }

        public void SetRendered(bool value)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true)) renderer.enabled = value;
        }

        public void GetPose(bool isLeft, out Vector3 hip, out Vector3 knee, out Vector3 ankle, out Quaternion foot)
        {
            Leg leg = isLeft ? left : right;
            hip = leg.upper.position; knee = leg.lower.position;
            ankle = leg.planted + Vector3.up * (.075f * lastScale); foot = leg.facing;
        }

        private float lastScale = 1f;

        public void SetVisible(bool visible)
        {
            if (root.gameObject.activeSelf == visible) return;
            root.gameObject.SetActive(visible);
            if (!visible) initialized = false;
        }

        public void Tick(Transform torso, float dt, float scale)
        {
            lastScale = scale;
            Vector3 hip = torso.TransformPoint(new Vector3(0, -.72f, .032f));
            Quaternion facing = Quaternion.LookRotation(
                Vector3.ProjectOnPlane(torso.forward, Vector3.up).normalized, Vector3.up);
            if (!initialized || Time.unscaledTime >= nextGroundSample)
            {
                leftGoal = Ground(hip + facing * (Vector3.left * .105f * scale), scale);
                rightGoal = Ground(hip + facing * (Vector3.right * .105f * scale), scale);
                nextGroundSample = Time.unscaledTime + .10f;
            }
            if (!initialized || Vector3.Distance(hip, (left.planted + right.planted) * .5f) > 1.35f * scale)
            {
                Plant(left, leftGoal, facing);
                Plant(right, rightGoal, facing);
                initialized = true;
            }
            bool leftNeedsStep = NeedsStep(left, leftGoal, facing, scale);
            bool rightNeedsStep = NeedsStep(right, rightGoal, facing, scale);
            if (left.progress >= 1 && right.progress >= 1)
            {
                if (leftNeedsStep && (!rightNeedsStep || nextLeft))
                { Step(left, leftGoal, facing); nextLeft = false; }
                else if (rightNeedsStep)
                { Step(right, rightGoal, facing); nextLeft = true; }
            }
            Animate(left, dt, scale);
            Animate(right, dt, scale);
            Solve(left, hip + facing * (Vector3.left * .096f * scale), facing, -1, scale);
            Solve(right, hip + facing * (Vector3.right * .096f * scale), facing, 1, scale);
        }

        private Vector3 Ground(Vector3 at, float scale)
        {
            Vector3 origin = at + Vector3.up * .18f * scale;
            int n = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 2.2f * scale,
                HandAnatomy.RayMask, QueryTriggerInteraction.Ignore);
            float nearest = float.PositiveInfinity;
            Vector3 point = new Vector3(at.x, space.position.y, at.z);
            for (int i = 0; i < n; i++)
            {
                var hit = hits[i];
                if (hit.collider is CharacterController || hit.collider.attachedRigidbody != null ||
                    hit.normal.y < .55f || hit.distance >= nearest) continue;
                nearest = hit.distance;
                point = hit.point;
            }
            return point;
        }

        private static bool NeedsStep(Leg leg, Vector3 goal, Quaternion facing, float scale) =>
            Vector3.Distance(leg.planted, goal) > .25f * scale || Quaternion.Angle(leg.facing, facing) > 38f;

        private static void Plant(Leg leg, Vector3 point, Quaternion facing)
        {
            leg.planted = point;
            leg.facing = facing;
            leg.progress = 1;
        }

        private static void Step(Leg leg, Vector3 goal, Quaternion facing)
        {
            leg.start = leg.planted; leg.end = goal;
            leg.startFacing = leg.facing; leg.endFacing = facing;
            leg.progress = 0;
        }

        private static void Animate(Leg leg, float dt, float scale)
        {
            if (leg.progress >= 1) return;
            leg.progress = Mathf.Min(1, leg.progress + dt / .20f);
            float t = Mathf.SmoothStep(0, 1, leg.progress);
            leg.planted = Vector3.Lerp(leg.start, leg.end, t) +
                Vector3.up * (Mathf.Sin(t * Mathf.PI) * .10f * scale);
            leg.facing = Quaternion.Slerp(leg.startFacing, leg.endFacing, t);
            if (leg.progress >= 1) { leg.planted = leg.end; leg.facing = leg.endFacing; }
        }

        private static void Solve(Leg leg, Vector3 hip, Quaternion facing, float side, float scale)
        {
            Vector3 ankle = leg.planted + Vector3.up * (.075f * scale);
            Vector3 delta = ankle - hip;
            float distance = Mathf.Max(.001f, delta.magnitude);
            Vector3 direction = delta / distance;
            float upper = .42f * scale, lower = .42f * scale;
            float along = Mathf.Clamp((upper * upper - lower * lower + distance * distance) /
                (2 * distance), -upper, upper);
            float height = Mathf.Sqrt(Mathf.Max(0, upper * upper - along * along));
            Vector3 pole = Vector3.ProjectOnPlane(facing * new Vector3(side * .10f, 0, 1), direction).normalized;
            Vector3 knee = hip + direction * along + pole * height;
            PlaceSegment(leg.upper, hip, knee, .092f * scale);
            PlaceSegment(leg.lower, knee, ankle, .064f * scale);
            leg.shoe.SetPositionAndRotation(ankle + leg.facing * (new Vector3(0, -.035f, .04f) * scale), leg.facing);
            leg.shoe.localScale = new Vector3(.060f, .045f, .145f) * scale;
        }

        private static void PlaceSegment(Transform part, Vector3 a, Vector3 b, float radius)
        {
            Vector3 d = b - a;
            part.SetPositionAndRotation(a, Quaternion.FromToRotation(Vector3.up, d.normalized));
            part.localScale = new Vector3(radius, d.magnitude, radius);
        }

        private static Mesh MakeSegment()
        {
            const int sides = 12, rings = 4;
            float[] radius = { .94f, 1f, .84f, .72f };
            var vertices = new Vector3[rings * (sides + 1)];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(rings - 1) * sides * 6];
            for (int r = 0; r < rings; r++)
            for (int s = 0; s <= sides; s++)
            {
                float a = s * Mathf.PI * 2 / sides;
                int i = r * (sides + 1) + s;
                vertices[i] = new Vector3(Mathf.Cos(a) * radius[r], r / (float)(rings - 1), Mathf.Sin(a) * radius[r]);
                uv[i] = new Vector2(s * 8f / sides, r * 8f / (rings - 1));
                if (r == rings - 1 || s == sides) continue;
                int j = (r * sides + s) * 6, n = i + sides + 1;
                triangles[j] = i; triangles[j + 1] = n; triangles[j + 2] = i + 1;
                triangles[j + 3] = i + 1; triangles[j + 4] = n; triangles[j + 5] = n + 1;
            }
            return MeshFrom(vertices, uv, triangles, "Trouser segment");
        }

        private static Mesh MakeShoe()
        {
            const int rings = 8, sides = 12;
            var vertices = new Vector3[(rings + 1) * (sides + 1)];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[rings * sides * 6];
            for (int r = 0; r <= rings; r++)
            for (int s = 0; s <= sides; s++)
            {
                float lat = Mathf.PI * r / rings, lon = 2 * Mathf.PI * s / sides;
                int i = r * (sides + 1) + s;
                vertices[i] = new Vector3(Mathf.Sin(lat) * Mathf.Cos(lon), Mathf.Cos(lat), Mathf.Sin(lat) * Mathf.Sin(lon));
                uv[i] = new Vector2(s / (float)sides, r / (float)rings);
                if (r == rings || s == sides) continue;
                int j = (r * sides + s) * 6, n = i + sides + 1;
                triangles[j] = i; triangles[j + 1] = i + 1; triangles[j + 2] = n;
                triangles[j + 3] = i + 1; triangles[j + 4] = n + 1; triangles[j + 5] = n;
            }
            return MeshFrom(vertices, uv, triangles, "Shoe");
        }

        private static Mesh MeshFrom(Vector3[] v, Vector2[] uv, int[] tri, string name)
        {
            var mesh = new Mesh { name = name };
            mesh.vertices = v; mesh.uv = uv; mesh.triangles = tri;
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }

        public void Dispose()
        {
            Destroy(root.gameObject); Destroy(segment); Destroy(shoeMesh); Destroy(shoeMaterial);
        }

        private static void Destroy(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
    }
}