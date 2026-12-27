using UnityEngine;

namespace OfficeQuest
{
    [RequireComponent(typeof(OfficeAction))]
    public sealed class ImportedHingedDoor : MonoBehaviour
    {
        [SerializeField] private float openingAngle = 95f;
        private Quaternion closedRotation;
        private float angle;
        private float velocity;
        private bool open;
        public event System.Action Opened;

        public void SetOpeningAngle(float value) { openingAngle = value; }

        private void Awake()
        {
            closedRotation = transform.localRotation;
            GetComponent<OfficeAction>().Configure("Open / close door", Toggle);
        }

        private void Toggle()
        {
            open = !open;
            if (open) Opened?.Invoke();
        }

        public void ResetDoor()
        {
            open = false;
            angle = 0f;
            velocity = 0f;
            transform.localRotation = closedRotation;
        }

        private void Update()
        {
            angle = Mathf.SmoothDamp(angle, open ? openingAngle : 0f, ref velocity, 0.25f);
            Vector3 up = transform.parent != null ? transform.parent.InverseTransformDirection(Vector3.up) : Vector3.up;
            transform.localRotation = Quaternion.AngleAxis(angle, up) * closedRotation;
        }
    }
}
