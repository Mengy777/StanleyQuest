using UnityEngine;

namespace OfficeQuest
{
    public sealed class VrHud
    {
        private readonly GameObject subtitleRoot;
        private readonly VrText subtitle;

        public VrHud(Transform head)
        {
            var sub = new GameObject("Subtitle panel");
            sub.transform.SetParent(head, false);
            sub.transform.localPosition = new Vector3(0, -.49f, 2.1f);
            subtitleRoot = sub;
            VrSurface.Create(sub.transform, Vector3.zero, 1.42f, .19f, "142229DF");
            subtitle = VrText.Create(sub.transform, new Vector3(0, 0, -.01f), 1.32f, .125f,
                VrSurface.ColorOf("FFF1D8"), false, 2);
            Hide();
        }

        public void SetSubtitle(string text)
        {
            subtitle.SetText(text);
            subtitleRoot.SetActive(!string.IsNullOrEmpty(text));
        }

        public void Hide()
        {
            subtitleRoot.SetActive(false);
        }
    }
}
