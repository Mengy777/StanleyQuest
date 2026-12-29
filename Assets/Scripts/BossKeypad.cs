using UnityEngine;
using UnityEngine.Rendering;

namespace OfficeQuest
{
    // The original map exposes ten button colliders but no rendered input buffer.
    public sealed class BossKeypad
    {
        private readonly TextMesh display;
        private string digits = "";
        private float clearAt = -1;
        public bool Solved { get; private set; }
        public string Digits => digits;

        public BossKeypad(Transform panel)
        {
            var obj = new GameObject("Keypad readout");
            obj.transform.SetParent(panel, false);
            obj.transform.localPosition = new Vector3(0, -.0215f, .075f);
            // TextMesh faces its local -Z. The keypad face points along -Y.
            obj.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            display = obj.AddComponent<TextMesh>();
            display.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            display.GetComponent<MeshRenderer>().sharedMaterial = display.font.material;
            display.fontSize = 64;
            display.characterSize = .021f;
            display.anchor = TextAnchor.MiddleCenter;
            display.alignment = TextAlignment.Center;
            display.color = new Color(.48f, 1f, .39f);
            display.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            display.GetComponent<MeshRenderer>().receiveShadows = false;
            Refresh();
        }

        public void Reset() { digits = ""; clearAt = -1; Solved = false; Refresh(); }

        // 0 means in progress, 1 accepted, -1 rejected.
        public int Press(int digit, float time)
        {
            if (Solved || digit < 0 || digit > 9) return 0;
            if (clearAt >= 0) { digits = ""; clearAt = -1; }
            digits += digit.ToString();
            if (digits.Length == 4)
            {
                Solved = digits == "2845";
                if (!Solved) clearAt = time + 1.25f;
                Refresh();
                return Solved ? 1 : -1;
            }
            Refresh();
            return 0;
        }

        public void Tick(float time)
        {
            if (clearAt >= 0 && time >= clearAt) { digits = ""; clearAt = -1; Refresh(); }
        }

        private void Refresh()
        {
            if (display == null) return;
            display.text = digits.PadRight(4, '-');
            display.color = clearAt >= 0 ? new Color(1f, .31f, .20f) : new Color(.48f, 1f, .39f);
        }
    }
}
