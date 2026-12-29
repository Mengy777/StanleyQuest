using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace OfficeQuest
{
    // Glyph metrics are converted to metres so text has a predictable VR size.
    public sealed class VrText : MonoBehaviour
    {
        private const int FontSize = 64;
        private static readonly Dictionary<Font, Material> glyphMaterials = new Dictionary<Font, Material>();
        private static readonly Dictionary<Font, Material> worldGlyphMaterials = new Dictionary<Font, Material>();
        private static readonly HashSet<Font> preparedFonts = new HashSet<Font>();
        private Font font;
        private Mesh mesh;
        private MeshRenderer meshRenderer;
        private float width, height;
        private bool leftAligned, dirty, autoWrap;
        private bool displayFont;
        private int maxLines;
        private Color color;
        private string value = "";

        public static VrText Create(Transform parent, Vector3 position, float width, float height,
            Color color, bool leftAligned = false, int maxLines = 1, bool autoWrap = true, bool displayFont = false, bool world = false)
        {
            var obj = new GameObject("VR text");
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            var text = obj.AddComponent<VrText>();
            text.font = displayFont ? Resources.Load<Font>("Fonts/LeagueGothic-Regular") : null;
            if (text.font == null) text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            PrepareFont(text.font);
            text.width = width;
            text.height = height;
            text.color = color;
            text.leftAligned = leftAligned;
            text.maxLines = Mathf.Max(1, maxLines);
            text.autoWrap = autoWrap;
            text.displayFont = displayFont && text.font != null;
            text.mesh = new Mesh { name = "VR glyphs" };
            obj.AddComponent<MeshFilter>().sharedMesh = text.mesh;
            text.meshRenderer = obj.AddComponent<MeshRenderer>();
            var materials = world ? worldGlyphMaterials : glyphMaterials;
            if (!materials.TryGetValue(text.font, out Material glyphMaterial) || glyphMaterial == null)
            {
                glyphMaterial = new Material(Resources.Load<Shader>(world ? "VrWorldGlyph" : "VrGlyph"));
                glyphMaterial.hideFlags = HideFlags.HideAndDontSave;
                materials[text.font] = glyphMaterial;
            }
            glyphMaterial.mainTexture = text.font.material.mainTexture;
            text.meshRenderer.sharedMaterial = glyphMaterial;
            text.meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            text.meshRenderer.receiveShadows = false;
            return text;
        }

        public void SetText(string text)
        {
            text = text ?? "";
            if (value == text) return;
            value = text;
            dirty = true;
        }

        public void SetColor(Color next)
        {
            if (color == next) return;
            color = next;
            dirty = true;
        }

        public void BuildNow() { if (dirty && font != null && mesh != null) Rebuild(); }

        private static void PrepareFont(Font target)
        {
            if (target == null || preparedFonts.Contains(target)) return;
            var characters = new StringBuilder();
            for (int i = 32; i <= 126; i++) characters.Append((char)i);
            for (int i = 160; i <= 255; i++) characters.Append((char)i);
            for (int i = 0x400; i <= 0x45f; i++) characters.Append((char)i);
            target.RequestCharactersInTexture(characters.ToString(), FontSize, FontStyle.Normal);
            preparedFonts.Add(target);
        }

        private void OnEnable() => Font.textureRebuilt += FontRebuilt;
        private void OnDisable() => Font.textureRebuilt -= FontRebuilt;
        private void OnDestroy()
        {
            if (mesh == null) return;
            if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
        }
        private void FontRebuilt(Font rebuilt) { if (rebuilt == font) dirty = true; }
        private void LateUpdate() { if (dirty && font != null && mesh != null) Rebuild(); }

        private float Measure(string line)
        {
            float result = 0;
            foreach (char c in line)
                if (font.GetCharacterInfo(c, out CharacterInfo info, FontSize, FontStyle.Normal)) result += info.advance;
            return result;
        }

        private void Rebuild()
        {
            dirty = false;
            if (value.Length == 0) { mesh.Clear(); return; }
            PrepareFont(font);
            var lines = new List<string>();
            float limit = Mathf.Max(1, width / height) * FontSize * 0.82f * maxLines;
            foreach (string paragraph in value.Split('\n'))
            {
                string line = "";
                foreach (string word in paragraph.Split(' '))
                {
                    string candidate = line.Length == 0 ? word : line + " " + word;
                    if (autoWrap && line.Length > 0 && Measure(candidate) > limit)
                    { lines.Add(line); line = word; }
                    else line = candidate;
                }
                lines.Add(line);
            }
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
            float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            for (int row = 0; row < lines.Count; row++)
            {
                float x = 0, y = -row * FontSize * (displayFont ? .86f : 1.18f);
                foreach (char c in lines[row])
                {
                    if (!font.GetCharacterInfo(c, out CharacterInfo g, FontSize, FontStyle.Normal)) continue;
                    int n = vertices.Count;
                    float l = x + g.minX, r = x + g.maxX, b = y + g.minY, t = y + g.maxY;
                    vertices.Add(new Vector3(l, b, 0)); vertices.Add(new Vector3(r, b, 0));
                    vertices.Add(new Vector3(r, t, 0)); vertices.Add(new Vector3(l, t, 0));
                    uv.Add(g.uvBottomLeft); uv.Add(g.uvBottomRight); uv.Add(g.uvTopRight); uv.Add(g.uvTopLeft);
                    for (int k = 0; k < 4; k++) colors.Add(color);
                    triangles.Add(n); triangles.Add(n + 2); triangles.Add(n + 1);
                    triangles.Add(n); triangles.Add(n + 3); triangles.Add(n + 2);
                    minX = Mathf.Min(minX, l); maxX = Mathf.Max(maxX, r);
                    minY = Mathf.Min(minY, b); maxY = Mathf.Max(maxY, t);
                    x += g.advance;
                }
            }
            if (vertices.Count == 0) { mesh.Clear(); return; }
            float scale = Mathf.Min(height / Mathf.Max(1, maxY - minY), width / Mathf.Max(1, maxX - minX));
            float centerX = leftAligned ? minX : (minX + maxX) * 0.5f;
            float centerY = (minY + maxY) * 0.5f;
            for (int i = 0; i < vertices.Count; i++)
                vertices[i] = new Vector3((vertices[i].x - centerX) * scale - (leftAligned ? width * 0.5f : 0),
                    (vertices[i].y - centerY) * scale, 0);
            mesh.Clear();
            mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
            if (glyphMaterials.TryGetValue(font, out Material glyphMaterial))
            {
                glyphMaterial.mainTexture = font.material.mainTexture;
                meshRenderer.sharedMaterial = glyphMaterial;
            }
        }
    }
}
