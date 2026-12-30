using System;
using UnityEngine;

namespace OfficeQuest
{
    public sealed class OfficeAction : MonoBehaviour
    {
        public string Prompt { get; private set; }
        private Action action;

        public void Configure(string prompt, Action callback)
        {
            Prompt = prompt;
            action = callback;
        }

        public void InvokeAction()
        {
            if (action == null) return;
            OfficeSoundscape.PlayAt(transform.position, OfficeSoundscape.Effect.Button, .22f);
            action.Invoke();
        }
    }

    public sealed class SwingDoor : MonoBehaviour
    {
        private bool open;
        private float angle;
        private float velocity;
        public bool IsOpen => open;

        public void SetOpen(bool value) => open = value;

        private void Update()
        {
            angle = Mathf.SmoothDampAngle(angle, open ? -95f : 0f, ref velocity, 0.24f);
            transform.localRotation = Quaternion.Euler(0f, angle, 0f);
        }
    }
}
