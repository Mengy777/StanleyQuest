using System;
using UnityEngine;

namespace OfficeQuest
{
    // Source transforms describe the closed pose. The authored spawn angle is
    // applied at runtime, and story inputs can move even a non-usable door.
    public sealed class ImportedHingedDoor : MonoBehaviour
    {
        [SerializeField] private float spawnAngle, openingAngle = 90f, speed = 120f;
        [SerializeField] private Vector3 axis = Vector3.up;
        [SerializeField] private bool initiallyLocked, usable = true, drawing = true;
        private Quaternion closedRotation;
        private Vector3 localAxis;
        private float angle, target;
        private bool initialized, locked, enabledForUse;
        public event Action<int> Output;
        public bool IsLocked => locked;
        public bool IsOpen => Mathf.Abs(target) > .01f;
        public float Angle => angle;
        public bool Usable => usable;

        public void Configure(MapLogicData.Entity spec)
        {
            spawnAngle = spec.spawnAngle;
            openingAngle = spec.openAngle;
            speed = Mathf.Max(1f, spec.speed);
            axis = spec.axis.sqrMagnitude > .01f ? spec.axis.normalized : Vector3.up;
            initiallyLocked = spec.locked;
            usable = spec.usable;
            drawing = spec.drawing;
        }

        private void Awake() => Initialize();

        public void Initialize()
        {
            if (initialized) return;
            initialized = true;
            closedRotation = transform.localRotation;
            localAxis = transform.parent != null ? transform.parent.InverseTransformDirection(axis) : axis;
            if (usable)
            {
                var action = GetComponent<OfficeAction>();
                if (action == null) action = gameObject.AddComponent<OfficeAction>();
                action.Configure("Use door", Use);
            }
            SetDrawing(drawing);
            ResetDoor();
        }

        private void Use()
        {
            if (!usable || !enabledForUse) return;
            if (locked) { Output?.Invoke(44); return; }
            if (!Mathf.Approximately(angle, target)) return;
            ApplyInput(IsOpen ? 7 : 6);
        }

        public void ApplyInput(int input)
        {
            Initialize();
            switch (input)
            {
                case 6:
                    if (locked || !enabledForUse) return;
                    if (!Mathf.Approximately(target, openingAngle))
                        OfficeSoundscape.PlayAt(transform.position, OfficeSoundscape.Effect.Door, .35f);
                    target = openingAngle; Output?.Invoke(40); break;
                case 7:
                    if (!Mathf.Approximately(target, 0))
                        OfficeSoundscape.PlayAt(transform.position, OfficeSoundscape.Effect.Door, .30f);
                    target = 0; Output?.Invoke(41); break;
                case 8: locked = true; break;
                case 9: locked = false; break;
                case 10: SetDrawing(true); break;
                case 11: SetDrawing(false); break;
                case 12: enabledForUse = true; break;
                case 13: enabledForUse = false; break;
                case 25:
                    if (!locked) ApplyInput(IsOpen ? 7 : 6);
                    break;
            }
        }

        private void SetDrawing(bool value)
        {
            var renderer = GetComponent<Renderer>();
            if (renderer != null) renderer.enabled = value;
            foreach (var collider in GetComponents<Collider>()) collider.enabled = value;
        }

        public void ResetDoor()
        {
            if (!initialized) { Initialize(); return; }
            locked = initiallyLocked;
            enabledForUse = true;
            angle = target = spawnAngle;
            SetDrawing(drawing);
            ApplyRotation();
        }

        private void ApplyRotation() =>
            transform.localRotation = Quaternion.AngleAxis(angle, localAxis) * closedRotation;

        public void Advance(float dt)
        {
            if (!initialized || Mathf.Approximately(angle, target)) return;
            angle = Mathf.MoveTowards(angle, target, speed * Mathf.Max(0, dt));
            ApplyRotation();
            if (Mathf.Approximately(angle, target)) Output?.Invoke(IsOpen ? 42 : 43);
        }

        private void Update() => Advance(Time.deltaTime);
    }
}
