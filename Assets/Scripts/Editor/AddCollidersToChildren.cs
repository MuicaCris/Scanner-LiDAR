using UnityEditor;
using UnityEngine;

public class AddCollidersToChildren
{
    [MenuItem("Tools/Add MeshColliders To Selected Hierarchy")]
    static void AddColliders()
    {
        GameObject root = Selection.activeGameObject;
        if (root == null)
        {
            Debug.LogWarning("Select a GameObject in Hierarchy first.");
            return;
        }

        MeshFilter[] meshFilters = root.GetComponentsInChildren<MeshFilter>(true);
        int addedCount = 0;

        foreach (MeshFilter filter in meshFilters)
        {
            if (filter.GetComponent<MeshCollider>() == null && filter.sharedMesh != null)
            {
                MeshCollider collider = filter.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
                addedCount++;
            }
        }

        Debug.Log($"Added {addedCount} MeshColliders under '{root.name}'.");
    }
}
