using UnityEngine;

public static class TrafficObjectCache
{
    private const float RefreshInterval = 5f;

    private static TrafficLightController[] trafficLights;
    private static TrafficSign[] signs;
    private static TrafficPoliceController[] policeOfficers;
    private static float nextRefreshTime = -1f;

    public static TrafficLightController[] Lights { get { Refresh(); return trafficLights; } }
    public static TrafficSign[] Signs { get { Refresh(); return signs; } }
    public static TrafficPoliceController[] Police { get { Refresh(); return policeOfficers; } }

    private const float PoliceControlRadius = 30f;

    public static bool IsPoliceControlled(Vector3 position)
    {
        foreach (var officer in Police)
        {
            if (officer == null) continue;
            if (officer.CurrentGesture == TrafficPoliceController.GestureType.Idle) continue;
            if (Vector3.Distance(officer.transform.position, position) <= PoliceControlRadius)
                return true;
        }
        return false;
    }

    public static void Invalidate() { nextRefreshTime = -1f; }

    private static void Refresh()
    {
        bool expired = trafficLights == null || (trafficLights.Length > 0 && trafficLights[0] == null);
        if (!expired && Time.time < nextRefreshTime) return;

        nextRefreshTime = Time.time + RefreshInterval;
        trafficLights = Object.FindObjectsOfType<TrafficLightController>();
        signs = Object.FindObjectsOfType<TrafficSign>();
        policeOfficers = Object.FindObjectsOfType<TrafficPoliceController>();
    }
}
