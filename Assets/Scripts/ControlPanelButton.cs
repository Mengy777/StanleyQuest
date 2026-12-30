using UnityEngine;
using UnityEngine.Rendering;

namespace OfficeQuest
{
    // Source brush buttons contain a collision mesh with the renderer disabled.
    // Give the interactive caps a visible surface while retaining that collider.
    public sealed class ControlPanelButton : MonoBehaviour
    {
        private static Material capMaterial, rimMaterial;
        private Transform cap;
        private float travel;
        private float releaseAt;

        public static ControlPanelButton Create(Transform target)
        {
            var collider = target.GetComponent<MeshCollider>();
            if (collider == null || collider.sharedMesh == null) return null;
            var button = target.gameObject.AddComponent<ControlPanelButton>();
            button.Build(collider.sharedMesh);
            return button;
        }

        private static Material Surface(Color color)
        {
            var material = new Material(Resources.Load<Shader>("MapSurface"));
            material.SetColor("_Color", color);
            material.SetFloat("_Emission", .08f);
            return material;
        }

        private void Build(Mesh mesh)
        {
            if (capMaterial == null)
            {
                capMaterial = Surface(new Color(.78f, .24f, .10f));
                rimMaterial = Surface(new Color(.16f, .19f, .20f));
            }
            Part("Button surround", mesh, rimMaterial, new Vector3(1.18f, 1.18f, .75f), -.012f);
            cap = Part("Moving button cap", mesh, capMaterial, new Vector3(.88f, .88f, .72f), .018f);
        }

        private Transform Part(string name, Mesh mesh, Material material, Vector3 scale, float z)
        {
            var part = new GameObject(name);
            part.transform.SetParent(transform, false);
            part.transform.localPosition = Vector3.forward * z;
            part.transform.localScale = scale;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return part.transform;
        }

        public void Press()
        {
            releaseAt = Time.unscaledTime + .18f;
        }

        private void Update()
        {
            if (cap == null) return;
            travel = Mathf.MoveTowards(travel, Time.unscaledTime < releaseAt ? 1 : 0, Time.unscaledDeltaTime * 12);
            cap.localPosition = Vector3.forward * Mathf.Lerp(.018f, -.012f, travel);
        }
    }
}
