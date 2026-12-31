using UnityEditor;
using UnityEngine;

public sealed class MapTextureImporter : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/ThirdPartyGameData/Map/") &&
            !assetPath.StartsWith("Assets/ThirdPartyGameData/Map")) return;
        bool lightmap = assetPath.Contains("/Lightmaps/");
        if (!lightmap && !assetPath.Contains("/Textures/")) return;
        var importer = (TextureImporter)assetImporter;
        importer.maxTextureSize = 2048;
        importer.anisoLevel = lightmap ? 1 : 4;
        importer.mipmapEnabled = true;
        if (lightmap)
        {
            importer.sRGBTexture = false;
            importer.wrapMode = TextureWrapMode.Clamp;
        }
        var android = importer.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.maxTextureSize = 2048;
        android.format = TextureImporterFormat.ASTC_6x6;
        importer.SetPlatformTextureSettings(android);
    }
}
