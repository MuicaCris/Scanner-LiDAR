using UnityEditor;
using UnityEngine;
using System.IO;

public class ExtractAllMaterials
{
    [MenuItem("Tools/Extract Materials From Selected FBX")]
    static void Extract()
    {
        Object selection = Selection.activeObject;
        if (selection == null) { Debug.LogWarning("Select FBX in Project first."); return; }

        string fbxPath = AssetDatabase.GetAssetPath(selection);
        string folder = Path.GetDirectoryName(fbxPath) + "/Materials";
        if (!AssetDatabase.IsValidFolder(folder))
            AssetDatabase.CreateFolder(Path.GetDirectoryName(fbxPath), "Materials");

        Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        int count = 0;
        foreach (Object o in subAssets)
        {
            if (o is Material material)
            {
                string newPath = folder + "/" + material.name + ".mat";
                string error = AssetDatabase.ExtractAsset(material, newPath);
                if (string.IsNullOrEmpty(error)) count++;
            }
        }

        AssetDatabase.WriteImportSettingsIfDirty(fbxPath);
        AssetDatabase.ImportAsset(fbxPath, ImportAssetOptions.ForceUpdate);
        Debug.Log($"Extracted {count} materials to {folder}");
    }
}
