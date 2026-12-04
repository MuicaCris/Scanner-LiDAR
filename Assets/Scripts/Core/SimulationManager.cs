using UnityEngine;
using UnityEngine.SceneManagement;

public class SimulationManager : MonoBehaviour
{
    public static SimulationManager Instance { get; private set; }

    public enum Scenario
    {
        TrafficLights,
        SignsOnly,
        PoliceOfficer,
        AutoParking
    }

    [Header("Scenario")]
    [SerializeField] private Scenario activeScenario = Scenario.TrafficLights;

    [Header("References")]
    [SerializeField] private VehicleController autonomousVehicle;
    [SerializeField] private VehicleLiDAR vehicleLiDAR;
    [SerializeField] private ParkingSystem parkingSystem;
    [SerializeField] private TrafficPoliceController policeController;

    public int TotalPulsesEmitted { get; private set; }
    public int TotalPointsCreated { get; private set; }
    public long TotalRayTriangleTests { get; private set; }
    public int ObstaclesDetected { get; private set; }
    public int TrafficLightsDetected { get; private set; }
    public int ParkingManeuversCompleted { get; private set; }
    public float SessionTime { get; private set; }

    public bool IsPaused { get; private set; }

    public Scenario ActiveScenario => activeScenario;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
    }

    void Start()
    {
        ConfigureScenario(activeScenario);
    }

    void Update()
    {
        if (!IsPaused)
            SessionTime += Time.deltaTime;
    }

    public void SwitchScenario(Scenario newScenario)
    {
        activeScenario = newScenario;
        ConfigureScenario(newScenario);
        Debug.Log($"[SimulationManager] Switched to scenario: {newScenario}");
    }

    private void ConfigureScenario(Scenario scenario)
    {
        if (parkingSystem != null)
            parkingSystem.enabled = false;
        if (policeController != null)
            policeController.enabled = false;

        switch (scenario)
        {
            case Scenario.TrafficLights:
                SetTrafficLightsActive(true);
                SetSignsActive(false);
                if (autonomousVehicle != null)
                    autonomousVehicle.SetDrivingMode(VehicleController.DrivingMode.TrafficLights);
                break;

            case Scenario.SignsOnly:
                SetTrafficLightsActive(false);
                SetSignsActive(true);
                if (autonomousVehicle != null)
                    autonomousVehicle.SetDrivingMode(VehicleController.DrivingMode.SignsOnly);
                break;

            case Scenario.PoliceOfficer:
                SetTrafficLightsActive(false);
                SetSignsActive(false);
                if (policeController != null)
                    policeController.enabled = true;
                if (autonomousVehicle != null)
                    autonomousVehicle.SetDrivingMode(VehicleController.DrivingMode.PoliceControl);
                break;

            case Scenario.AutoParking:
                SetTrafficLightsActive(false);
                SetSignsActive(false);
                if (parkingSystem != null)
                    parkingSystem.enabled = true;
                if (autonomousVehicle != null)
                    autonomousVehicle.SetDrivingMode(VehicleController.DrivingMode.Parking);
                break;
        }
    }

    private void SetTrafficLightsActive(bool active)
    {
        TrafficLightController[] trafficLights = FindObjectsOfType<TrafficLightController>();
        foreach (var trafficLight in trafficLights)
            trafficLight.enabled = active;
    }

    private void SetSignsActive(bool active)
    {
        TrafficSign[] signs = FindObjectsOfType<TrafficSign>();
        foreach (var sign in signs)
            sign.enabled = active;
    }

    public void PauseGame()
    {
        IsPaused = true;
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public void ResumeGame()
    {
        IsPaused = false;
        Time.timeScale = 1f;
    }

    public void RegisterPulse(int rayCount, int hitCount, int triangleCount)
    {
        TotalPulsesEmitted++;
        TotalPointsCreated += hitCount;
        TotalRayTriangleTests += (long)rayCount * triangleCount;
    }

    public void RegisterObstacleDetection()
    {
        ObstaclesDetected++;
    }

    public void RegisterTrafficLightDetection()
    {
        TrafficLightsDetected++;
    }

    public void RegisterParkingCompleted()
    {
        ParkingManeuversCompleted++;
    }

    public void LoadScene(string sceneName)
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(sceneName);
    }
}
