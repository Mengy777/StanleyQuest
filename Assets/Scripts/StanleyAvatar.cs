using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace OfficeQuest
{
    // The 2013 Stanley OBJ is skinned with a flat, explicitly driven rig.
    // Bone transforms represent deformation from the source bind pose.
    public sealed class StanleyAvatar : IDisposable
    {
        [Serializable] private sealed class BoneInfo { public string name; public Vector3 position; }
        [Serializable] private sealed class RigInfo { public BoneInfo[] bones; }
        private readonly Transform root;
        private readonly Transform[] bones;
        private readonly Vector3[] rest;
        private readonly Mesh mesh;
        private readonly Material bodyMaterial, faceMaterial;
        private readonly Quaternion[] handFrames = new Quaternion[2];
        private float scale;

        public static StanleyAvatar Create()
        {
            var rig = Resources.Load<TextAsset>("StanleyAvatar/StanleyRig");
            var data = Resources.Load<TextAsset>("StanleyAvatar/StanleyMesh");
            if (rig == null || data == null) return null;
            try { return new StanleyAvatar(JsonUtility.FromJson<RigInfo>(rig.text), data.bytes); }
            catch (Exception e) { Debug.LogError("[StanleyAvatar] " + e); return null; }
        }

        private StanleyAvatar(RigInfo info, byte[] data)
        {
            if (info?.bones == null || info.bones.Length != 41) throw new InvalidDataException("Invalid Stanley rig");
            rest = new Vector3[41]; bones = new Transform[41];
            root = new GameObject("Stanley original avatar").transform;
            for (int i = 0; i < bones.Length; i++)
            {
                rest[i] = info.bones[i].position;
                bones[i] = new GameObject(info.bones[i].name).transform;
                bones[i].SetParent(root, false);
                bones[i].localPosition = rest[i];
            }
            handFrames[0] = HandFrame(10, 14, 11, 17);
            handFrames[1] = HandFrame(23, 27, 24, 30);
            mesh = new Mesh { name = "Stanley original skinned mesh" };
            using (var reader = new BinaryReader(new MemoryStream(data)))
            {
                if (new string(reader.ReadChars(4)) != "STAV") throw new InvalidDataException("Invalid Stanley mesh");
                int count = reader.ReadInt32(), subs = reader.ReadInt32();
                if (count < 1 || count > 65535 || subs != 2) throw new InvalidDataException("Invalid mesh dimensions");
                var v = new Vector3[count]; var n = new Vector3[count];
                var uv = new Vector2[count]; var weights = new BoneWeight[count];
                for (int i = 0; i < count; i++)
                {
                    v[i] = ReadVector(reader); n[i] = ReadVector(reader);
                    uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                    var w = new BoneWeight {
                        weight0 = reader.ReadSingle(), weight1 = reader.ReadSingle(),
                        weight2 = reader.ReadSingle(), weight3 = reader.ReadSingle(),
                        boneIndex0 = reader.ReadInt32(), boneIndex1 = reader.ReadInt32(),
                        boneIndex2 = reader.ReadInt32(), boneIndex3 = reader.ReadInt32()
                    };
                    weights[i] = w;
                }
                mesh.vertices = v; mesh.normals = n; mesh.uv = uv; mesh.boneWeights = weights;
                var bind = new Matrix4x4[41];
                for (int i = 0; i < bind.Length; i++) bind[i] = Matrix4x4.Translate(-rest[i]);
                mesh.bindposes = bind; mesh.subMeshCount = subs;
                for (int s = 0; s < subs; s++)
                {
                    // The first index set excludes the head for first-person use.
                    // Reading the full set keeps the file format available for other views.
                    int[] firstPerson = ReadIndices(reader);
                    ReadIndices(reader);
                    mesh.SetTriangles(WithoutLegacyHands(firstPerson, weights, v), s, false);
                }
                mesh.RecalculateTangents(); mesh.RecalculateBounds();
            }
            var shader = Resources.Load<Shader>("HandSkin");
            bodyMaterial = new Material(shader) { name = "Stanley body" };
            bodyMaterial.SetTexture("_MainTex", Resources.Load<Texture2D>("StanleyAvatar/Body"));
            bodyMaterial.SetFloat("_Smoothness", .18f);
            faceMaterial = new Material(shader) { name = "Stanley face" };
            faceMaterial.SetTexture("_MainTex", Resources.Load<Texture2D>("StanleyAvatar/Face"));
            faceMaterial.SetTexture("_BumpMap", Resources.Load<Texture2D>("StanleyAvatar/FaceNormal"));
            faceMaterial.SetFloat("_Smoothness", .24f);
            bodyMaterial.SetTexture("_BumpMap", Resources.Load<Texture2D>("StanleyAvatar/BodyNormal"));
            var renderer = root.gameObject.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh; renderer.bones = bones; renderer.rootBone = root;
            renderer.sharedMaterials = new[] { bodyMaterial, faceMaterial };
            renderer.localBounds = new Bounds(new Vector3(0, .08f, .08f), Vector3.one * 3);
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            root.gameObject.SetActive(false);
        }

        private static int[] WithoutLegacyHands(int[] triangles, BoneWeight[] weights, Vector3[] vertices)
        {
            float HandWeight(BoneWeight w)
            {
                float Total(int i, float v) => (i >= 10 && i <= 19) || (i >= 23 && i <= 32) ? v : 0;
                return Total(w.boneIndex0, w.weight0) + Total(w.boneIndex1, w.weight1) +
                    Total(w.boneIndex2, w.weight2) + Total(w.boneIndex3, w.weight3);
            }
            var kept = new System.Collections.Generic.List<int>(triangles.Length);
            var seen = new System.Collections.Generic.HashSet<(Vector3Int, Vector3Int, Vector3Int)>();
            Vector3Int Point(int i) => Vector3Int.RoundToInt(vertices[i] * 100000f);
            int Compare(Vector3Int a, Vector3Int b) =>
                a.x != b.x ? a.x.CompareTo(b.x) : a.y != b.y ? a.y.CompareTo(b.y) : a.z.CompareTo(b.z);
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                if ((HandWeight(weights[a]) + HandWeight(weights[b]) + HandWeight(weights[c])) / 3f > .75f)
                    continue;
                var x = Point(a); var y = Point(b); var z = Point(c);
                if (Compare(x, y) > 0) (x, y) = (y, x);
                if (Compare(y, z) > 0) (y, z) = (z, y);
                if (Compare(x, y) > 0) (x, y) = (y, x);
                if (!seen.Add((x, y, z))) continue;
                kept.Add(a); kept.Add(b); kept.Add(c);
            }
            return kept.ToArray();
        }

        private static Vector3 ReadVector(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        private static int[] ReadIndices(BinaryReader r)
        {
            int count = r.ReadInt32(); var result = new int[count];
            for (int i = 0; i < count; i++) result[i] = checked((int)r.ReadUInt32());
            return result;
        }

        private Quaternion HandFrame(int wrist, int index, int middle, int thumb)
        {
            Vector3 forward = ((rest[index] + rest[middle]) * .5f - rest[wrist]).normalized;
            Vector3 up = Vector3.ProjectOnPlane(rest[thumb] - rest[middle], forward).normalized;
            return Quaternion.LookRotation(forward, up);
        }

        public void SetVisible(bool value)
        {
            if (root != null && root.gameObject.activeSelf != value) root.gameObject.SetActive(value);
        }

        public void Begin(Transform torso, float bodyScale)
        {
            scale = bodyScale;
            Quaternion rotation = torso.rotation;
            root.SetPositionAndRotation(torso.position + rotation * (new Vector3(0, -.72f, .032f) * scale), rotation);
            root.localScale = Vector3.one * scale;
            for (int i = 0; i < bones.Length; i++)
                bones[i].SetPositionAndRotation(root.TransformPoint(rest[i]), rotation);
        }

        private Quaternion Segment(int index, int child, Vector3 start, Vector3 end)
        {
            Quaternion baseRotation = root.rotation;
            Vector3 from = baseRotation * (rest[child] - rest[index]);
            Vector3 to = end - start;
            Quaternion delta = to.sqrMagnitude > .000001f
                ? Quaternion.FromToRotation(from, to) * baseRotation : baseRotation;
            bones[index].SetPositionAndRotation(start, delta);
            return delta;
        }

        public void Arm(bool left, Vector3 shoulder, Vector3 elbow, Transform wrist)
        {
            int upper = left ? 21 : 8, fore = left ? 22 : 9, hand = left ? 23 : 10;
            int clavicle = left ? 20 : 7;
            Vector3 shoulderRest = root.TransformPoint(rest[upper]);
            Vector3 clavicleRest = root.TransformPoint(rest[clavicle]);
            Vector3 follow = Vector3.ClampMagnitude(shoulder - shoulderRest, .12f * scale) * .65f;
            Vector3 clavicleEnd = shoulderRest + follow;
            Quaternion clavicleRotation = Quaternion.FromToRotation(
                shoulderRest - clavicleRest, clavicleEnd - clavicleRest) * root.rotation;
            bones[clavicle].SetPositionAndRotation(clavicleRest, clavicleRotation);
            Segment(upper, fore, shoulder, elbow);
            Quaternion foreRotation = Segment(fore, hand, elbow, wrist.position);
            Quaternion handRotation = wrist.rotation * Quaternion.Inverse(handFrames[left ? 1 : 0]);
            // Distribute the wrist roll through the forearm.
            Vector3 axis = (wrist.position - elbow).normalized;
            Vector3 a = Vector3.ProjectOnPlane(foreRotation * (handFrames[left ? 1 : 0] * Vector3.right), axis);
            Vector3 b = Vector3.ProjectOnPlane(handRotation * (handFrames[left ? 1 : 0] * Vector3.right), axis);
            if (a.sqrMagnitude > .001f && b.sqrMagnitude > .001f)
            {
                float angle = Vector3.SignedAngle(a, b, axis);
                bones[fore].rotation = Quaternion.AngleAxis(angle * .7f, axis) * foreRotation;
            }
            bones[hand].SetPositionAndRotation(wrist.position, handRotation);
            var pose = wrist.GetComponent<HandVisual>();
            float grip = pose != null ? pose.GripPose : .3f;
            float trigger = pose != null ? pose.TriggerPose : 0;
            float thumb = pose != null ? pose.ThumbPose : 0;
            int middle = left ? 24 : 11, index = left ? 27 : 14, thumbBone = left ? 30 : 17;
            Finger(middle, hand, 3, handFrames[left ? 1 : 0], left, 65f * grip);
            Finger(index, hand, 3, handFrames[left ? 1 : 0], left, 65f * Mathf.Max(grip, trigger));
            Finger(thumbBone, hand, 3, handFrames[left ? 1 : 0], left, 20f * Mathf.Max(grip, thumb));
        }

        private void Finger(int first, int parent, int count, Quaternion frame, bool left, float bend)
        {
            Vector3 axis = frame * Vector3.up;
            for (int j = 0; j < count; j++)
            {
                int i = first + j;
                Transform p = bones[parent];
                Quaternion parentDelta = p.rotation;
                Vector3 position = p.position + parentDelta * ((rest[i] - rest[parent]) * scale);
                float jointBend = bend * (j == 0 ? .82f : j == 1 ? 1f : .62f);
                Quaternion rotation = parentDelta * Quaternion.AngleAxis((left ? 1 : -1) * jointBend, axis);
                bones[i].SetPositionAndRotation(position, rotation);
                parent = i;
            }
        }

        public void Leg(bool left, Vector3 hip, Vector3 knee, Vector3 ankle, Quaternion foot)
        {
            int thigh = left ? 37 : 33, calf = left ? 38 : 34, shoe = left ? 39 : 35, toe = left ? 40 : 36;
            Segment(thigh, calf, hip, knee);
            Segment(calf, shoe, knee, ankle);
            bones[shoe].SetPositionAndRotation(ankle, foot);
            bones[toe].SetPositionAndRotation(ankle + foot * ((rest[toe] - rest[shoe]) * scale), foot);
        }

        public void RestArm(bool left)
        {
            int upper = left ? 21 : 8, fore = left ? 22 : 9, hand = left ? 23 : 10;
            Quaternion down = Quaternion.FromToRotation(root.rotation * (rest[fore] - rest[upper]), Vector3.down);
            Quaternion delta = down * root.rotation;
            Vector3 start = bones[upper].position;
            bones[upper].rotation = delta;
            bones[fore].SetPositionAndRotation(start + delta * ((rest[fore] - rest[upper]) * scale), delta);
            Vector3 wrist = bones[fore].position + delta * ((rest[hand] - rest[fore]) * scale);
            Quaternion handDelta = delta;
            bones[hand].SetPositionAndRotation(wrist, handDelta);
            int middle = left ? 24 : 11, index = left ? 27 : 14, thumb = left ? 30 : 17;
            Finger(middle, hand, 3, handFrames[left ? 1 : 0], left, 18);
            Finger(index, hand, 3, handFrames[left ? 1 : 0], left, 18);
            Finger(thumb, hand, 3, handFrames[left ? 1 : 0], left, 6);
        }

        public void Dispose()
        {
            Destroy(root != null ? root.gameObject : null); Destroy(mesh);
            Destroy(bodyMaterial); Destroy(faceMaterial);
        }
        private static void Destroy(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
