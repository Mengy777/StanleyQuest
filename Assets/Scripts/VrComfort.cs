using UnityEngine;

namespace OfficeQuest
{
    // Screen-space edge shading never changes the tracked camera pose.
    public sealed class VrComfort
    {
        private GameObject overlay;
        private Material material;
        private float strength, fade;

        public VrComfort(Transform head)
        {
            var shader = Resources.Load<Shader>("ComfortVignette");
            if (head == null || shader == null) return;
            overlay = GameObject.CreatePrimitive(PrimitiveType.Quad);
            overlay.name = "VR comfort overlay";
            overlay.transform.SetParent(head, false);
            overlay.transform.localPosition = Vector3.forward * .3f;
            overlay.transform.localScale = Vector3.one;
            Object.Destroy(overlay.GetComponent<Collider>());
            material = new Material(shader);
            var renderer = overlay.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            overlay.SetActive(false);
        }

        public void Pulse() { fade = .85f; }

        public void Tick(float movement, float turnDegrees, int level, float dt)
        {
            if (overlay == null) return;
            float target = level == 0 ? 0 : (level == 1 ? .38f : .68f) *
                Mathf.Clamp01(Mathf.Max(movement, turnDegrees / 15f));
            strength = Mathf.MoveTowards(strength, target, dt * 2.5f);
            fade = Mathf.MoveTowards(fade, 0, dt * 2.8f);
            material.SetFloat("_Strength", strength);
            material.SetFloat("_Fade", fade);
            overlay.SetActive(strength > .001f || fade > .001f);
        }

        public void Hide() { if (overlay != null) overlay.SetActive(false); strength = fade = 0; }
        public void Dispose()
        {
            if (overlay != null) Object.Destroy(overlay);
            if (material != null) Object.Destroy(material);
        }
    }
}
