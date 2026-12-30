using UnityEngine;

namespace OfficeQuest
{
    // Inferred body contacts follow the same solved pose as the rendered avatar.
    // Each side ignores its own arm so the wrist can bend back towards the body.
    public sealed class AvatarCollision : MonoBehaviour
    {
        private sealed class Shape
        {
            public Rigidbody body;
            public CapsuleCollider collider;
            public Vector3 position;
            public Quaternion rotation;
            public float height;
            public bool active;
        }

        private readonly Shape[] shapes = new Shape[6];
        private bool initialized;
        private PhysicalHand leftHand, rightHand;

        public void Bind(PhysicalHand left, PhysicalHand right)
        {
            leftHand = left;
            rightHand = right;
            // The estimated avatar is a contact surface for hands only. It must
            // never block the character controller or push world objects.
            for (int layer = 0; layer < 32; layer++)
                Physics.IgnoreLayerCollision(HandAnatomy.AvatarLayer, layer, layer != HandAnatomy.Layer);
            for (int i = 0; i < shapes.Length; i++)
            {
                var part = new GameObject("Avatar contact " + i);
                part.layer = HandAnatomy.AvatarLayer;
                part.transform.SetParent(transform, false);
                var body = part.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                body.interpolation = RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                var capsule = part.AddComponent<CapsuleCollider>();
                capsule.direction = 1;
                capsule.enabled = false;
                shapes[i] = new Shape { body = body, collider = capsule };
            }
        }

        public void RefreshHand(PhysicalHand hand)
        {
            if (hand?.Shapes == null) return;
            int first = hand.IsLeft ? 2 : 4;
            for (int i = first; i < first + 2; i++)
            foreach (var shape in hand.Shapes)
                if (shape != null && shape.enabled && shape.gameObject.activeInHierarchy &&
                    shapes[i] != null && shapes[i].collider.enabled &&
                    !Physics.GetIgnoreCollision(shape, shapes[i].collider))
                    Physics.IgnoreCollision(shape, shapes[i].collider, true);
        }

        private void Pose(int index, Vector3 a, Vector3 b, float radius, bool active)
        {
            var shape = shapes[index];
            if (shape == null) return;
            shape.active = active;
            if (!active) return;
            Vector3 axis = b - a;
            shape.position = (a + b) * .5f;
            shape.rotation = axis.sqrMagnitude > .000001f
                ? Quaternion.FromToRotation(Vector3.up, axis.normalized) : Quaternion.identity;
            shape.height = axis.magnitude + radius * 2;
            shape.collider.radius = radius;
        }

        public void SetPose(Vector3 head, Vector3 forward, float scale,
            bool left, Vector3 ls, Vector3 le, Vector3 lw,
            bool right, Vector3 rs, Vector3 re, Vector3 rw)
        {
            Pose(0, head - Vector3.up * (.32f * scale) - forward * (.04f * scale),
                head - Vector3.up * (.68f * scale) - forward * (.04f * scale), .15f * scale, true);
            Pose(1, head - Vector3.up * (.08f * scale), head + Vector3.up * (.04f * scale), .095f * scale, true);
            Pose(2, ls, le, .062f * scale, left);
            Pose(3, le, Vector3.MoveTowards(lw, le, .09f * scale), .043f * scale, left);
            Pose(4, rs, re, .062f * scale, right);
            Pose(5, re, Vector3.MoveTowards(rw, re, .09f * scale), .043f * scale, right);
        }

        public void SetVisible(bool value)
        {
            if (value) return;
            initialized = false;
            foreach (var shape in shapes)
                if (shape != null) { shape.active = false; shape.collider.enabled = false; }
        }

        private void FixedUpdate()
        {
            bool activated = false;
            foreach (var shape in shapes)
            {
                if (shape == null) continue;
                if (shape.active && !shape.collider.enabled) activated = true;
                shape.collider.enabled = shape.active;
                if (!shape.active) continue;
                if (!initialized)
                {
                    shape.body.position = shape.position;
                    shape.body.rotation = shape.rotation;
                }
                else
                {
                    shape.body.MovePosition(shape.position);
                    shape.body.MoveRotation(shape.rotation);
                }
                shape.collider.height = shape.height;
            }
            // Unity discards pairwise ignores when colliders are disabled.
            if (activated)
            {
                RefreshHand(leftHand);
                RefreshHand(rightHand);
            }
            initialized = true;
        }
    }
}
