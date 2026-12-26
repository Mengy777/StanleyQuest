using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OfficeQuest
{
    // Controller-aligned, articulated hands. All geometry is generated locally.
    public sealed class HandVisual : MonoBehaviour
    {
        private sealed class Digit
        {
            public readonly Transform[] joints = new Transform[3];
            public float spread;
        }

        private static Material skin, nail, fabric, cuff;
        private readonly List<Digit> fingers = new List<Digit>(4);
        private Digit thumb;
        private float side, gripPose, triggerPose, thumbPose;

        public void Initialize(bool left)
        {
            side = left ? 1f : -1f;
            EnsureMaterials();
            var palm = new GameObject("Hand anatomy").transform;
            palm.SetParent(transform, false);
            palm.localPosition = new Vector3(left ? -0.018f : 0.018f, -0.035f, -0.028f);
            palm.localRotation = Quaternion.Euler(0, 0, left ? 58f : -58f);

            Loft("Palm", palm, skin,
                new[] { -0.092f, -0.083f, -0.060f, -0.025f, 0.008f, 0.025f, 0.033f },
                new[] { 0.012f, 0.026f, 0.033f, 0.042f, 0.043f, 0.034f, 0.013f },
                new[] { 0.008f, 0.014f, 0.016f, 0.017f, 0.015f, 0.011f, 0.006f });
            Loft("Wrist", palm, skin,
                new[] { -0.122f, -0.112f, -0.096f, -0.080f, -0.070f },
                new[] { 0.026f, 0.029f, 0.027f, 0.024f, 0.020f },
                new[] { 0.016f, 0.018f, 0.017f, 0.015f, 0.011f });
            Loft("Sleeve", palm, fabric,
                new[] { -0.205f, -0.190f, -0.155f, -0.125f, -0.112f },
                new[] { 0.036f, 0.037f, 0.035f, 0.032f, 0.030f },
                new[] { 0.027f, 0.027f, 0.025f, 0.022f, 0.020f });
            Loft("Cuff", palm, cuff,
                new[] { -0.124f, -0.120f, -0.110f, -0.107f },
                new[] { 0.032f, 0.034f, 0.032f, 0.029f },
                new[] { 0.021f, 0.022f, 0.021f, 0.019f });

            float[] xs = { 0.026f, 0.007f, -0.013f, -0.031f };
            float[] zs = { 0.020f, 0.026f, 0.021f, 0.010f };
            float[] lengths = { 0.073f, 0.083f, 0.076f, 0.060f };
            float[] radii = { 0.0085f, 0.0090f, 0.0084f, 0.0071f };
            for (int i = 0; i < 4; i++)
            {
                var digit = MakeDigit(palm, "Finger " + i,
                    new Vector3(xs[i] * side, 0, zs[i]), lengths[i], radii[i]);
                digit.spread = (1.5f - i) * 2.3f * side;
                fingers.Add(digit);
            }
            thumb = MakeDigit(palm, "Thumb", new Vector3(0.031f * side, -0.003f, -0.050f),
                0.067f, 0.0105f);
            ApplyPose(0, 0, 0);
        }

        public void SetPose(float grip, float trigger, bool thumbTouched)
        {
            float speed = Time.deltaTime * 9f;
            gripPose = Mathf.MoveTowards(gripPose, Mathf.Clamp01(grip), speed);
            triggerPose = Mathf.MoveTowards(triggerPose, Mathf.Clamp01(trigger), speed);
            thumbPose = Mathf.MoveTowards(thumbPose, thumbTouched ? 1f : gripPose * 0.65f, speed);
            ApplyPose(gripPose, triggerPose, thumbPose);
        }

        private void ApplyPose(float grip, float trigger, float thumbTouch)
        {
            for (int i = 0; i < fingers.Count; i++)
            {
                Digit digit = fingers[i];
                float curl = i == 0 ? Mathf.Max(trigger, grip * 0.30f) : grip;
                digit.joints[0].localRotation = Quaternion.Euler(12f + curl * 43f, digit.spread * (1f - curl), 0);
                digit.joints[1].localRotation = Quaternion.Euler(17f + curl * 48f, 0, 0);
                digit.joints[2].localRotation = Quaternion.Euler(10f + curl * 35f, 0, 0);
            }
            if (thumb == null) return;
            thumb.joints[0].localRotation = Quaternion.Euler(13f + grip * 13f, side * (48f - grip * 32f), -side * 16f);
            thumb.joints[1].localRotation = Quaternion.Euler(16f + grip * 18f + thumbTouch * 7f, -side * grip * 15f, 0);
            thumb.joints[2].localRotation = Quaternion.Euler(8f + grip * 21f, 0, 0);
        }

        private static Digit MakeDigit(Transform parent, string name, Vector3 position, float length, float radius)
        {
            var digit = new Digit();
            float[] parts = { 0.43f, 0.32f, 0.25f };
            Transform previous = parent;
            float previousLength = 0;
            for (int i = 0; i < 3; i++)
            {
                var joint = new GameObject(name + " joint " + i).transform;
                joint.SetParent(previous, false);
                joint.localPosition = i == 0 ? position : Vector3.forward * previousLength;
                digit.joints[i] = joint;
                float segment = length * parts[i];
                float r = radius * (1f - i * 0.12f);
                Loft(name + " phalanx", joint, skin,
                    new[] { -r * 0.60f, 0f, segment * 0.45f, segment * 0.85f, segment + r * 0.42f },
                    new[] { r * 0.48f, r * 0.94f, r, r * 0.88f, r * 0.34f },
                    new[] { r * 0.48f, r * 0.87f, r * 0.92f, r * 0.81f, r * 0.32f });
                if (i == 2)
                {
                    var nailMesh = Loft(name + " nail", joint, nail,
                        new[] { -0.007f, -0.005f, 0f, 0.005f, 0.007f },
                        new[] { 0.001f, r * 0.54f, r * 0.61f, r * 0.48f, 0.001f },
                        new[] { 0.0003f, 0.0010f, 0.0012f, 0.0009f, 0.0003f });
                    nailMesh.localPosition = new Vector3(0, r * 0.79f, segment * 0.55f);
                }
                previous = joint;
                previousLength = segment;
            }
            return digit;
        }

        private static void EnsureMaterials()
        {
            if (skin != null) return;
            Shader shader = Resources.Load<Shader>("HandSkin");
            skin = MakeMaterial(shader, "#C38B6D", 0.28f);
            nail = MakeMaterial(shader, "#D5A591", 0.42f);
            fabric = MakeMaterial(shader, "#354451", 0.12f);
            cuff = MakeMaterial(shader, "#465866", 0.16f);
        }

        private static Material MakeMaterial(Shader shader, string hex, float smoothness)
        {
            ColorUtility.TryParseHtmlString(hex, out Color color);
            var material = new Material(shader);
            material.SetColor("_Color", color);
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        private static Transform Loft(string name, Transform parent, Material material, float[] z, float[] rx, float[] ry)
        {
            const int sides = 16;
            var vertices = new Vector3[z.Length * sides + 2];
            var triangles = new List<int>(z.Length * sides * 6);
            for (int ring = 0; ring < z.Length; ring++)
            {
                for (int j = 0; j < sides; j++)
                {
                    float angle = j * Mathf.PI * 2f / sides;
                    vertices[ring * sides + j] = new Vector3(Mathf.Cos(angle) * rx[ring], Mathf.Sin(angle) * ry[ring], z[ring]);
                    if (ring == z.Length - 1) continue;
                    int a = ring * sides + j, b = ring * sides + (j + 1) % sides;
                    triangles.Add(a); triangles.Add(b); triangles.Add(a + sides);
                    triangles.Add(b); triangles.Add(b + sides); triangles.Add(a + sides);
                }
            }
            int firstCap = z.Length * sides, lastCap = firstCap + 1;
            vertices[firstCap] = new Vector3(0, 0, z[0]);
            vertices[lastCap] = new Vector3(0, 0, z[z.Length - 1]);
            int lastRing = (z.Length - 1) * sides;
            for (int j = 0; j < sides; j++)
            {
                int next = (j + 1) % sides;
                triangles.Add(firstCap); triangles.Add(next); triangles.Add(j);
                triangles.Add(lastCap); triangles.Add(lastRing + j); triangles.Add(lastRing + next);
            }
            var mesh = new Mesh { name = name };
            mesh.vertices = vertices;
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return obj.transform;
        }
    }
}
