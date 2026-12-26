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

        public void Configure(Texture2D[] maps, Binding[] renderers)
        {
            textures = maps;
            bindings = renderers;
            Apply();
        }

        private void Awake() => Apply();

        private void Apply()
        {
            if (textures == null || textures.Length == 0 || bindings == null) return;
            var maps = new LightmapData[textures.Length];
            for (int i = 0; i < maps.Length; i++) maps[i] = new LightmapData { lightmapColor = textures[i] };
            LightmapSettings.lightmapsMode = LightmapsMode.NonDirectional;
            LightmapSettings.lightmaps = maps;
            foreach (Binding binding in bindings)
            {
                if (binding.renderer == null || binding.index < 0 || binding.index >= maps.Length) continue;
                binding.renderer.lightmapIndex = binding.index;
                binding.renderer.lightmapScaleOffset = binding.scaleOffset;
            }
        }
    }
}
