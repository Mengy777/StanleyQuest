using UnityEngine;

namespace OfficeQuest
{
    public static class FreedomSky
    {
        public static Material Create()
        {
            var shader = Resources.Load<Shader>("FreedomSky");
            return shader != null ? new Material(shader) : null;
        }
    }

    // A head-locked closing screen after the Freedom route's final narration.
    public sealed class VrEnding
    {
        private readonly GameObject root, labels;
        private readonly Material material;
        private float elapsed;
        public bool Ready => elapsed >= 2f;

        public VrEnding(Transform head)
        {
            root = new GameObject("Freedom ending");
            root.transform.SetParent(head, false);
            var panel = VrSurface.Create(root.transform, Vector3.forward * .5f, 20, 20, "000000", 90);
            material = new Material(panel.sharedMaterial);
            panel.sharedMaterial = material;
            material.SetColor("_Color", new Color(0, 0, 0, 0));
            labels = new GameObject("Ending labels");
            labels.transform.SetParent(root.transform, false);
            var title = VrText.Create(labels.transform, new Vector3(0, .12f, 2), 2.2f, .25f, Color.white);
            title.SetText("Маршрут свободы завершён");
            var prompt = VrText.Create(labels.transform, new Vector3(0, -.2f, 2), 2.2f, .18f, Color.white);
            prompt.SetText("Триггер — начать заново");
            labels.SetActive(false);
        }

        public void Tick(float dt)
        {
            elapsed += Mathf.Max(0, dt);
            material.SetColor("_Color", new Color(0, 0, 0, Mathf.Clamp01(elapsed / 1.5f)));
            if (Ready && !labels.activeSelf) labels.SetActive(true);
        }

        public void Dispose()
        {
            if (root != null) Object.Destroy(root);
            if (material != null) Object.Destroy(material);
        }
    }
}
