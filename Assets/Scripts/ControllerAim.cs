using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;

namespace OfficeQuest
{
    // OpenXR exposes separate grip and aim poses. Use the aim pose for pointing.
    public sealed class ControllerAim
    {
        private sealed class Binding
        {
            public XRController device;
            public Vector3Control position;
            public QuaternionControl rotation;
            public ButtonControl tracked;

            public void Bind(XRController next)
            {
                if (device == next) return;
                device = next;
                position = next?.TryGetChildControl<Vector3Control>("pointerPosition");
                rotation = next?.TryGetChildControl<QuaternionControl>("pointerRotation");
                tracked = next?.TryGetChildControl<ButtonControl>("isTracked");
            }
        }

        private readonly Binding left = new Binding();
        private readonly Binding right = new Binding();

        public Ray GetRay(bool isLeft, Transform rig, Transform grip, bool floorOrigin, float heightOffset = 0)
        {
            Binding binding = isLeft ? left : right;
            binding.Bind(isLeft ? XRController.leftHand : XRController.rightHand);
            if (binding.position != null && binding.rotation != null &&
                (binding.tracked == null || binding.tracked.isPressed))
            {
                Quaternion rotation = binding.rotation.ReadValue();
                if (rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w > .5f)
                {
                    Vector3 position = binding.position.ReadValue();
                    if (!floorOrigin) position += Vector3.up * 1.65f;
                    position += Vector3.up * heightOffset;
                    return new Ray(rig.TransformPoint(position), rig.rotation * rotation * Vector3.forward);
                }
            }
            // Some controller layouts expose only the grip pose.
            return new Ray(grip.TransformPoint(new Vector3(0, .02f, .045f)),
                grip.rotation * Quaternion.Euler(32, 0, 0) * Vector3.forward);
        }
    }
}
