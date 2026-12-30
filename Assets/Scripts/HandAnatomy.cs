using UnityEngine;

namespace OfficeQuest
{
    // Unity converts OpenXR -Z to its +Z. The OpenXR grip Z axis runs
    // from little finger to index finger, while the baked mesh uses Up
    // for that direction. Align those measured baker axes explicitly.
    public static class HandAnatomy
    {
        public const int Layer = 8;
        public const int AvatarLayer = 9;
        public const int RayMask = ~((1 << Layer) | (1 << AvatarLayer));
        private static readonly Vector3 BakedIndexDirection = new Vector3(0, .9367497f, -.35f).normalized;
        public static readonly Quaternion BakedToGrip = Quaternion.FromToRotation(BakedIndexDirection, Vector3.forward);
        public static readonly Quaternion GripToWristRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        public static Vector3 WristInGrip(bool left) => BakedToGrip *
            new Vector3(left ? -.024f : .024f, -.02013f, -.05388f);
        public static Vector3 PalmInWrist(bool left) => new Vector3(left ? .024f : -.024f, .002f, .060f);

        // Calibration is a rigid transform in the grip frame. It applies to
        // both position and rotation before the anatomical transform.
        public static Pose WristPose(Pose grip, HandCalibration calibration, bool left)
        {
            Quaternion correction = Quaternion.Euler(calibration.euler);
            Vector3 local = calibration.position + correction * WristInGrip(left);
            return new Pose(grip.position + grip.rotation * local,
                grip.rotation * correction * GripToWristRotation);
        }

        public static Vector3 AngularError(Quaternion target, Quaternion current)
        {
            Quaternion q = target * Quaternion.Inverse(current);
            if (q.w < 0) q = new Quaternion(-q.x, -q.y, -q.z, -q.w);
            Vector3 v = new Vector3(q.x, q.y, q.z);
            float n = v.magnitude;
            if (n < 0.000001f) return Vector3.zero;
            return v * (2f * Mathf.Atan2(n, Mathf.Clamp(q.w, -1, 1)) / n);
        }

        public static Vector3 StableAcceleration(Vector3 error, Vector3 velocityError, float frequency, float dt)
        {
            float k = frequency * frequency;
            float d = 2f * frequency;
            return (k * error + (d + k * dt) * velocityError) / (1f + d * dt + k * dt * dt);
        }

        public static void DrivePosition(Rigidbody body, Vector3 target, Vector3 targetVelocity,
            float frequency, float maxForce, float dt)
        {
            Vector3 acceleration = StableAcceleration(target - body.position,
                targetVelocity - body.linearVelocity, frequency, dt);
            body.AddForce(Vector3.ClampMagnitude(acceleration, maxForce / body.mass), ForceMode.Acceleration);
        }

        public static void DriveRotation(Rigidbody body, Quaternion target, Vector3 targetAngularVelocity,
            float frequency, float maxTorque, float dt)
        {
            Vector3 acceleration = StableAcceleration(AngularError(target, body.rotation),
                targetAngularVelocity - body.angularVelocity, frequency, dt);
            Quaternion inertiaFrame = body.rotation * body.inertiaTensorRotation;
            Vector3 local = Quaternion.Inverse(inertiaFrame) * acceleration;
            Vector3 torque = inertiaFrame * Vector3.Scale(body.inertiaTensor, local);
            body.AddTorque(Vector3.ClampMagnitude(torque, maxTorque), ForceMode.Force);
        }
    }

    [System.Serializable]
    public struct HandCalibration
    {
        public Vector3 position;
        public Vector3 euler;
    }
}
