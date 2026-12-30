using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace OfficeQuest
{
    // The inferred torso and two-bone arms follow the simulated wrist poses.
    public sealed class PlayerBodyVisual : IDisposable
    {
        private readonly Transform space, torso;
        private readonly Arm left, right;
        private readonly PlayerLegsVisual legs;
        private readonly StanleyAvatar avatar;
        private readonly AvatarCollision collision;
        public bool UsesOriginalModel => avatar != null;
        private float yaw, scale = 1f;
        private Vector3 lean, lastHead;
        private float gaitPhase, gaitWeight;
        private bool haveHead;
        private bool initialized;
        public float Reach => .60f * scale;
        private readonly Mesh torsoMesh, shirtMesh;

        public PlayerBodyVisual(Transform rig)
        {
            space = rig;
            collision = new GameObject("Avatar contact shapes").AddComponent<AvatarCollision>();
            avatar = StanleyAvatar.Create();
            torso = new GameObject("Suit torso").transform;
            torso.SetParent(rig, false);
            torsoMesh = MakeTorso();
            shirtMesh = MakeShirt();
            AddMesh(torso, "Jacket", torsoMesh, SleeveVisual.Jacket);
            AddMesh(torso, "Shirt front", shirtMesh, SleeveVisual.Shirt);
            left = new Arm(rig, true);
            right = new Arm(rig, false);
            legs = new PlayerLegsVisual(rig);
            if (avatar != null) legs.SetRendered(false);
            torso.gameObject.SetActive(false);
        }

        public void ConfigureHandCollisions(PhysicalHand leftHand, PhysicalHand rightHand)
        {
            collision.Bind(leftHand, rightHand);
            leftHand.AvatarContacts = collision;
            rightHand.AvatarContacts = collision;
        }

        // Estimate the torso once per frame from head and physical wrists.
        // With no waist tracker, hand influence is deliberately limited.
        public void Prepare(Transform head, Transform leftHand, Transform rightHand, float dt, float bodyScale)
        {
            scale = Mathf.Clamp(bodyScale, .85f, 1.15f);
            Vector3 forward = space.InverseTransformDirection(head.forward);
            forward.y = 0;
            float headYaw = forward.sqrMagnitude > .02f ? Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg : yaw;
            float desired = headYaw;
            if (Reachable(head, leftHand, true) && Reachable(head, rightHand, false))
            {
                Vector3 midpoint = space.InverseTransformPoint((leftHand.position + rightHand.position) * .5f);
                Vector3 relative = midpoint - space.InverseTransformPoint(head.position);
                relative.y = 0;
                if (relative.sqrMagnitude > .04f)
                {
                    float handYaw = Mathf.Atan2(relative.x, relative.z) * Mathf.Rad2Deg;
                    desired += Mathf.Clamp(Mathf.DeltaAngle(headYaw, handYaw), -30f, 30f) * .3f;
                    Vector3 wanted = Vector3.ClampMagnitude(relative - Quaternion.Euler(0, headYaw, 0) *
                        Vector3.forward * (.28f * scale), .045f * scale);
                    lean = Vector3.MoveTowards(lean, wanted, .20f * dt);
                }
            }
            else lean = Vector3.MoveTowards(lean, Vector3.zero, .20f * dt);
            if (!initialized) { yaw = desired; initialized = true; }
            else
            {
                yaw = Mathf.MoveTowardsAngle(yaw, desired, 110f * dt);
                float delta = Mathf.DeltaAngle(yaw, headYaw);
                if (Mathf.Abs(delta) > 35f) yaw = headYaw - Mathf.Sign(delta) * 35f;
            }
            Vector3 travel = head.position - lastHead;
            travel.y = 0;
            float distance = haveHead ? travel.magnitude : 0;
            lastHead = head.position; haveHead = true;
            if (distance > .25f) { distance = 0; gaitWeight = 0; }
            gaitPhase += distance * (2 * Mathf.PI / 1.36f);
            float speed = distance / Mathf.Max(.001f, dt);
            gaitWeight = Mathf.MoveTowards(gaitWeight, Mathf.Clamp01(speed / 1.4f), dt * 3);
            float sway = Mathf.Sin(gaitPhase) * gaitWeight;
            torso.localPosition = space.InverseTransformPoint(head.position) + lean +
                Quaternion.Euler(0, yaw, 0) * new Vector3(sway * .009f, -Mathf.Abs(sway) * .006f, 0);
            torso.localRotation = Quaternion.Euler(0, yaw + sway * 2.2f, -sway * 1.1f);
            torso.localScale = Vector3.one * scale;
        }

        public Vector3 Shoulder(Transform head, bool isLeft)
        {
            float side = isLeft ? -1f : 1f;
            Quaternion rotation = space.rotation * Quaternion.Euler(0, yaw, 0);
            return head.position + space.TransformDirection(lean) +
                rotation * (new Vector3(side * .182f, -.245f, -.035f) * scale);
        }

        public void Tick(Transform head, Transform leftHand, Transform rightHand, float dt)
        {
            bool l = Reachable(head, leftHand, true);
            bool r = Reachable(head, rightHand, false);
            torso.gameObject.SetActive((l || r) && avatar == null);
            avatar?.SetVisible(l || r);
            legs.SetVisible(l || r);
            if (!l && !r)
            {
                collision.SetVisible(false);
                left.Visible(false); right.Visible(false);
                initialized = haveHead = false;
                lean = Vector3.zero; gaitWeight = 0;
                return;
            }
            Quaternion rot = Quaternion.Euler(0, yaw, 0);
            avatar?.Begin(torso, scale);
            UpdateArm(left, l, true, head, rot, leftHand, dt);
            UpdateArm(right, r, false, head, rot, rightHand, dt);
            collision.SetPose(head.position, torso.rotation * Vector3.forward, scale,
                l, space.TransformPoint(left.LastShoulder), space.TransformPoint(left.LastElbow),
                l ? leftHand.position : Vector3.zero,
                r, space.TransformPoint(right.LastShoulder), space.TransformPoint(right.LastElbow),
                r ? rightHand.position : Vector3.zero);
            legs.Tick(torso, dt, scale);
            if (avatar != null)
            {
                if (l) avatar.Arm(true, space.TransformPoint(left.LastShoulder), space.TransformPoint(left.LastElbow), leftHand);
                else avatar.RestArm(true);
                if (r) avatar.Arm(false, space.TransformPoint(right.LastShoulder), space.TransformPoint(right.LastElbow), rightHand);
                else avatar.RestArm(false);
                legs.GetPose(true, out var lh, out var lk, out var la, out var lf);
                legs.GetPose(false, out var rh, out var rk, out var ra, out var rf);
                avatar.Leg(true, lh, lk, la, lf); avatar.Leg(false, rh, rk, ra, rf);
            }
        }

        private bool Reachable(Transform head, Transform hand, bool isLeft)
        {
            return hand != null && hand.gameObject.activeInHierarchy &&
                Vector3.Distance(hand.position, Shoulder(head, isLeft)) <= Reach + .12f;
        }

        private void UpdateArm(Arm arm, bool visible, bool isLeft, Transform head,
            Quaternion bodyRotation, Transform hand, float dt)
        {
            arm.Visible(visible && avatar == null);
            if (!visible) return;
            float side = isLeft ? -1f : 1f;
            Vector3 shoulder = space.InverseTransformPoint(Shoulder(head, isLeft));
            Vector3 pole = bodyRotation * new Vector3(side * .75f, -1f, -.50f);
            Vector3 wrist = space.InverseTransformPoint(hand.position);
            Quaternion handRotation = Quaternion.Inverse(space.rotation) * hand.rotation;
            arm.Solve(shoulder, wrist, handRotation, pole, dt, scale);
        }

        public void Dispose()
        {
            if (collision != null) DestroyObject(collision.gameObject);
            left.Dispose(); right.Dispose(); legs.Dispose(); avatar?.Dispose();
            if (torso != null) DestroyObject(torso.gameObject);
            DestroyObject(torsoMesh); DestroyObject(shirtMesh);
        }

        private static void DestroyObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }

        private static void AddMesh(Transform parent, string name, Mesh mesh, Material material)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        // Torso profiles are in metres below the tracked head.
        private static readonly float[] Y = { -.94f, -.80f, -.63f, -.47f, -.33f, -.265f, -.225f, -.195f };
        private static readonly float[] Width = { .155f, .162f, .169f, .194f, .215f, .215f, .152f, .071f };
        private static readonly float[] Depth = { .108f, .112f, .120f, .130f, .126f, .105f, .086f, .065f };
        private const float CenterZ = -.045f;

        private static Mesh MakeTorso()
        {
            const int sides = 48;
            var vertices = new Vector3[Y.Length * (sides + 1)];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(Y.Length - 1) * sides * 6];
            for (int r = 0; r < Y.Length; r++)
            for (int s = 0; s <= sides; s++)
            {
                float a = s * Mathf.PI * 2 / sides;
                int i = r * (sides + 1) + s;
                vertices[i] = new Vector3(Width[r] * Mathf.Cos(a), Y[r], CenterZ + Depth[r] * Mathf.Sin(a));
                uv[i] = new Vector2(s * 20f / sides, (Y[r] + 1f) * 24f);
                if (r == Y.Length - 1 || s == sides) continue;
                int j = (r * sides + s) * 6, n = i + sides + 1;
                triangles[j] = i; triangles[j + 1] = n; triangles[j + 2] = i + 1;
                triangles[j + 3] = i + 1; triangles[j + 4] = n; triangles[j + 5] = n + 1;
            }
            var mesh = new Mesh { name = "Jacket body" };
            mesh.vertices = vertices; mesh.uv = uv; mesh.triangles = triangles;
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }

        private static float Front(float x, float y)
        {
            int r = 0;
            while (r < Y.Length - 2 && Y[r + 1] < y) r++;
            float t = Mathf.InverseLerp(Y[r], Y[r + 1], y);
            float w = Mathf.Lerp(Width[r], Width[r + 1], t);
            float d = Mathf.Lerp(Depth[r], Depth[r + 1], t);
            return CenterZ + d * Mathf.Sqrt(Mathf.Max(0, 1 - x * x / (w * w))) + .0025f;
        }

        private static Mesh MakeShirt()
        {
            float[] ys = { -.198f, -.235f, -.265f, -.33f, -.41f, -.50f, -.59f };
            float[] widths = { .050f, .070f, .088f, .080f, .061f, .033f, .002f };
            var v = new Vector3[ys.Length * 5]; var uv = new Vector2[v.Length];
            var tri = new int[(ys.Length - 1) * 4 * 6];
            for (int r = 0; r < ys.Length; r++)
            for (int c = 0; c < 5; c++)
            {
                float x = Mathf.Lerp(-widths[r], widths[r], c / 4f);
                int i = r * 5 + c;
                v[i] = new Vector3(x, ys[r], Front(x, ys[r]));
                uv[i] = new Vector2(x * 30, ys[r] * 30);
                if (r == ys.Length - 1 || c == 4) continue;
                int j = (r * 4 + c) * 6;
                tri[j] = i; tri[j + 1] = i + 5; tri[j + 2] = i + 1;
                tri[j + 3] = i + 1; tri[j + 4] = i + 5; tri[j + 5] = i + 6;
            }
            var mesh = new Mesh { name = "Shirt inset" };
            mesh.vertices = v; mesh.uv = uv; mesh.triangles = tri;
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }

        private sealed class Arm : IDisposable
        {
            private const int Rings = 15, Sides = 16, Stride = Sides + 1;
            private readonly GameObject obj;
            private readonly Mesh mesh;
            private readonly Vector3[] vertices = new Vector3[Rings * Stride];
            private readonly Vector3[] normals = new Vector3[Rings * Stride];
            private readonly Vector4[] tangents = new Vector4[Rings * Stride];
            private readonly Vector3[] centers = new Vector3[Rings], axes = new Vector3[Rings], frames = new Vector3[Rings];
            private readonly float[] cos = new float[Stride], sin = new float[Stride];
            private Vector3 previousPole;
            private bool hasPole;
            private readonly float side;
            public Vector3 LastShoulder { get; private set; }
            public Vector3 LastElbow { get; private set; }

            public Arm(Transform parent, bool left)
            {
                side = left ? -1f : 1f;
                obj = new GameObject(left ? "Left arm" : "Right arm");
                obj.transform.SetParent(parent, false);
                mesh = new Mesh { name = obj.name };
                mesh.MarkDynamic();
                for (int s = 0; s <= Sides; s++)
                {
                    float angle = s * Mathf.PI * 2 / Sides;
                    cos[s] = Mathf.Cos(angle); sin[s] = Mathf.Sin(angle);
                }
                var uv = new Vector2[vertices.Length];
                var tri = new int[(Rings - 1) * Sides * 6];
                for (int r = 0; r < Rings; r++)
                for (int s = 0; s <= Sides; s++)
                {
                    int i = r * Stride + s;
                    uv[i] = new Vector2(s * 8f / Sides, r * 18f / (Rings - 1));
                    if (r == Rings - 1 || s == Sides) continue;
                    int j = (r * Sides + s) * 6, n = i + Stride;
                    tri[j] = i; tri[j + 1] = i + 1; tri[j + 2] = n;
                    tri[j + 3] = i + 1; tri[j + 4] = n + 1; tri[j + 5] = n;
                }
                mesh.vertices = vertices; mesh.uv = uv; mesh.triangles = tri;
                obj.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = obj.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = SleeveVisual.Jacket;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                obj.SetActive(false);
            }

            public void Visible(bool visible)
            {
                if (obj.activeSelf != visible) obj.SetActive(visible);
                if (!visible) hasPole = false;
            }

            public void Solve(Vector3 shoulder, Vector3 wrist, Quaternion handRotation, Vector3 pole, float dt, float scale)
            {
                Vector3 delta = wrist - shoulder;
                float distance = delta.magnitude;
                if (distance < .001f) return;
                Vector3 dir = delta / distance;
                // A small shoulder reach keeps the hand on the tracked pose at full extension.
                shoulder += dir * Mathf.Clamp((distance - .40f * scale) * .45f, 0, .060f * scale);
                delta = wrist - shoulder;
                distance = Mathf.Max(.001f, delta.magnitude);
                dir = delta / distance;
                float upper = .29f * scale, lower = .255f * scale;
                // A small residual stretch covers estimation error at full reach.
                // The hand driver limits the target to the arm's reachable region.
                float stretch = Mathf.Clamp(distance / (upper + lower - .001f), 1, 1.04f);
                upper *= stretch; lower *= stretch;
                float along = Mathf.Clamp((upper * upper - lower * lower + distance * distance) / (2 * distance), -upper, upper);
                float height = Mathf.Sqrt(Mathf.Max(0, upper * upper - along * along));
                Vector3 projected = Vector3.ProjectOnPlane(pole, dir);
                if (projected.sqrMagnitude < .015f)
                    projected = Vector3.ProjectOnPlane(hasPole ? previousPole : Vector3.back, dir);
                if (projected.sqrMagnitude < .001f) projected = Vector3.ProjectOnPlane(Vector3.right * side, dir);
                projected.Normalize();
                if (hasPole)
                {
                    Vector3 old = Vector3.ProjectOnPlane(previousPole, dir);
                    if (old.sqrMagnitude > .01f)
                    {
                        old.Normalize();
                        float blend = 1f - Mathf.Exp(-14f * Mathf.Max(dt, .001f));
                        Vector3 blended = Vector3.Lerp(old, projected, blend);
                        if (blended.sqrMagnitude > .001f) projected = blended.normalized;
                    }
                }
                previousPole = projected; hasPole = true;
                Vector3 elbow = shoulder + dir * along + projected * height;
                LastShoulder = shoulder; LastElbow = elbow;
                if (!obj.activeSelf) return;
                Vector3 upperDir = (elbow - shoulder).normalized, lowerDir = (wrist - elbow).normalized;
                Vector3 elbowDir = (upperDir + lowerDir).normalized;
                if (elbowDir.sqrMagnitude < .1f) elbowDir = lowerDir;
                Vector3 wristDir = handRotation * Vector3.forward;
                Vector3 a = shoulder - upperDir * (.045f * scale);
                Vector3 b = shoulder + upperDir * (upper * .37f);
                Vector3 c = elbow - elbowDir * (upper * .25f);
                Vector3 d = elbow;
                Vector3 e = elbow + elbowDir * (lower * .25f);
                Vector3 f = wrist - wristDir * Mathf.Min(.060f, lower * .28f);
                for (int i = 0; i < Rings; i++)
                {
                    float t = i / (float)(Rings - 1);
                    if (t <= .5f)
                        Cubic(a, b, c, d, t * 2, out centers[i], out axes[i]);
                    else Cubic(d, e, f, wrist, (t - .5f) * 2, out centers[i], out axes[i]);
                }
                // Parallel transport a neutral elbow-plane frame, then distribute
                // wrist roll across the forearm and upper arm. This keeps the
                // cuff aligned without concentrating all twist at the wrist.
                Vector3 neutral = Vector3.Cross(dir, projected).normalized;
                frames[0] = Vector3.ProjectOnPlane(neutral, axes[0]).normalized;
                for (int r = 1; r < Rings; r++)
                    frames[r] = Vector3.ProjectOnPlane(
                        Quaternion.FromToRotation(axes[r - 1], axes[r]) * frames[r - 1], axes[r]).normalized;
                Vector3 wristAxis = Vector3.ProjectOnPlane(handRotation * Vector3.right, axes[Rings - 1]).normalized;
                float twist = wristAxis.sqrMagnitude > .01f
                    ? Vector3.SignedAngle(frames[Rings - 1], wristAxis, axes[Rings - 1]) : 0f;
                float forearmTwist = Mathf.Clamp(twist, -80f, 80f);
                float upperTwist = twist - forearmTwist;
                for (int r = 0; r < Rings; r++)
                {
                    float alongArm = r / (float)(Rings - 1);
                    float roll = upperTwist * Mathf.SmoothStep(0, 1, Mathf.Clamp01(alongArm * 2)) +
                        forearmTwist * Mathf.SmoothStep(0, 1, Mathf.Clamp01(alongArm * 2 - 1));
                    Vector3 u = Quaternion.AngleAxis(roll, axes[r]) * frames[r];
                    Vector3 v = Vector3.Cross(axes[r], u).normalized;
                    float t = r / (float)(Rings - 1);
                    float rx, ry;
                    if (t < .13f)
                    {
                        float k = Mathf.SmoothStep(0, 1, t / .13f);
                        rx = Mathf.Lerp(.018f, .083f, k); ry = Mathf.Lerp(.020f, .082f, k);
                    }
                    else if (t < .5f)
                    {
                        float k = Mathf.SmoothStep(0, 1, (t - .13f) / .37f);
                        rx = Mathf.Lerp(.083f, .061f, k); ry = Mathf.Lerp(.082f, .065f, k);
                    }
                    else if (t < .68f)
                    {
                        float k = Mathf.SmoothStep(0, 1, (t - .5f) / .18f);
                        rx = Mathf.Lerp(.061f, .064f, k); ry = Mathf.Lerp(.065f, .068f, k);
                    }
                    else
                    {
                        float k = Mathf.SmoothStep(0, 1, (t - .68f) / .32f);
                        rx = Mathf.Lerp(.064f, .033f, k); ry = Mathf.Lerp(.068f, .046f, k);
                    }
                    rx *= scale; ry *= scale;
                    for (int s = 0; s <= Sides; s++)
                    {
                        float co = cos[s], si = sin[s];
                        int j = r * Stride + s;
                        vertices[j] = centers[r] + u * (co * rx) + v * (si * ry);
                        normals[j] = (u * (co / rx) + v * (si / ry)).normalized;
                        Vector3 tangent = (-u * (si * rx) + v * (co * ry)).normalized;
                        tangents[j] = new Vector4(tangent.x, tangent.y, tangent.z, 1);
                    }
                }
                mesh.vertices = vertices; mesh.normals = normals; mesh.tangents = tangents;
                var bounds = new Bounds(shoulder, Vector3.zero);
                bounds.Encapsulate(wrist);
                bounds.Encapsulate(elbow);
                bounds.Expand(.25f);
                mesh.bounds = bounds;
            }

            private static void Cubic(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t,
                out Vector3 point, out Vector3 tangent)
            {
                float q = 1 - t;
                point = q*q*q*a + 3*q*q*t*b + 3*q*t*t*c + t*t*t*d;
                tangent = (3*q*q*(b-a) + 6*q*t*(c-b) + 3*t*t*(d-c)).normalized;
                if (tangent.sqrMagnitude < .01f) tangent = (d - a).normalized;
            }

            public void Dispose() { DestroyObject(obj); DestroyObject(mesh); }
        }
    }
}
