using UnityEngine;
using UnityEngine.Rendering;

namespace OfficeQuest
{
    // Short sleeves cover the open wrist boundary and extend towards the player.
    public static class SleeveVisual
    {
        private static Material jacket, shirt;
        private static Mesh rightJacket, leftJacket, rightShirt, leftShirt;

        public static Material Jacket { get { EnsureMaterials(); return jacket; } }
        public static Material Shirt { get { EnsureMaterials(); return shirt; } }

        private static void EnsureMaterials()
        {
            if (jacket != null) return;
            var shader = Resources.Load<Shader>("HandSkin");
            var weave = MakeWeave();
            jacket = Fabric(shader, weave, new Color(.13f, .17f, .21f), "Suit fabric");
            shirt = Fabric(shader, weave, new Color(.77f, .76f, .69f), "Shirt cuff");
            rightJacket = MakeMesh(false, false); leftJacket = MakeMesh(true, false);
            rightShirt = MakeMesh(false, true); leftShirt = MakeMesh(true, true);
        }

        public static void Attach(Transform parent, bool left)
        {
            EnsureMaterials();
            Add(parent, "Suit sleeve", left ? leftJacket : rightJacket, jacket);
            Add(parent, "Shirt cuff", left ? leftShirt : rightShirt, shirt);
        }

        private static void Add(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static Material Fabric(Shader shader, Texture texture, Color tint, string name)
        {
            var material = new Material(shader) { name = name };
            material.SetTexture("_MainTex", texture);
            material.SetColor("_Tint", tint);
            material.SetFloat("_Smoothness", .12f);
            return material;
        }

        private static Texture2D MakeWeave()
        {
            const int size = 128;
            var texture = new Texture2D(size, size, TextureFormat.RGB24, true) { name = "Woven fabric", wrapMode = TextureWrapMode.Repeat };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float thread = Mathf.Sin(x * Mathf.PI / 2) * Mathf.Cos(y * Mathf.PI / 2);
                int grain = ((x * 73 ^ y * 151) & 15) - 7;
                byte v = (byte)Mathf.Clamp(237 + Mathf.RoundToInt(thread * 9) + grain, 0, 255);
                pixels[y * size + x] = new Color32(v, v, v, 255);
            }
            texture.SetPixels32(pixels); texture.Apply(true, true);
            return texture;
        }

        private static Mesh MakeMesh(bool left, bool cuff)
        {
            const int sides = 32;
            Vector3 forward = new Vector3(0, .35f, .93675f);
            Vector3 across = new Vector3(0, .93675f, -.35f);
            Vector3 outside = Vector3.right;
            // Distance along the wrist, thickness and width in metres.
            float[] along = cuff ? new[] { -.073f, -.057f, -.047f, -.046f }
                : new[] { -.090f, -.084f, -.080f, -.073f, -.067f, -.066f };
            float[] thick = cuff ? new[] { .030f, .028f, .027f, .024f }
                : new[] { .033f, .032f, .032f, .031f, .031f, .028f };
            float[] wide = cuff ? new[] { .043f, .042f, .041f, .037f }
                : new[] { .046f, .045f, .044f, .044f, .044f, .041f };
            var vertices = new Vector3[along.Length * (sides + 1)];
            var uv = new Vector2[vertices.Length];
            var triangles = new int[(along.Length - 1) * sides * 6];
            for (int ring = 0; ring < along.Length; ring++)
            for (int s = 0; s <= sides; s++)
            {
                float angle = s * Mathf.PI * 2 / sides;
                Vector3 p = outside * .021f + forward * along[ring] +
                    outside * (Mathf.Cos(angle) * thick[ring]) + across * (Mathf.Sin(angle) * wide[ring]);
                if (left) p.x = -p.x;
                int i = ring * (sides + 1) + s;
                vertices[i] = p;
                uv[i] = new Vector2(s * 8f / sides, (along[ring] + .32f) * 45f);
                if (ring == along.Length - 1 || s == sides) continue;
                int j = (ring * sides + s) * 6, next = i + sides + 1;
                triangles[j] = i; triangles[j + 1] = left ? next : i + 1; triangles[j + 2] = left ? i + 1 : next;
                triangles[j + 3] = i + 1; triangles[j + 4] = left ? next : next + 1;
                triangles[j + 5] = left ? next + 1 : next;
            }
            var mesh = new Mesh { name = cuff ? "Shirt cuff" : "Suit sleeve" };
            mesh.vertices = vertices; mesh.uv = uv; mesh.triangles = triangles;
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
