using UnityEditor;
using UnityEngine;

public class CreateAIVehicle
{
    [MenuItem("Tools/Create AI Vehicle From Selected Model")]
    static void Create()
    {
        GameObject model = Selection.activeGameObject;
        if (model == null)
        {
            Debug.LogWarning("[CreateAIVehicle] Select the car model in the Hierarchy first.");
            return;
        }

        GameObject root = new GameObject(model.name + "_AI");
        Undo.RegisterCreatedObjectUndo(root, "Create AI Vehicle");
        root.transform.SetPositionAndRotation(model.transform.position, Quaternion.identity);
        root.transform.SetParent(model.transform.parent, true);

        Undo.SetTransformParent(model.transform, root.transform, "Nest Model");
        model.transform.localPosition = Vector3.zero;

        AIVehicle aiVehicle = Undo.AddComponent<AIVehicle>(root);
        var serializedObject = new SerializedObject(aiVehicle);
        serializedObject.FindProperty("modelTransform").objectReferenceValue = model.transform;

        Renderer bodyRenderer = model.GetComponentInChildren<Renderer>();
        if (bodyRenderer != null)
            serializedObject.FindProperty("bodyRenderer").objectReferenceValue = bodyRenderer;

        serializedObject.ApplyModifiedProperties();

        Selection.activeGameObject = root;
        Debug.Log($"[CreateAIVehicle] Built '{root.name}'. Now press Play and tune " +
                  $"AIVehicle > Model Local Euler until it stands upright, then drag '{root.name}' " +
                  $"to the Project to save it as a prefab for the spawner.");
    }
}
