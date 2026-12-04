using UnityEditor;
using UnityEngine;
using System.IO;

public class ListNames
{
    [MenuItem("Tools/List Material And Texture Names")]
    static void List()
    {
        Object selection = Selection.activeObject;
        if (selection == null) { Debug.LogWarning("Select Materials folder first."); return; }

        string folder = AssetDatabase.GetAssetPath(selection);
        if (!AssetDatabase.IsValidFolder(folder))
            folder = Path.GetDirectoryName(folder);

        Debug.Log("=== MATERIALS in " + folder + " ===");
        string[] materialGuids = AssetDatabase.FindAssets("t:Material", new[] { folder });
        for (int i = 0; i < Mathf.Min(10, materialGuids.Length); i++)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(materialGuids[i]));
            Debug.Log($"MAT: {m.name}");
        }
        Debug.Log($"Total materials: {materialGuids.Length}");

        Debug.Log("=== TEXTURES in " + folder + " ===");
        string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
        for (int i = 0; i < Mathf.Min(10, textureGuids.Length); i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(textureGuids[i]);
            Texture2D t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Debug.Log($"TEX: {t.name}   (path: {path})");
        }
        Debug.Log($"Total textures: {textureGuids.Length}");
    }
}
