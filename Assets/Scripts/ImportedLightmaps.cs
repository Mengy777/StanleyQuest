using System;
using UnityEngine;

namespace OfficeQuest
{
    [DefaultExecutionOrder(-1000)]
    public sealed class ImportedLightmaps : MonoBehaviour
    {
        [Serializable]
        public struct Binding
        {
            public Renderer renderer;
            public int index;
            public Vector4 scaleOffset;
        }

        [SerializeField] private Texture2D[] textures;
        [SerializeField] private Binding[] bindings;
        [SerializeField] private bool append;
        [SerializeField] private bool manualSampling;
        private bool installed;

        public void Configure(Texture2D[] maps, Binding[] renderers, bool appendToScene = false, bool manual = false)
        {
            textures = maps;
            bindings = renderers;
            append = appendToScene;
            manualSampling = manual;
            Apply();
        }

        private void Awake() => Apply();

        private void Apply()
        {
            if (installed || textures == null || textures.Length == 0 || bindings == null) return;
            if (manualSampling)
            {
                var block = new MaterialPropertyBlock();
                foreach (Binding binding in bindings)
                {
                    if (binding.renderer == null || binding.index < 0 || binding.index >= textures.Length) continue;
                    binding.renderer.GetPropertyBlock(block);
                    block.SetTexture("_BakedMap", textures[binding.index]);
                    block.SetVector("_BakedST", binding.scaleOffset);
                    block.SetFloat("_BakedStrength", 1f);
                    binding.renderer.SetPropertyBlock(block);
                    block.Clear();
                }
                installed = true;
                return;
            }
            var existing = append ? LightmapSettings.lightmaps : Array.Empty<LightmapData>();
            int offset = existing.Length;
            var maps = new LightmapData[offset + textures.Length];
            Array.Copy(existing, maps, offset);
            for (int i = 0; i < textures.Length; i++) maps[offset + i] = new LightmapData { lightmapColor = textures[i] };
            LightmapSettings.lightmapsMode = LightmapsMode.NonDirectional;
            LightmapSettings.lightmaps = maps;
            foreach (Binding binding in bindings)
            {
                if (binding.renderer == null || binding.index < 0 || binding.index >= textures.Length) continue;
                binding.renderer.lightmapIndex = offset + binding.index;
                binding.renderer.lightmapScaleOffset = binding.scaleOffset;
            }
            installed = true;
        }
    }
}
