using System.IO;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class MenuPreview
{
    [MenuItem("StanleyQuest/Preview original menu background")]
    public static void Render()
    {
        EditorSceneManager.OpenScene(StanleyMapImporter.ScenePath);
        var backdrop = Object.FindFirstObjectByType<MenuBackdrop>(FindObjectsInactive.Include);
        if (backdrop == null) throw new System.Exception("Import the local PC menu first.");
        backdrop.Show(true);
        var texture = backdrop.DisplayTexture as RenderTexture;
        if (texture == null) throw new System.Exception("Menu capture is unavailable.");
        var previous = RenderTexture.active;
        RenderTexture.active = texture;
        var image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
        image.Apply();
        RenderTexture.active = previous;
        string folder = Path.GetFullPath("Builds/Previews");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "OriginalMenu.png"), image.EncodeToPNG());
        Object.DestroyImmediate(image);
        backdrop.Hide();
        Debug.Log("[MenuPreview] Preview saved to " + folder);
    }
}
