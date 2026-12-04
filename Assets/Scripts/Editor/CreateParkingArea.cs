using UnityEditor;
using UnityEngine;

public class CreateParkingArea
{
    private const int spotCount = 6;
    private const float spotLength = 5f;
    private const float spotWidth = 2.5f;
    private const float spacing = 0.6f;

    [MenuItem("Tools/Create Parking Area")]
    static void Create()
    {
        Vector3 basePosition = Selection.activeTransform != null
            ? Selection.activeTransform.position
            : (SceneView.lastActiveSceneView != null
                ? SceneView.lastActiveSceneView.pivot
                : Vector3.zero);

        GameObject area = new GameObject("ParkingArea");
        Undo.RegisterCreatedObjectUndo(area, "Create Parking Area");
        area.transform.position = basePosition;

        for (int i = 0; i < spotCount; i++)
        {
            GameObject spotObject = new GameObject($"ParkingSpot_{i + 1:00}");
            spotObject.transform.SetParent(area.transform, false);
            spotObject.transform.localPosition = new Vector3((spotWidth + spacing) * i, 0f, 0f);

            ParkingSpot spot = spotObject.AddComponent<ParkingSpot>();

            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Quad);
            marker.name = "GroundMarker";
            Object.DestroyImmediate(marker.GetComponent<Collider>());
            marker.transform.SetParent(spotObject.transform, false);
            marker.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            marker.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            marker.transform.localScale = new Vector3(spotWidth, spotLength, 1f);

            var serializedObject = new SerializedObject(spot);
            serializedObject.FindProperty("groundMarker").objectReferenceValue = marker.GetComponent<Renderer>();
            serializedObject.ApplyModifiedProperties();
        }

        Selection.activeGameObject = area;
        Debug.Log($"[CreateParkingArea] Built '{area.name}' with {spotCount} spots. " +
                  $"Move it next to the route's final waypoint and rotate it so the " +
                  $"spots' +Z arrows (blue) point toward where the car arrives.");
    }
}
