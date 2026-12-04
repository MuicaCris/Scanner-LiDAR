using UnityEditor;
using UnityEngine;
using System.IO;
using System.Collections.Generic;

public class LinkCityTextures
{
    [MenuItem("Tools/Link City Textures (Materials folder + Textures folder)")]
    static void Link()
    {
        Object selection = Selection.activeObject;
        if (selection == null) { Debug.LogWarning("Select root folder (e.g. Prefabs/City) first."); return; }

        string rootFolder = AssetDatabase.GetAssetPath(selection);
        if (!AssetDatabase.IsValidFolder(rootFolder))
            rootFolder = Path.GetDirectoryName(rootFolder);

        string materialsFolder = rootFolder + "/Materials";
        string texturesFolder = rootFolder + "/textures";

        if (!AssetDatabase.IsValidFolder(materialsFolder)) materialsFolder = rootFolder;
        if (!AssetDatabase.IsValidFolder(texturesFolder))
        {
            texturesFolder = rootFolder + "/Textures";
            if (!AssetDatabase.IsValidFolder(texturesFolder)) texturesFolder = rootFolder;
        }

        Debug.Log($"Materials folder: {materialsFolder}");
        Debug.Log($"Textures folder: {texturesFolder}");

        string[] materialGuids = AssetDatabase.FindAssets("t:Material", new[] { materialsFolder });
        string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { texturesFolder });

        Debug.Log($"Found {materialGuids.Length} materials, {textureGuids.Length} textures");

        if (materialGuids.Length == 0 || textureGuids.Length == 0) return;

        List<Texture2D> textures = new List<Texture2D>();
        foreach (string g in textureGuids)
        {
            Texture2D t = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(g));
            if (t != null) textures.Add(t);
        }

        int linkedCount = 0;
        for (int i = 0; i < materialGuids.Length; i++)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(materialGuids[i]));
            if (m == null) continue;

            Texture2D texture = textures[i % textures.Count];

            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", texture);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", texture);
            EditorUtility.SetDirty(m);
            linkedCount++;
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"Linked {linkedCount} materials. NOTE: assignment is positional, may not match originals.");
    }
}
