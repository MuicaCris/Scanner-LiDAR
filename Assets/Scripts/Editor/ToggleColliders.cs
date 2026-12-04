using UnityEditor;
using UnityEngine;

public class ToggleColliders
{
    [MenuItem("Tools/Disable All MeshColliders In Selection")]
    static void DisableColliders()
    {
        GameObject root = Selection.activeGameObject;
        if (root == null) { Debug.LogWarning("Select root first."); return; }

        MeshCollider[] colliders = root.GetComponentsInChildren<MeshCollider>(true);
        foreach (MeshCollider c in colliders) c.enabled = false;
        Debug.Log($"Disabled {colliders.Length} MeshColliders.");
    }

    [MenuItem("Tools/Enable All MeshColliders In Selection")]
    static void EnableColliders()
    {
        GameObject root = Selection.activeGameObject;
        if (root == null) { Debug.LogWarning("Select root first."); return; }

        MeshCollider[] colliders = root.GetComponentsInChildren<MeshCollider>(true);
        foreach (MeshCollider c in colliders) c.enabled = true;
        Debug.Log($"Enabled {colliders.Length} MeshColliders.");
    }
}
