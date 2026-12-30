using System;
using UnityEngine;

namespace OfficeQuest
{
    // Only explicitly selected, non-story props are made movable. The object
    // remains a Rigidbody throughout a grab and never becomes a hand child.
    [DefaultExecutionOrder(-20)]
    public sealed class PhysicsPickup : MonoBehaviour
    {
        private struct Link
        {
            public PhysicalHand hand;
            public Vector3 anchor;
            public Quaternion rotation;
        }

        private Rigidbody body;
        private Collider[] colliders;
        private Link first, second;
        private Vector3 initialPosition;
        private Quaternion initialRotation;
        private int rebasedFrame = -1;
        private bool initialized;

        public static void Install(GameObject map)
        {
            if (map == null) return;
            // One scan at scene creation, including streamed-out areas.
            foreach (var filter in map.GetComponentsInChildren<MeshFilter>(true))
            {
                string n = filter.name;
                if (!IsEligibleName(n)) continue;
                if (filter.sharedMesh == null || filter.GetComponent<Rigidbody>() != null ||
                    filter.GetComponent<PhysicsPickup>() != null ||
                    filter.GetComponentInParent<OfficeAction>() != null) continue;
                var renderer = filter.GetComponent<Renderer>();
                if (renderer == null) continue;
                if (!IsEligibleBounds(renderer.bounds)) continue;
                var pickup = filter.gameObject.AddComponent<PhysicsPickup>();
                pickup.Initialize(filter.sharedMesh.bounds, n);
            }
        }

        public static bool IsEligibleName(string name) =>
            name.StartsWith("prop_dynamic : coffee_mug_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("prop_dynamic : pencil", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("prop_dynamic : DuctTape", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("prop_dynamic : traincar_clipboard", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("prop_static : traincar_clipboard", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("prop_dynamic : box_office_", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("prop_dynamic : office_phone", StringComparison.OrdinalIgnoreCase) ||
            name.StartsWith("prop_dynamic : telephone_1970", StringComparison.OrdinalIgnoreCase);

        public static bool IsEligibleBounds(Bounds bounds)
        {
            Vector3 size = bounds.size;
            float longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            return longest >= .025f && longest <= .65f;
        }

        private void Initialize(Bounds bounds, string nameHint)
        {
            // Source meshes may use non-convex MeshColliders. Replace only
            // this small prop's own collider with a cheap local-space box.
            foreach (var c in GetComponents<Collider>()) { c.enabled = false; Destroy(c); }
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
            colliders = new Collider[] { box };
            body = gameObject.AddComponent<Rigidbody>();
            body.mass = nameHint.IndexOf("pencil", StringComparison.OrdinalIgnoreCase) >= 0 ? .025f :
                nameHint.IndexOf("clipboard", StringComparison.OrdinalIgnoreCase) >= 0 ? .65f :
                nameHint.IndexOf("DuctTape", StringComparison.OrdinalIgnoreCase) >= 0 ? .30f :
                nameHint.IndexOf("box_office", StringComparison.OrdinalIgnoreCase) >= 0 ? .85f :
                nameHint.IndexOf("phone", StringComparison.OrdinalIgnoreCase) >= 0 ? .55f :
                nameHint.IndexOf("telephone", StringComparison.OrdinalIgnoreCase) >= 0 ? .70f : .35f;
            body.isKinematic = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.maxAngularVelocity = 25;
            body.maxLinearVelocity = 7;
            body.maxDepenetrationVelocity = 2;
            body.solverIterations = 8;
            body.solverVelocityIterations = 3;
            initialPosition = transform.position;
            initialRotation = transform.rotation;
            initialized = true;
        }

        public void WakeOnContact(float speed)
        {
            if (!initialized || !body.isKinematic || speed < .35f) return;
            body.isKinematic = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        public bool CanGrab(PhysicalHand hand) => initialized && hand != null &&
            first.hand != hand && second.hand != hand && (first.hand == null || second.hand == null);

        public bool Attach(PhysicalHand hand)
        {
            if (!CanGrab(hand)) return false;
            Vector3 point = colliders[0].ClosestPoint(hand.PalmPosition);
            if ((point - hand.PalmPosition).sqrMagnitude > .10f * .10f) return false;
            if (first.hand != null && colliders[0] is BoxCollider box)
            {
                // A second hand grips the opposite side of larger props.
                Vector3 firstLocal = Quaternion.Inverse(body.rotation) * (first.hand.PalmPosition - body.position);
                Vector3 direction = (box.center - firstLocal).normalized;
                Vector3 local = box.center + Vector3.Scale(box.size * .5f, direction);
                Vector3 candidate = body.position + body.rotation * local;
                if ((candidate - hand.PalmPosition).sqrMagnitude < .14f * .14f) point = candidate;
            }
            var link = new Link
            {
                hand = hand,
                anchor = Quaternion.Inverse(body.rotation) * (point - body.position),
                rotation = Quaternion.Inverse(hand.PalmRotation) * body.rotation
            };
            if (first.hand == null) first = link; else second = link;
            body.isKinematic = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            hand.Ignore(colliders, true);
            return true;
        }

        public void Detach(PhysicalHand hand, bool throwObject)
        {
            if (hand == null) return;
            if (first.hand == hand) { first = second; second = default; }
            else if (second.hand == hand) second = default;
            else return;
            hand.RestoreCollisionWhenClear(colliders);
            if (throwObject && first.hand == null && body != null && !body.isKinematic)
            {
                // Preserve the simulation velocity, with a bounded contribution
                // from the hand at release for a responsive throw.
                body.linearVelocity = Vector3.ClampMagnitude(
                    Vector3.Lerp(body.linearVelocity, hand.PalmVelocity, .3f), 6f);
            }
        }

        private void FixedUpdate()
        {
            if (!initialized || first.hand == null || body.isKinematic) return;
            float dt = Time.fixedDeltaTime;
            DrivePoint(first, dt, second.hand != null ? .5f : 1f);
            if (second.hand != null) DrivePoint(second, dt, .5f);
            Quaternion target = first.hand.PalmRotation * first.rotation;
            if (second.hand != null)
                target = Quaternion.Slerp(target, second.hand.PalmRotation * second.rotation, .5f);
            Vector3 spin = first.hand.Body.angularVelocity;
            if (second.hand != null) spin = (spin + second.hand.Body.angularVelocity) * .5f;
            HandAnatomy.DriveRotation(body, target, spin, 24f, 3f, dt);
        }

        private void DrivePoint(Link link, float dt, float share)
        {
            Vector3 point = body.position + body.rotation * link.anchor;
            Vector3 acceleration = HandAnatomy.StableAcceleration(link.hand.PalmPosition - point,
                link.hand.PalmVelocity - body.GetPointVelocity(point), 32f, dt);
            Vector3 force = Vector3.ClampMagnitude(acceleration * body.mass, 85f) * share;
            body.AddForceAtPosition(force, point, ForceMode.Force);
        }

        public void Rebase(Pose from, Pose to)
        {
            if (rebasedFrame == Time.frameCount || body == null) return;
            rebasedFrame = Time.frameCount;
            Quaternion delta = to.rotation * Quaternion.Inverse(from.rotation);
            body.position = to.position + delta * (body.position - from.position);
            body.rotation = delta * body.rotation;
            body.linearVelocity = delta * body.linearVelocity;
            body.angularVelocity = delta * body.angularVelocity;
        }

        public void ResetPickup()
        {
            ClearLinks();
            if (body == null) return;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.isKinematic = true;
            body.position = initialPosition;
            body.rotation = initialRotation;
        }

        private void ClearLinks()
        {
            if (first.hand != null) { first.hand.Ignore(colliders, false); first.hand.Forget(this); }
            if (second.hand != null) { second.hand.Ignore(colliders, false); second.hand.Forget(this); }
            first = second = default;
        }

        private void OnDisable() { if (initialized) ClearLinks(); }
    }
}