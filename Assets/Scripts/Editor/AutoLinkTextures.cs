using UnityEditor;
using UnityEngine;
using System.IO;
using System.Collections.Generic;

public class AutoLinkTextures
{
    [MenuItem("Tools/Auto-Link Textures To Materials In Folder")]
    static void Link()
    {
        Object selection = Selection.activeObject;
        if (selection == null) { Debug.LogWarning("Select Materials folder first."); return; }

        string folder = AssetDatabase.GetAssetPath(selection);
        if (!AssetDatabase.IsValidFolder(folder))
            folder = Path.GetDirectoryName(folder);

        string[] materialGuids = AssetDatabase.FindAssets("t:Material", new[] { folder });
        string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D");

        Dictionary<string, Texture2D> textureByName = new Dictionary<string, Texture2D>();
        foreach (string g in textureGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(g);
            Texture2D t = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (t != null && !textureByName.ContainsKey(t.name.ToLower()))
                textureByName[t.name.ToLower()] = t;
        }

        int linkedCount = 0;
        foreach (string g in materialGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(g);
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) continue;

            string materialName = m.name.ToLower();
            Texture2D texture = null;
            if (textureByName.TryGetValue(materialName, out texture)) { }
            else if (textureByName.TryGetValue(materialName + "_diffuse", out texture)) { }
            else if (textureByName.TryGetValue(materialName + "_basecolor", out texture)) { }
            else if (textureByName.TryGetValue(materialName + "_albedo", out texture)) { }

            if (texture != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", texture);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", texture);
                EditorUtility.SetDirty(m);
                linkedCount++;
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log($"Linked {linkedCount}/{materialGuids.Length} materials.");
    }
}
