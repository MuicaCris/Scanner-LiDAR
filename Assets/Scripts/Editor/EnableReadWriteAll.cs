using UnityEditor;
using UnityEngine;
using System.IO;

public class EnableReadWriteAll
{
    [MenuItem("Tools/Enable Read-Write on All Models")]
    static void EnableAll()
    {
        string[] guids = AssetDatabase.FindAssets("t:Model");
        int changedCount = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer != null && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
                changedCount++;
                Debug.Log($"Enabled Read/Write on: {path}");
            }
        }

        Debug.Log($"Done. Updated {changedCount} models.");
    }
}
