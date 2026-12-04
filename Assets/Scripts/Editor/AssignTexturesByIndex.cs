using UnityEditor;
using UnityEngine;
using System.IO;
using System.Collections.Generic;

public class AssignTexturesByIndex
{
    [MenuItem("Tools/Assign Textures By Index (City)")]
    static void Assign()
    {
        Object selection = Selection.activeObject;
        if (selection == null) { Debug.LogWarning("Select root folder of city first."); return; }

        string root = AssetDatabase.GetAssetPath(selection);
        if (!AssetDatabase.IsValidFolder(root))
            root = Path.GetDirectoryName(root);

        string[] materialGuids = AssetDatabase.FindAssets("t:Material", new[] { root });
        string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { root });

        Debug.Log($"Found {materialGuids.Length} materials, {textureGuids.Length} textures in {root}");

        List<Material> materials = new List<Material>();
        foreach (string g in materialGuids)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
            if (m != null) materials.Add(m);
        }
        materials.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

        List<Texture2D> textures = new List<Texture2D>();
        foreach (string g in textureGuids)
        {
            Texture2D t = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(g));
            if (t != null) textures.Add(t);
        }
        textures.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

        if (materials.Count == 0 || textures.Count == 0) { Debug.LogError("No materials or textures found."); return; }

        int linkedCount = 0;
        for (int i = 0; i < materials.Count; i++)
        {
            Texture2D texture = textures[i % textures.Count];
            Material m = materials[i];

            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", texture);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", texture);
            EditorUtility.SetDirty(m);
            linkedCount++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"Assigned textures to {linkedCount} materials (positional).");
    }
}
