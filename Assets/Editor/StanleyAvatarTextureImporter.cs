using UnityEditor;

public sealed class StanleyAvatarTextureImporter : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (!assetPath.Contains("/StanleyAvatar/")) return;
        bool normal = assetPath.EndsWith("/BodyNormal.png") || assetPath.EndsWith("/FaceNormal.png");
        bool color = assetPath.EndsWith("/Body.png") || assetPath.EndsWith("/Face.png");
        if (!normal && !color) return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.sRGBTexture = !normal;
        importer.mipmapEnabled = true;
        importer.maxTextureSize = 4096;
        var android = importer.GetPlatformTextureSettings("Android");
        android.overridden = true;
        android.maxTextureSize = 4096;
        android.format = TextureImporterFormat.ASTC_6x6;
        android.textureCompression = TextureImporterCompression.Compressed;
        importer.SetPlatformTextureSettings(android);
    }
}
