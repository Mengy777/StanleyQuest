using UnityEngine;

namespace OfficeQuest
{
    // The beam appears only over an interactive target. The reticle has a stable angular size.
    public sealed class VrPointer
    {
        private readonly GameObject root;
        private readonly LineRenderer beam;
        private readonly Transform reticle;

        public VrPointer()
        {
            root = new GameObject("Interaction pointer");
            var material = new Material(Resources.Load<Shader>("VrPointer"));
            material.SetColor("_Color", new Color(1f, .85f, .38f, .92f));
            beam = root.AddComponent<LineRenderer>();
            beam.sharedMaterial = material;
            beam.useWorldSpace = true;
            beam.positionCount = 2;
            beam.startWidth = .0024f;
            beam.endWidth = .0014f;
            beam.startColor = new Color(1, 1, 1, .3f);
            beam.endColor = new Color(1, 1, 1, .8f);
            beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beam.receiveShadows = false;

            reticle = new GameObject("Target reticle").transform;
            reticle.SetParent(root.transform, false);
            const int segments = 32;
            var vertices = new Vector3[segments * 2];
            var colors = new Color[vertices.Length];
            var triangles = new int[segments * 6];
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                Vector3 direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                vertices[i * 2] = direction * .007f;
                vertices[i * 2 + 1] = direction * .0054f;
                int a = i * 2, b = ((i + 1) % segments) * 2, t = i * 6;
                triangles[t] = a; triangles[t + 1] = b; triangles[t + 2] = a + 1;
                triangles[t + 3] = b; triangles[t + 4] = b + 1; triangles[t + 5] = a + 1;
            }
            for (int i = 0; i < colors.Length; i++) colors[i] = Color.white;
            var mesh = new Mesh { name = "Target ring" };
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
            reticle.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            reticle.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            var dot = new GameObject("Center dot").transform;
            dot.SetParent(reticle, false);
            var disc = new Mesh { name = "Target dot" };
            var discVertices = new Vector3[segments + 1];
            var discColors = new Color[segments + 1];
            var discTriangles = new int[segments * 3];
            for (int i = 0; i < segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                discVertices[i] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0) * .002f;
                discColors[i] = Color.white;
                discTriangles[i * 3] = i; discTriangles[i * 3 + 1] = (i + 1) % segments;
                discTriangles[i * 3 + 2] = segments;
            }
            discColors[segments] = Color.white;
            disc.vertices = discVertices; disc.colors = discColors; disc.triangles = discTriangles;
            disc.RecalculateBounds();
            dot.gameObject.AddComponent<MeshFilter>().sharedMesh = disc;
            dot.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            Hide();
        }

        public void Show(Ray ray, Vector3 point, bool showBeam)
        {
            root.SetActive(true);
            beam.enabled = showBeam;
            beam.SetPosition(0, ray.origin + ray.direction * .08f);
            beam.SetPosition(1, point);
            float distance = Vector3.Distance(ray.origin, point);
            reticle.position = point - ray.direction * .012f;
            reticle.rotation = Quaternion.LookRotation(ray.direction);
            reticle.localScale = Vector3.one * Mathf.Clamp(distance, .7f, 4f);
        }

        public void Hide() => root.SetActive(false);

        public void Dispose()
        {
            root.SetActive(false);
            var material = beam.sharedMaterial;
            var meshes = root.GetComponentsInChildren<MeshFilter>(true);
            foreach (var mesh in meshes) Object.Destroy(mesh.sharedMesh);
            Object.Destroy(material);
            Object.Destroy(root);
        }
    }
}
