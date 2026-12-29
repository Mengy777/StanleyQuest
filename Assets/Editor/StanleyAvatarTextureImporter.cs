using UnityEditor;

public sealed class StanleyAvatarTextureImporter : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (!assetPath.EndsWith("/StanleyAvatar/BodyNormal.png")) return;
        var importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.NormalMap;
        importer.mipmapEnabled = true;
        importer.maxTextureSize = 1024;
    }
}
