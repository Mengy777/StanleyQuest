using UnityEditor;
using UnityEngine;

public sealed class EnvironmentAudioImporter : AssetPostprocessor
{
    private void OnPreprocessAudio()
    {
        if (!assetPath.StartsWith("Assets/ThirdPartyGameData/Resources/EnvironmentAudio/")) return;
        var importer = (AudioImporter)assetImporter;
        var settings = importer.defaultSampleSettings;
        settings.loadType = AudioClipLoadType.CompressedInMemory;
        settings.compressionFormat = AudioCompressionFormat.Vorbis;
        settings.quality = .7f;
        importer.defaultSampleSettings = settings;
        importer.loadInBackground = true;
    }
}
