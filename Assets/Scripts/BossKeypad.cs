using UnityEngine;

namespace OfficeQuest
{
    // The original map exposes ten button colliders but no rendered input buffer.
    public sealed class BossKeypad
    {
        private readonly VrText display;
        private string digits = "";
        private float clearAt = -1;
        public bool Solved { get; private set; }
        public string Digits => digits;

        public BossKeypad(Transform panel)
        {
            // Use bounded world-space glyphs instead of TextMesh character sizes.
            display = VrText.Create(panel, new Vector3(0, -.022f, .075f), .075f, .018f,
                new Color(.48f, 1f, .39f), false, 1, false, false, true);
            display.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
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
            display.SetText(digits.PadRight(4, '-'));
            display.SetColor(clearAt >= 0 ? new Color(1f, .31f, .20f) : new Color(.48f, 1f, .39f));
        }
    }
}
