using UnityEngine;

public class SimulationHUD : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private VehicleController vehicleController;
    [SerializeField] private VehicleLiDAR vehicleLiDAR;
    [SerializeField] private ParkingSystem parkingSystem;
    [SerializeField] private LiDARObjectClassifier classifier;
    [SerializeField] private DriverBehaviorMarkov driverBehavior;

    [Header("Display")]
    [SerializeField] private bool showInEditor = true;
    [SerializeField] private bool showInBuild = true;

    private float[] frameTimes = new float[60];
    private int frameIndex;

    void Update()
    {
        frameTimes[frameIndex % frameTimes.Length] = Time.unscaledDeltaTime;
        frameIndex++;
    }

    void OnGUI()
    {
#if UNITY_EDITOR
        if (!showInEditor) return;
#else
        if (!showInBuild) return;
#endif

        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 15,
            fontStyle = FontStyle.Bold,
            normal = { textColor = Color.white }
        };

        GUIStyle normalStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            normal = { textColor = new Color(0.9f, 0.9f, 0.9f) }
        };

        GUIStyle alertStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            normal = { textColor = Color.yellow }
        };

        GUIStyle dangerStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            normal = { textColor = Color.red }
        };

        float avgFrameTime = 0f;
        int count = Mathf.Min(frameIndex, frameTimes.Length);
        for (int i = 0; i < count; i++)
            avgFrameTime += frameTimes[i];
        avgFrameTime /= Mathf.Max(count, 1);
        float fps = avgFrameTime > 0f ? 1f / avgFrameTime : 0f;

        GUILayout.BeginArea(new Rect(10, 10, 420, 500));

        GUILayout.Label("=== LiDAR Traffic Simulator ===", titleStyle);
        GUILayout.Label($"FPS: {fps:F1}  |  Frame: {avgFrameTime * 1000f:F1} ms", normalStyle);

        if (SimulationManager.Instance != null)
        {
            string scenarioName = GetScenarioName(SimulationManager.Instance.ActiveScenario);
            GUILayout.Label($"Scenario: {scenarioName}", normalStyle);
            GUILayout.Label($"Session time: {SimulationManager.Instance.SessionTime:F1}s", normalStyle);
        }

        GUILayout.Label("---", normalStyle);

        if (vehicleController != null)
        {
            float speedKmh = vehicleController.CurrentSpeed * 3.6f;
            GUILayout.Label($"Speed: {speedKmh:F1} km/h", normalStyle);
            GUILayout.Label($"Steering: {vehicleController.CurrentSteeringAngle:F1} deg", normalStyle);

            if (vehicleController.IsBraking)
                GUILayout.Label("BRAKING", dangerStyle);

            if (vehicleController.IsWaiting)
                GUILayout.Label("WAITING", alertStyle);
        }

        GUILayout.Label("---", normalStyle);

        if (vehicleLiDAR != null)
        {
            GUILayout.Label($"Pulses emitted: {vehicleLiDAR.TotalPulsesEmitted:N0}", normalStyle);
            GUILayout.Label($"Points created: {vehicleLiDAR.TotalPointsCreated:N0}", normalStyle);
            GUILayout.Label($"Ray-tri tests: {vehicleLiDAR.TotalRayTriangleTests:N0}", normalStyle);

            float obstacleDistance = vehicleLiDAR.ClosestObstacleDistance;
            if (obstacleDistance < 5f)
                GUILayout.Label($"OBSTACLE: {obstacleDistance:F1}m", dangerStyle);
            else if (obstacleDistance < 15f)
                GUILayout.Label($"Obstacle: {obstacleDistance:F1}m", alertStyle);
            else
                GUILayout.Label($"Obstacle: > 15m", normalStyle);
        }

        GUILayout.Label("---", normalStyle);

        if (classifier != null)
        {
            if (classifier.DetectedTrafficLight != null)
            {
                var state = classifier.DetectedTrafficLight.CurrentState;
                GUIStyle lightStyle = state == TrafficLightController.LightState.Red ? dangerStyle :
                    state == TrafficLightController.LightState.Yellow ? alertStyle : normalStyle;
                GUILayout.Label($"Light: {state}", lightStyle);
            }

            if (classifier.DetectedSign != null)
            {
                GUILayout.Label($"Sign: {classifier.DetectedSign.Type}", alertStyle);
                if (classifier.DetectedSign.Type == TrafficSign.SignType.SpeedLimit)
                    GUILayout.Label($"  Limit: {classifier.DetectedSign.SpeedLimitValue} km/h", normalStyle);
            }

            if (classifier.DetectedPolice != null)
            {
                GUILayout.Label($"Police: {classifier.DetectedPolice.CurrentGesture}", alertStyle);
            }
        }

        if (parkingSystem != null && parkingSystem.enabled)
        {
            GUILayout.Label("---", normalStyle);
            GUILayout.Label($"Parking: {parkingSystem.CurrentPhase}", normalStyle);
            GUILayout.Label($"Progress: {parkingSystem.ParkingProgress * 100f:F0}%", normalStyle);

            if (parkingSystem.TargetSpot != null)
                GUILayout.Label($"Spot: {parkingSystem.TargetSpot.name}", normalStyle);
        }

        if (driverBehavior != null)
        {
            GUILayout.Label("---", normalStyle);
            var driverState = driverBehavior.CurrentState;
            GUIStyle stateStyle = normalStyle;
            switch (driverState)
            {
                case DriverBehaviorMarkov.DriverState.Aggressive: stateStyle = dangerStyle; break;
                case DriverBehaviorMarkov.DriverState.Distracted:
                case DriverBehaviorMarkov.DriverState.Drowsy: stateStyle = alertStyle; break;
            }
            GUILayout.Label($"Driver state: {driverState}", stateStyle);

            var incident = driverBehavior.CurrentIncident;
            if (incident != DriverBehaviorMarkov.IncidentType.None)
                GUILayout.Label($"Incident: {incident}", dangerStyle);

            GUILayout.Label($"Transitions: {driverBehavior.TotalStateTransitions}  |  Incidents: {driverBehavior.TotalIncidents}", normalStyle);
        }

        if (SimulationManager.Instance != null)
        {
            GUILayout.Label("---", normalStyle);
            GUILayout.Label($"Obstacles detected: {SimulationManager.Instance.ObstaclesDetected}", normalStyle);
            GUILayout.Label($"Traffic lights detected: {SimulationManager.Instance.TrafficLightsDetected}", normalStyle);
            GUILayout.Label($"Parking maneuvers completed: {SimulationManager.Instance.ParkingManeuversCompleted}", normalStyle);
        }

        GUILayout.EndArea();

        GUILayout.BeginArea(new Rect(Screen.width - 260, 10, 250, 200));
        GUILayout.Label("Select scenario:", titleStyle);

        if (GUILayout.Button("1. Intersection with traffic lights"))
            SimulationManager.Instance?.SwitchScenario(SimulationManager.Scenario.TrafficLights);
        if (GUILayout.Button("2. Intersection with signs"))
            SimulationManager.Instance?.SwitchScenario(SimulationManager.Scenario.SignsOnly);
        if (GUILayout.Button("3. Intersection with police officer"))
            SimulationManager.Instance?.SwitchScenario(SimulationManager.Scenario.PoliceOfficer);
        if (GUILayout.Button("4. Auto-parking system"))
            SimulationManager.Instance?.SwitchScenario(SimulationManager.Scenario.AutoParking);

        GUILayout.EndArea();
    }

    private string GetScenarioName(SimulationManager.Scenario scenario)
    {
        switch (scenario)
        {
            case SimulationManager.Scenario.TrafficLights: return "Intersection with traffic lights";
            case SimulationManager.Scenario.SignsOnly: return "Intersection with signs";
            case SimulationManager.Scenario.PoliceOfficer: return "Intersection with police officer";
            case SimulationManager.Scenario.AutoParking: return "Auto-parking system";
            default: return "Unknown";
        }
    }
}
