using System.Collections;
using UnityEngine;
using UnityEngine.XR;

namespace OfficeQuest
{
    // The tracked grip is a target only. The unparented Rigidbody is the
    // authoritative wrist pose for rendering, IK and object interaction.
    [DefaultExecutionOrder(-40)]
    public sealed class PhysicalHand : MonoBehaviour
    {
        private const float Mass = .55f, MaxForce = 145f, MaxTorque = 4f;
        private Rigidbody body;
        private HandVisual visual;
        private FingerContactRig fingerContacts;
        private Collider[] shapes;
        private bool left, tracking, hasTarget, restoreInterpolation;
        private Pose target, previousTarget;
        private Vector3 targetVelocity, targetAngularVelocity;
        private float previousSampleTime, nextFeedback;
        private CharacterController playerCollider;
        private PhysicalHand otherHand;
        private PhysicsPickup held;
        private AudioSource audioSource;
        private static AudioClip contactClip;
        private static PhysicsMaterial handMaterial;
        private readonly Collider[] candidates = new Collider[24];
        private readonly Collider[][] pendingRestore = new Collider[4][];

        public Transform Wrist => body != null ? body.transform : null;
        public bool Tracked => tracking && hasTarget;
        public Vector3 PalmPosition => body.position + body.rotation * HandAnatomy.PalmInWrist(left);
        public Quaternion PalmRotation => body.rotation;
        public Vector3 PalmVelocity => body.GetPointVelocity(PalmPosition);
        public Rigidbody Body => body;
        public Collider[] Shapes => shapes;
        public bool IsLeft => left;
        public PhysicsPickup Held => held;
        public AvatarCollision AvatarContacts { get; set; }
        public void SetEmbodied(bool value) => visual?.SetEmbodied(value);

        public void Initialize(bool isLeft, CharacterController player)
        {
            left = isLeft;
            playerCollider = player;
            var proxy = new GameObject(left ? "Left physical wrist" : "Right physical wrist");
            proxy.layer = HandAnatomy.Layer;
            body = proxy.AddComponent<Rigidbody>();
            body.mass = Mass;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.maxAngularVelocity = 35f;
            body.maxLinearVelocity = 8f;
            body.maxDepenetrationVelocity = 2f;
            body.solverIterations = 8;
            body.solverVelocityIterations = 3;
            float side = left ? -1f : 1f;
            AddBox(proxy.transform, new Vector3(-side * .024f, .002f, .057f), new Vector3(.046f, .068f, .082f));
            AddCapsule(proxy.transform, new Vector3(-side * .012f, 0, .012f), .022f, .059f);
            fingerContacts = FingerContactRig.Create(proxy.transform, left, Material());
            if (fingerContacts == null)
            {
                AddCapsule(proxy.transform, new Vector3(-side * .025f, .002f, .117f), .025f, .073f);
                AddCapsule(proxy.transform, new Vector3(-side * .038f, .047f, .073f), .013f, .046f);
            }
            shapes = proxy.GetComponentsInChildren<Collider>();
            foreach (var shape in shapes)
            {
                shape.sharedMaterial = Material();
                if (playerCollider != null) Physics.IgnoreCollision(shape, playerCollider, true);
            }
            visual = proxy.AddComponent<HandVisual>();
            visual.Initialize(left);
            visual.SetWristFrame(left);
            var contact = proxy.AddComponent<HandContact>();
            contact.owner = this;
            audioSource = proxy.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 1;
            audioSource.minDistance = .12f;
            audioSource.maxDistance = 2f;
            audioSource.volume = .22f;
            if (contactClip == null) contactClip = MakeContactClip();
            proxy.SetActive(false);
        }

        private static PhysicsMaterial Material()
        {
            if (handMaterial == null)
                handMaterial = new PhysicsMaterial("Hand contact")
                {
                    dynamicFriction = .45f, staticFriction = .55f, bounciness = 0,
                    frictionCombine = PhysicsMaterialCombine.Average,
                    bounceCombine = PhysicsMaterialCombine.Minimum
                };
            return handMaterial;
        }

        private static void AddBox(Transform parent, Vector3 center, Vector3 size)
        {
            var part = new GameObject("Palm contact");
            part.layer = HandAnatomy.Layer;
            part.transform.SetParent(parent, false);
            var collider = part.AddComponent<BoxCollider>();
            collider.center = center;
            collider.size = size;
        }

        private static void AddCapsule(Transform parent, Vector3 center, float radius, float height)
        {
            var part = new GameObject("Hand contact");
            part.layer = HandAnatomy.Layer;
            part.transform.SetParent(parent, false);
            var collider = part.AddComponent<CapsuleCollider>();
            collider.direction = 2;
            collider.center = center;
            collider.radius = radius;
            collider.height = height;
        }

        public void IgnoreOther(PhysicalHand other)
        {
            otherHand = other;
            RefreshIgnores();
        }

        private void RefreshIgnores()
        {
            if (body == null || !body.gameObject.activeInHierarchy) return;
            AvatarContacts?.RefreshHand(this);
            foreach (var a in shapes)
            {
                if (playerCollider != null) Physics.IgnoreCollision(a, playerCollider, true);
                if (otherHand == null || otherHand.body == null || !otherHand.body.gameObject.activeInHierarchy) continue;
                foreach (var b in otherHand.shapes) Physics.IgnoreCollision(a, b, true);
            }
        }

        public void SetTracking(bool valid, Pose grip, HandCalibration calibration,
            float gripValue, float trigger, bool thumb, Vector3 shoulder, float reach)
        {
            if (!valid || !Finite(grip.position) || !Finite(grip.rotation))
            {
                Suspend();
                return;
            }
            tracking = true;
            Pose next = HandAnatomy.WristPose(grip, calibration, left);
            // Shoulder estimate permits clavicle motion but prevents an
            // unreachable controller pose from stretching the avatar.
            next.position = shoulder + Vector3.ClampMagnitude(next.position - shoulder, reach);
            float now = Time.unscaledTime;
            // A new tracking origin or a resumed session can leave the simulated
            // body far away. Never drive an arm across the world to catch up.
            if (hasTarget && (Vector3.Distance(body.position, shoulder) > reach + .16f ||
                Vector3.Distance(next.position, previousTarget.position) > .75f))
            {
                Suspend();
                tracking = true;
            }
            if (!hasTarget)
            {
                target = previousTarget = next;
                targetVelocity = targetAngularVelocity = Vector3.zero;
                previousSampleTime = now;
                // Do not reappear inside a wall after a tracking interruption.
                if (!ClearAt(next)) return;
                PlaceAt(next);
                RefreshIgnores();
                hasTarget = true;
            }
            else
            {
                float dt = Mathf.Max(now - previousSampleTime, .001f);
                targetVelocity = Vector3.ClampMagnitude((next.position - previousTarget.position) / dt, 6f);
                targetAngularVelocity = Vector3.ClampMagnitude(
                    HandAnatomy.AngularError(next.rotation, previousTarget.rotation) / dt, 25f);
                target = previousTarget = next;
                previousSampleTime = now;
            }
            visual.SetPose(gripValue, trigger, thumb);
            if (gripValue <= .45f)
            {
                Release(true);
            }
            else if (gripValue >= .72f)
            {
                if (held == null) TryGrab();
            }
        }

        private static bool Finite(Vector3 v) =>
            !float.IsNaN(v.x) && !float.IsNaN(v.y) && !float.IsNaN(v.z) &&
            !float.IsInfinity(v.x) && !float.IsInfinity(v.y) && !float.IsInfinity(v.z);

        private static bool Finite(Quaternion q) =>
            Finite(new Vector3(q.x, q.y, q.z)) && !float.IsNaN(q.w) && !float.IsInfinity(q.w) &&
            q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w > .5f;

        private void PlaceAt(Pose pose)
        {
            // Interpolation can retain the origin's previous physics pose when
            // an inactive body is enabled. Seed both Transform and Rigidbody.
            body.interpolation = RigidbodyInterpolation.None;
            body.transform.SetPositionAndRotation(pose.position, pose.rotation);
            body.gameObject.SetActive(true);
            body.position = pose.position;
            body.rotation = pose.rotation;
            body.transform.SetPositionAndRotation(pose.position, pose.rotation);
            body.linearVelocity = body.angularVelocity = Vector3.zero;
            restoreInterpolation = true;
        }

        // The latest OpenXR sample is used by the next physics step. Rendering
        // and IK still use the simulated wrist, including its contacts.
        public void SampleBeforeRender(Pose grip, HandCalibration calibration, Vector3 shoulder, float reach)
        {
            if (!Tracked || !Finite(grip.position) || !Finite(grip.rotation)) return;
            Pose next = HandAnatomy.WristPose(grip, calibration, left);
            next.position = shoulder + Vector3.ClampMagnitude(next.position - shoulder, reach);
            target = next;
        }

        public OfficeAction NearbyAction(out Vector3 point)
        {
            point = PalmPosition;
            if (!Tracked) return null;
            int count = Physics.OverlapSphereNonAlloc(PalmPosition, .075f, candidates,
                HandAnatomy.RayMask, QueryTriggerInteraction.Ignore);
            OfficeAction best = null;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var collider = candidates[i];
                var action = collider.GetComponentInParent<OfficeAction>();
                if (action == null) continue;
                Vector3 closest = collider.ClosestPoint(PalmPosition);
                float distance = (closest - PalmPosition).sqrMagnitude;
                if (distance < bestDistance) { best = action; bestDistance = distance; point = closest; }
            }
            return best;
        }

        public void InteractionFeedback() => Feedback(.28f, .035f, false);

        private bool ClearAt(Pose wrist)
        {
            Vector3 center = wrist.position + wrist.rotation * HandAnatomy.PalmInWrist(left);
            int count = Physics.OverlapSphereNonAlloc(center, .045f, candidates,
                HandAnatomy.RayMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (candidates[i] != playerCollider) return false;
            return true;
        }

        private void FixedUpdate()
        {
            if (!tracking || !hasTarget || body == null || !body.gameObject.activeSelf) return;
            if (restoreInterpolation)
            {
                body.interpolation = RigidbodyInterpolation.Interpolate;
                restoreInterpolation = false;
            }
            float dt = Time.fixedDeltaTime;
            if (visual != null) fingerContacts?.UpdatePose(visual.GripPose, visual.TriggerPose, visual.ThumbPose);
            RestoreClearCollisions();
            HandAnatomy.DrivePosition(body, target.position, targetVelocity, 42f, MaxForce, dt);
            HandAnatomy.DriveRotation(body, target.rotation, targetAngularVelocity, 40f, MaxTorque, dt);
        }

        public void Suspend()
        {
            if (!tracking && !hasTarget) return;
            tracking = hasTarget = false;
            Release(false);
            for (int i = 0; i < pendingRestore.Length; i++)
            {
                if (pendingRestore[i] == null) continue;
                Ignore(pendingRestore[i], false);
                pendingRestore[i] = null;
            }
            if (body != null) body.gameObject.SetActive(false);
        }

        // Called for a snap turn or a discontinuous origin move. Ordinary
        // locomotion remains subject to the physical drive and contacts.
        public void Rebase(Pose from, Pose to, bool teleport)
        {
            if (!hasTarget || body == null) return;
            Quaternion delta = to.rotation * Quaternion.Inverse(from.rotation);
            Vector3 Map(Vector3 p) => to.position + delta * (p - from.position);
            if (held != null)
            {
                if (teleport) Release(false);
                else held.Rebase(from, to);
            }
            Vector3 velocity = delta * body.linearVelocity;
            Vector3 angularVelocity = delta * body.angularVelocity;
            var rebased = new Pose(Map(body.position), delta * body.rotation);
            PlaceAt(rebased);
            body.linearVelocity = velocity;
            body.angularVelocity = angularVelocity;
            target = new Pose(Map(target.position), delta * target.rotation);
            previousTarget = new Pose(Map(previousTarget.position), delta * previousTarget.rotation);
            targetVelocity = delta * targetVelocity;
            targetAngularVelocity = delta * targetAngularVelocity;
        }

        private void TryGrab()
        {
            int count = Physics.OverlapSphereNonAlloc(PalmPosition, .135f, candidates,
                HandAnatomy.RayMask, QueryTriggerInteraction.Ignore);
            PhysicsPickup best = null;
            float distance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                Collider c = candidates[i];
                var pickup = c.GetComponentInParent<PhysicsPickup>();
                if (pickup == null || !pickup.CanGrab(this)) continue;
                float d = (c.ClosestPoint(PalmPosition) - PalmPosition).sqrMagnitude;
                if (d < distance) { distance = d; best = pickup; }
            }
            if (best != null && best.Attach(this))
            {
                held = best;
                Feedback(.28f, .035f, false);
            }
        }

        public void Release(bool throwObject)
        {
            if (held == null) return;
            var previous = held;
            held = null;
            previous.Detach(this, throwObject);
        }

        public void Forget(PhysicsPickup pickup)
        {
            if (held == pickup) held = null;
        }

        public void Ignore(Collider[] others, bool ignore)
        {
            if (shapes == null) return;
            foreach (var a in shapes)
            foreach (var b in others)
                if (a != null && b != null) Physics.IgnoreCollision(a, b, ignore);
        }

        public void RestoreCollisionWhenClear(Collider[] others)
        {
            for (int i = 0; i < pendingRestore.Length; i++)
            {
                if (pendingRestore[i] == others) return;
                if (pendingRestore[i] != null) continue;
                pendingRestore[i] = others;
                return;
            }
            Ignore(others, false);
        }

        private void RestoreClearCollisions()
        {
            for (int i = 0; i < pendingRestore.Length; i++)
            {
                Collider[] others = pendingRestore[i];
                if (others == null) continue;
                bool overlapping = false;
                foreach (var a in shapes)
                foreach (var b in others)
                {
                    if (a == null || b == null || !b.enabled || !b.gameObject.activeInHierarchy) continue;
                    if (Physics.ComputePenetration(a, a.transform.position, a.transform.rotation,
                        b, b.transform.position, b.transform.rotation, out Vector3 _, out float _))
                        overlapping = true;
                }
                if (overlapping) continue;
                Ignore(others, false);
                pendingRestore[i] = null;
            }
        }

        public void Contact(Collision collision)
        {
            if (!tracking || collision == null) return;
            float speed = collision.relativeVelocity.magnitude;
            var pickup = collision.collider.GetComponentInParent<PhysicsPickup>();
            if (pickup != null) pickup.WakeOnContact(speed);
            if (speed > .18f) Feedback(Mathf.Clamp(speed * .16f, .08f, .65f), .025f, true);
        }

        private void Feedback(float amplitude, float duration, bool sound)
        {
            if (Time.unscaledTime < nextFeedback) return;
            nextFeedback = Time.unscaledTime + .07f;
            var device = InputDevices.GetDeviceAtXRNode(left ? XRNode.LeftHand : XRNode.RightHand);
            if (device.isValid) device.SendHapticImpulse(0, amplitude, duration);
            if (sound && audioSource != null && contactClip != null)
                audioSource.PlayOneShot(contactClip, amplitude);
        }

        private static AudioClip MakeContactClip()
        {
            const int rate = 24000, count = 1100;
            var samples = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)rate;
                samples[i] = .35f * Mathf.Sin(2 * Mathf.PI * 165 * t) * Mathf.Exp(-t * 110f);
            }
            var clip = AudioClip.Create("Hand contact", count, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void OnDestroy()
        {
            Release(false);
            if (body != null) Destroy(body.gameObject);
        }
    }

    public sealed class HandContact : MonoBehaviour
    {
        public PhysicalHand owner;
        private void OnCollisionEnter(Collision collision) { if (owner != null) owner.Contact(collision); }
    }
}
