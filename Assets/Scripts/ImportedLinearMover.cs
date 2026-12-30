using System;
using UnityEngine;

namespace OfficeQuest
{
    // Source-driven sliding doors, platforms and moving scenery.
    public sealed class ImportedLinearMover : MonoBehaviour
    {
        public event Action<int> Output;
        private Vector3 closed, open;
        private float current, target, initial, speed, initialSpeed;
        private bool initialLock, locked, enabledForMotion;
        private Transform companion;
        private Vector3 companionAtClosed;

        // A separate glass mesh can share a moving panel without changing map paths.
        public void AttachCompanion(Transform item)
        {
            if (item == null) return;
            companion = item;
            companionAtClosed = transform.parent != null
                ? transform.parent.InverseTransformPoint(item.position) - (transform.localPosition - closed)
                : item.position - (transform.localPosition - closed);
        }

        private void UpdateCompanion()
        {
            if (companion == null) return;
            Vector3 point = companionAtClosed + transform.localPosition - closed;
            companion.position = transform.parent != null ? transform.parent.TransformPoint(point) : point;
        }

        public void Configure(MapLogicData.Entity spec, float mapScale)
        {
            closed = transform.localPosition;
            Vector3 direction = spec.moveDir;
            float distance = spec.distance;
            bool childSized = false;
            if (Mathf.Approximately(distance, 0))
            {
                var renderer = GetComponent<Renderer>();
                if (renderer != null)
                    distance = Vector3.Scale(direction, renderer.bounds.size / Mathf.Max(.001f, mapScale)).magnitude;
                if (distance == 0 && TryGetComponent<MeshFilter>(out var mesh) && mesh.sharedMesh != null)
                {
                    Bounds b = mesh.sharedMesh.bounds;
                    var world = new Bounds(transform.TransformPoint(b.center), Vector3.zero);
                    for (int x = -1; x <= 1; x += 2)
                        for (int y = -1; y <= 1; y += 2)
                            for (int z = -1; z <= 1; z += 2)
                                world.Encapsulate(transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3(x, y, z))));
                    distance = Vector3.Scale(direction, world.size / Mathf.Max(.001f, mapScale)).magnitude;
                }
                if (distance == 0 && direction.sqrMagnitude > .001f)
                {
                    // Some authored movers contain the visible mesh on child objects.
                    // Measure their extent along the motion axis in parent space.
                    float min = float.PositiveInfinity, max = float.NegativeInfinity;
                    Vector3 axis = direction.normalized;
                    foreach (var child in GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (child.sharedMesh == null) continue;
                        Bounds bounds = child.sharedMesh.bounds;
                        for (int x = -1; x <= 1; x += 2)
                            for (int y = -1; y <= 1; y += 2)
                                for (int z = -1; z <= 1; z += 2)
                                {
                                    Vector3 corner = child.transform.TransformPoint(bounds.center +
                                        Vector3.Scale(bounds.extents, new Vector3(x, y, z)));
                                    if (transform.parent != null) corner = transform.parent.InverseTransformPoint(corner);
                                    float projected = Vector3.Dot(corner, axis);
                                    min = Mathf.Min(min, projected); max = Mathf.Max(max, projected);
                                }
                    }
                    if (max > min && !float.IsInfinity(max))
                    { distance = max - min; childSized = true; }
                }
            }
            if (spec.worldToLocal) direction = transform.InverseTransformVector(direction) * mapScale;
            initial = Mathf.Clamp01(spec.startPos);
            // The exported transform is already at the authored start fraction.
            // Recover the closed endpoint before applying that fraction on reset.
            Vector3 travel = direction * (distance - spec.lip);
            closed -= travel * initial;
            open = closed + travel;
            initialLock = spec.locked;
            initialSpeed = Mathf.Max(0, spec.speed);
            if (childSized && spec.name == "bigdoor")
                initialSpeed *= (open - closed).magnitude;
            ResetMover();
        }

        public void ResetMover()
        {
            current = target = initial;
            locked = initialLock;
            speed = initialSpeed;
            enabledForMotion = true;
            transform.localPosition = Vector3.Lerp(closed, open, current);
            UpdateCompanion();
        }

        public void Input(int input, string parameter)
        {
            switch (input)
            {
                case 6: if (enabledForMotion && !locked) target = 1; break;
                case 7: if (enabledForMotion && !locked) target = 0; break;
                case 8: locked = true; break;
                case 9: locked = false; break;
                case 12: enabledForMotion = true; break;
                case 13: case 14: enabledForMotion = false; break;
                case 60:
                    if (float.TryParse(parameter, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float value)) speed = Mathf.Max(0, value / 100f);
                    break;
            }
        }

        public void Advance(float dt)
        {
            if (!enabledForMotion || speed <= 0 || Mathf.Approximately(current, target)) return;
            Vector3 destination = Vector3.Lerp(closed, open, target);
            transform.localPosition = Vector3.MoveTowards(transform.localPosition, destination, speed * Mathf.Max(0, dt));
            UpdateCompanion();
            Vector3 delta = open - closed;
            current = delta.sqrMagnitude > .000001f
                ? Mathf.Clamp01(Vector3.Dot(transform.localPosition - closed, delta) / delta.sqrMagnitude) : target;
            if (Vector3.SqrMagnitude(transform.localPosition - destination) < .000001f)
            {
                current = target;
                Output?.Invoke(target > .5f ? 42 : 43);
            }
        }
    }
}
