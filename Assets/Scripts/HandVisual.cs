using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace OfficeQuest
{
    // The root is the physical wrist. Mesh vertices remain in the baker's grip frame.
    public sealed class HandVisual : MonoBehaviour
    {
        private static Mesh rightMesh, leftMesh;
        private static Material skin, nail;
        private Transform model, sleeves;
        private SkinnedMeshRenderer rendererHand;
        private bool isLeft;
        private float gripPose = .30f, triggerPose, thumbPose;
        public float GripPose => gripPose;
        public float TriggerPose => triggerPose;
        public float ThumbPose => thumbPose;
        public void SetEmbodied(bool embodied)
        {
            if (sleeves != null) sleeves.gameObject.SetActive(!embodied);
        }

        public void Initialize(bool left)
        {
            isLeft = left;
            if (rightMesh == null) LoadMeshes();
            if (skin == null)
            {
                skin = new Material(Resources.Load<Shader>("HandSkin")) { name = "Quest hand skin" };
                skin.SetTexture("_MainTex", Resources.Load<Texture2D>("Hands/GripColor"));
                skin.SetTexture("_BumpMap", Resources.Load<Texture2D>("Hands/GripNormal"));
                nail = new Material(Resources.Load<Shader>("HandSkin")) { name = "Natural fingernails" };
                nail.SetColor("_Tint", new Color(.69f, .43f, .36f));
                nail.SetFloat("_Smoothness", .42f);
                nail.SetFloat("_UseNormal", 0);
            }
            model = new GameObject(left ? "Left hand anatomy" : "Right hand anatomy").transform;
            model.SetParent(transform, false);
            rendererHand = model.gameObject.AddComponent<SkinnedMeshRenderer>();
            rendererHand.sharedMesh = left ? leftMesh : rightMesh;
            rendererHand.sharedMaterials = new[] { skin, nail };
            rendererHand.localBounds = new Bounds(Vector3.zero, Vector3.one * .65f);
            rendererHand.shadowCastingMode = ShadowCastingMode.Off;
            rendererHand.receiveShadows = false;
            sleeves = new GameObject("Sleeves").transform;
            sleeves.SetParent(model, false);
            SleeveVisual.Attach(sleeves, left);
        }

        public void SetWristFrame(bool left)
        {
            if (model == null) return;
            Quaternion inverse = Quaternion.Inverse(HandAnatomy.GripToWristRotation);
            model.localPosition = inverse * -HandAnatomy.WristInGrip(left);
            model.localRotation = inverse * HandAnatomy.BakedToGrip;
        }

        public void SetPose(float grip, float trigger, bool thumbTouched)
        {
            float speed = Time.deltaTime * 9f;
            // A relaxed hand still wraps around the held controller.
            gripPose = Mathf.MoveTowards(gripPose, Mathf.Lerp(.30f, 1f, Mathf.Clamp01(grip)), speed);
            triggerPose = Mathf.MoveTowards(triggerPose, Mathf.Clamp01(trigger), speed);
            thumbPose = Mathf.MoveTowards(thumbPose, thumbTouched ? 1 : 0, speed);
            if (rendererHand == null) return;
            rendererHand.SetBlendShapeWeight(0, Mathf.Max(triggerPose, gripPose * .20f) * 100f);
            rendererHand.SetBlendShapeWeight(1, gripPose * 100f);
            rendererHand.SetBlendShapeWeight(2, gripPose * 100f);
            rendererHand.SetBlendShapeWeight(3, gripPose * 100f);
            rendererHand.SetBlendShapeWeight(4, Mathf.Max(thumbPose, gripPose * .45f) * 100f);
        }

        private static Vector3 ReadVector(BinaryReader reader)
        {
            return new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        }

        private static Vector3 Mirror(Vector3 v, bool left)
        {
            if (left) v.x = -v.x;
            return v;
        }

        private static void LoadMeshes()
        {
            TextAsset data = Resources.Load<TextAsset>("Hands/RightGrip");
            if (data == null) throw new InvalidOperationException("Missing hand mesh");
            using (var reader = new BinaryReader(new MemoryStream(data.bytes)))
            {
                if (new string(reader.ReadChars(4)) != "SHN2") throw new InvalidDataException("Invalid hand mesh");
                int count = reader.ReadInt32(), indexCount = reader.ReadInt32(), nailCount = reader.ReadInt32();
                var positions = new Vector3[6][];
                var normals = new Vector3[6][];
                for (int p = 0; p < 6; p++)
                {
                    positions[p] = new Vector3[count];
                    normals[p] = new Vector3[count];
                }
                var uv = new Vector2[count];
                for (int i = 0; i < count; i++)
                {
                    for (int p = 0; p < 6; p++)
                    {
                        positions[p][i] = ReadVector(reader);
                        normals[p][i] = ReadVector(reader);
                    }
                    uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                }
                var indices = new int[indexCount];
                for (int i = 0; i < indexCount; i++) indices[i] = reader.ReadInt32();
                var nails = new int[nailCount];
                for (int i = 0; i < nailCount; i++) nails[i] = reader.ReadInt32();
                rightMesh = CreateMesh(false, positions, normals, uv, indices, nails);
                leftMesh = CreateMesh(true, positions, normals, uv, indices, nails);
            }
        }

        private static Mesh CreateMesh(bool left, Vector3[][] positions, Vector3[][] normals, Vector2[] uv, int[] indices, int[] nails)
        {
            int count = uv.Length;
            var vertices = new Vector3[count];
            var baseNormals = new Vector3[count];
            var nailVertex = new bool[count];
            foreach (int index in nails) nailVertex[index] = true;
            for (int i = 0; i < count; i++)
            {
                vertices[i] = Mirror(positions[0][i], left);
                baseNormals[i] = Mirror(normals[0][i], left);
                if (nailVertex[i]) vertices[i] += baseNormals[i] * .00035f;
            }
            var triangles = (int[])indices.Clone();
            if (left)
                for (int i = 0; i < triangles.Length; i += 3)
                    (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);
            var mesh = new Mesh { name = left ? "Left grip" : "Right grip" };
            mesh.vertices = vertices;
            mesh.normals = baseNormals;
            mesh.uv = uv;
            var nailTriangles = (int[])nails.Clone();
            if (left)
                for (int i = 0; i < nailTriangles.Length; i += 3)
                    (nailTriangles[i + 1], nailTriangles[i + 2]) = (nailTriangles[i + 2], nailTriangles[i + 1]);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(triangles, 0);
            mesh.SetTriangles(nailTriangles, 1);
            mesh.RecalculateTangents();
            for (int p = 1; p < 6; p++)
            {
                var dv = new Vector3[count];
                var dn = new Vector3[count];
                for (int i = 0; i < count; i++)
                {
                    Vector3 posed = Mirror(positions[p][i], left);
                    if (nailVertex[i]) posed += Mirror(normals[p][i], left) * .00035f;
                    dv[i] = posed - vertices[i];
                    dn[i] = Mirror(normals[p][i], left) - baseNormals[i];
                }
                mesh.AddBlendShapeFrame(new[] { "Index", "Middle", "Ring", "Little", "Thumb" }[p - 1], 100f, dv, dn, null);
            }
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
