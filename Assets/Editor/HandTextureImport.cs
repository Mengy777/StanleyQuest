using UnityEditor;

// Keep the shared hand atlases sharp on Quest while using GPU compression.
public sealed class HandTextureImport : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith("Assets/Resources/Hands/Grip")) return;
        var importer = (TextureImporter)assetImporter;
        bool normal = assetPath.EndsWith("GripNormal.png");
        importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.sRGBTexture = !normal;
        importer.maxTextureSize = 4096;
        importer.mipmapEnabled = true;
        importer.isReadable = false;
        importer.wrapMode = UnityEngine.TextureWrapMode.Clamp;
        var android = importer.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.maxTextureSize = 4096;
        android.format = TextureImporterFormat.ASTC_6x6;
        importer.SetPlatformTextureSettings(android);
    }
}
