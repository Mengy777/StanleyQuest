using System;
using UnityEngine;

namespace OfficeQuest
{
    // Compound finger contacts follow the same blend weights as the visible hand.
    // Joint positions are exported from the source hand skeleton in mesh space.
    public sealed class FingerContactRig
    {
        [Serializable] private sealed class Data { public Finger[] fingers; }
        [Serializable] private sealed class Finger { public string name; public Vector3[] open, closed; }
        private static Data data;
        private readonly Transform[,] segments;
        private readonly CapsuleCollider[,] capsules;
        private readonly bool left;
        private readonly float[] weights;
        private static readonly float[] Radii = { .008f, .0085f, .008f, .0065f, .009f };

        private FingerContactRig(Transform parent, bool isLeft, PhysicsMaterial material)
        {
            left = isLeft;
            int count = data.fingers.Length;
            segments = new Transform[count, 2];
            capsules = new CapsuleCollider[count, 2];
            weights = new float[count];
            for (int i = 0; i < count; i++)
            for (int j = 0; j < 2; j++)
            {
                var part = new GameObject(data.fingers[i].name + " contact " + j);
                part.layer = HandAnatomy.Layer;
                part.transform.SetParent(parent, false);
                segments[i, j] = part.transform;
                var capsule = part.AddComponent<CapsuleCollider>();
                capsule.direction = 1;
                capsule.radius = Radii[i];
                capsule.sharedMaterial = material;
                capsules[i, j] = capsule;
            }
            for (int i = 0; i < count; i++) weights[i] = -1;
            UpdatePose(.30f, 0, 0);
        }

        public static FingerContactRig Create(Transform parent, bool left, PhysicsMaterial material)
        {
            if (data == null)
            {
                var asset = Resources.Load<TextAsset>("Hands/FingerContacts");
                if (asset == null) return null;
                data = JsonUtility.FromJson<Data>(asset.text);
            }
            if (data?.fingers == null || data.fingers.Length != Radii.Length) return null;
            foreach (var finger in data.fingers)
                if (finger.open?.Length != 3 || finger.closed?.Length != 3) return null;
            return new FingerContactRig(parent, left, material);
        }

        private Vector3 WristPoint(Vector3 baked)
        {
            if (left) baked.x = -baked.x;
            return Quaternion.Inverse(HandAnatomy.GripToWristRotation) *
                (HandAnatomy.BakedToGrip * baked - HandAnatomy.WristInGrip(left));
        }

        public void UpdatePose(float grip, float trigger, float thumb)
        {
            for (int i = 0; i < data.fingers.Length; i++)
            {
                float w = i == 0 ? Mathf.Max(trigger, grip * .20f) :
                    i == 4 ? Mathf.Max(thumb, grip * .45f) : grip;
                if (Mathf.Abs(weights[i] - w) < .005f) continue;
                weights[i] = w;
                var finger = data.fingers[i];
                Vector3 a = WristPoint(Vector3.Lerp(finger.open[0], finger.closed[0], w));
                for (int j = 0; j < 2; j++)
                {
                    Vector3 b = WristPoint(Vector3.Lerp(finger.open[j + 1], finger.closed[j + 1], w));
                    Vector3 axis = b - a;
                    segments[i, j].localPosition = (a + b) * .5f;
                    segments[i, j].localRotation = axis.sqrMagnitude > .000001f
                        ? Quaternion.FromToRotation(Vector3.up, axis) : Quaternion.identity;
                    capsules[i, j].height = axis.magnitude + 2 * Radii[i];
                    a = b;
                }
            }
        }
    }
}
