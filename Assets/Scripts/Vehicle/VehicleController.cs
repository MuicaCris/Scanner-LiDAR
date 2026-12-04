using UnityEngine;
using System.Collections.Generic;

public class VehicleController : MonoBehaviour
{
    public enum DrivingMode
    {
        TrafficLights,
        SignsOnly,
        PoliceControl,
        Parking,
        AllRules
    }

    [Header("Vehicle Physics")]
    [SerializeField] private float maxSpeed = 15f;
    [SerializeField] private float acceleration = 5f;
    [SerializeField] private float brakeForce = 10f;
    [SerializeField] private float steeringSpeed = 60f;
    [SerializeField] private float wheelBase = 2.5f;
    [Tooltip("Body box (width, height, length) used for vehicle-vehicle blocking.")]
    [SerializeField] private Vector3 bodySize = new Vector3(1.8f, 1.2f, 4.5f);

    [Header("Autonomous Driving")]
    [SerializeField] private float safeFollowDistance = 8f;
    [SerializeField] private float emergencyBrakeDistance = 3f;
    [SerializeField] private float waypointReachThreshold = 1.5f;
    [Tooltip("A missed waypoint still counts as reached once the car is past it but closer than this (prevents U-turns after running a light/sign).")]
    [SerializeField] private float waypointPassRadius = 6f;
    [SerializeField] private float lightStopDistance = 10f;
    [SerializeField] private float policeObeyDistance = 20f;
    [SerializeField] private List<Transform> waypoints = new List<Transform>();
    [Tooltip("If off, the route ends at the last waypoint and auto-parking starts there.")]
    [SerializeField] private bool loopRoute = false;
    [SerializeField] private ParkingSystem parkingSystem;

    [Header("Ground Snapping (terrain with Y levels)")]
    [SerializeField] private bool snapToGround = true;
    [SerializeField] private LayerMask groundLayer = ~0;
    [SerializeField] private float groundRayStartHeight = 3f;
    [SerializeField] private float groundRayMaxDistance = 10f;
    [SerializeField] private float groundOffset = 0.1f;
    [SerializeField] private float groundFollowSpeed = 10f;

    [Header("References")]
    [SerializeField] private VehicleLiDAR vehicleLiDAR;
    [SerializeField] private DriverBehaviorMarkov driverBehavior;

    private float currentSpeed;
    private float currentSteeringAngle;
    private int currentWaypointIndex;
    [SerializeField] private DrivingMode drivingMode = DrivingMode.AllRules;
    private bool braking;
    private bool waitingAtLight;
    private bool committedToIntersection;
    private bool waitingAtSign;
    private bool signResolved;
    private bool waitingForPolice;
    private float waitTimer;

    private float pendingReactionTime;
    private System.Action pendingAction;

    public float CurrentSpeed => currentSpeed;
    public float MaxSpeed => maxSpeed;
    public float CurrentSteeringAngle => currentSteeringAngle;
    public bool IsBraking => braking;
    public DrivingMode CurrentDrivingMode => drivingMode;
    public bool IsWaiting => waitingAtLight || waitingAtSign || waitingForPolice;

    public TrafficLightController.LightState DetectedLightState { get; set; }
    public float DetectedLightDistance { get; set; } = float.MaxValue;
    public float DetectedObstacleDistance { get; set; } = float.MaxValue;
    public TrafficSign.SignType DetectedSignType { get; set; } = TrafficSign.SignType.None;
    public TrafficPoliceController.GestureType DetectedPoliceGesture { get; set; }
    public float DetectedPoliceDistance { get; set; } = float.MaxValue;
    public float DetectedSpeedLimit { get; set; } = 50f;

    private float baseMaxSpeed;

    [Header("Debug")]
    [SerializeField] private float debugLogInterval = 5f;
    private float lastDebugLogTime;

    void Awake()
    {
        baseMaxSpeed = maxSpeed;
    }

    void Update()
    {
        if (SimulationManager.Instance != null && SimulationManager.Instance.IsPaused)
            return;

        switch (drivingMode)
        {
            case DrivingMode.TrafficLights:
                UpdateTrafficLightDriving();
                break;
            case DrivingMode.SignsOnly:
                UpdateSignDriving();
                break;
            case DrivingMode.PoliceControl:
                UpdatePoliceDriving();
                break;
            case DrivingMode.Parking:
                break;
            case DrivingMode.AllRules:
                UpdateAllRulesDriving();
                break;
        }

        ApplyMovement();

        if (Time.time - lastDebugLogTime >= debugLogInterval)
        {
            lastDebugLogTime = Time.time;
            string driverState = driverBehavior != null ? driverBehavior.CurrentState.ToString() : "n/a";
            Debug.Log($"[PlayerVehicle] mode={drivingMode} speed={currentSpeed:F1} " +
                      $"wp={currentWaypointIndex}/{waypoints.Count} braking={braking} driver={driverState} " +
                      $"obst={FormatDistance(DetectedObstacleDistance)} light={DetectedLightState}@{FormatDistance(DetectedLightDistance)} " +
                      $"sign={DetectedSignType} police={DetectedPoliceGesture}@{FormatDistance(DetectedPoliceDistance)}", this);
        }
    }

    private static string FormatDistance(float d) => d < 999f ? $"{d:F0}m" : "-";

    public void SetDrivingMode(DrivingMode mode)
    {
        drivingMode = mode;
        currentSpeed = 0f;
        braking = false;
        waitingAtLight = false;
        committedToIntersection = false;
        waitingAtSign = false;
        waitingForPolice = false;
        Debug.Log($"[VehicleController] Driving mode set to: {mode}");
    }

    private void UpdateTrafficLightDriving()
    {
        if (DetectedObstacleDistance < emergencyBrakeDistance)
        {
            BrakeEmergency();
            return;
        }

        bool ignoringRules = driverBehavior != null && driverBehavior.IsIgnoringRules();

        if (DetectedLightDistance > lightStopDistance || ignoringRules)
        {
            waitingAtLight = false;
            committedToIntersection = false;
            FollowWaypoints();
            return;
        }

        if (DetectedLightState == TrafficLightController.LightState.Green)
            committedToIntersection = true;

        switch (committedToIntersection ? TrafficLightController.LightState.Green : DetectedLightState)
        {
            case TrafficLightController.LightState.Red:
                BrakeGradual();
                waitingAtLight = true;
                break;

            case TrafficLightController.LightState.Yellow:
                if (DetectedLightDistance > lightStopDistance * 0.5f)
                {
                    BrakeGradual();
                    waitingAtLight = true;
                }
                else
                {
                    FollowWaypoints();
                }
                break;

            case TrafficLightController.LightState.Green:
                waitingAtLight = false;
                FollowWaypoints();
                break;

            default:
                FollowWaypoints();
                break;
        }
    }

    private void UpdateSignDriving()
    {
        if (DetectedObstacleDistance < emergencyBrakeDistance)
        {
            BrakeEmergency();
            return;
        }

        switch (DetectedSignType)
        {
            case TrafficSign.SignType.Stop:
                if (signResolved)
                {
                    FollowWaypoints();
                    break;
                }

                if (!waitingAtSign)
                {
                    BrakeGradual();
                    waitingAtSign = true;
                    waitTimer = 3f;
                }
                else
                {
                    BrakeGradual();
                    waitTimer -= Time.deltaTime;
                    if (waitTimer <= 0f)
                    {
                        waitingAtSign = false;
                        signResolved = true;
                    }
                }
                break;

            case TrafficSign.SignType.Yield:
                if (DetectedObstacleDistance < safeFollowDistance * 1.5f)
                {
                    BrakeGradual();
                    waitingAtSign = true;
                }
                else
                {
                    waitingAtSign = false;
                    FollowWaypoints();
                }
                break;

            case TrafficSign.SignType.SpeedLimit:
                maxSpeed = Mathf.Min(maxSpeed, DetectedSpeedLimit / 3.6f);
                FollowWaypoints();
                break;

            case TrafficSign.SignType.Priority:
            case TrafficSign.SignType.None:
                waitingAtSign = false;
                signResolved = false;
                FollowWaypoints();
                break;
        }
    }

    private void UpdatePoliceDriving()
    {
        if (DetectedObstacleDistance < emergencyBrakeDistance)
        {
            BrakeEmergency();
            return;
        }

        switch (DetectedPoliceGesture)
        {
            case TrafficPoliceController.GestureType.Stop:
                BrakeGradual();
                waitingForPolice = true;
                break;

            case TrafficPoliceController.GestureType.SlowDown:
                maxSpeed = 5f;
                waitingForPolice = false;
                FollowWaypoints();
                break;

            case TrafficPoliceController.GestureType.Go:
                maxSpeed = 15f;
                waitingForPolice = false;
                FollowWaypoints();
                break;

            default:
                FollowWaypoints();
                break;
        }
    }

    private void UpdateAllRulesDriving()
    {
        maxSpeed = baseMaxSpeed;

        if (DetectedObstacleDistance < emergencyBrakeDistance)
        {
            BrakeEmergency();
            return;
        }

        bool ignoringRules = driverBehavior != null && driverBehavior.IsIgnoringRules();

        bool policeDirecting = DetectedPoliceDistance < float.MaxValue
            && DetectedPoliceGesture != TrafficPoliceController.GestureType.Idle;

        if (policeDirecting)
        {
            switch (DetectedPoliceGesture)
            {
                case TrafficPoliceController.GestureType.Stop:
                    if (DetectedPoliceDistance <= policeObeyDistance)
                    {
                        BrakeGradual();
                        waitingForPolice = true;
                        return;
                    }
                    maxSpeed = baseMaxSpeed * 0.5f;
                    break;

                case TrafficPoliceController.GestureType.SlowDown:
                    maxSpeed = baseMaxSpeed * 0.33f;
                    break;

                case TrafficPoliceController.GestureType.Go:
                    waitingAtSign = false;
                    signResolved = true;
                    break;
            }
            waitingForPolice = false;
        }

        if (DetectedLightDistance > lightStopDistance)
            committedToIntersection = false;

        if (!policeDirecting && DetectedLightDistance <= lightStopDistance && !ignoringRules)
        {
            if (DetectedLightState == TrafficLightController.LightState.Green)
                committedToIntersection = true;

            if (!committedToIntersection)
            {
                if (DetectedLightState == TrafficLightController.LightState.Red)
                {
                    BrakeGradual();
                    waitingAtLight = true;
                    return;
                }
                if (DetectedLightState == TrafficLightController.LightState.Yellow
                    && DetectedLightDistance > lightStopDistance * 0.5f)
                {
                    BrakeGradual();
                    waitingAtLight = true;
                    return;
                }
            }
            waitingAtLight = false;
        }

        if (!policeDirecting && !ignoringRules && waitingAtSign)
        {
            BrakeGradual();
            waitTimer -= Time.deltaTime;
            if (waitTimer <= 0f)
            {
                waitingAtSign = false;
                signResolved = true;
            }
            return;
        }

        switch (policeDirecting ? TrafficSign.SignType.None : DetectedSignType)
        {
            case TrafficSign.SignType.Stop:
                if (!signResolved && !ignoringRules)
                {
                    BrakeGradual();
                    waitingAtSign = true;
                    waitTimer = 3f;
                    return;
                }
                break;

            case TrafficSign.SignType.Yield:
                if (DetectedObstacleDistance < safeFollowDistance * 1.5f)
                {
                    BrakeGradual();
                    return;
                }
                break;

            case TrafficSign.SignType.SpeedLimit:
                maxSpeed = Mathf.Min(maxSpeed, DetectedSpeedLimit / 3.6f);
                break;

            case TrafficSign.SignType.Priority:
            case TrafficSign.SignType.None:
                signResolved = false;
                break;
        }

        FollowWaypoints();
    }

    private void FollowWaypoints()
    {
        if (waypoints.Count == 0) return;

        if (driverBehavior != null && driverBehavior.IsHesitating())
        {
            BrakeGradual();
            return;
        }

        if (driverBehavior != null && driverBehavior.IsSuddenBraking())
        {
            BrakeEmergency();
            return;
        }

        Transform target = waypoints[currentWaypointIndex];
        Vector3 towardTarget = target.position - transform.position;
        towardTarget.y = 0f;
        float distance = towardTarget.magnitude;

        if (distance > 0.1f)
        {
            Vector3 localTarget = transform.InverseTransformPoint(target.position);
            float steeringAngle = Mathf.Atan2(localTarget.x, localTarget.z) * Mathf.Rad2Deg;
            float noise = driverBehavior != null ? driverBehavior.GetSteeringNoise() : 0f;
            currentSteeringAngle = Mathf.Clamp(steeringAngle + noise, -35f, 35f);
        }

        float effectiveMaxSpeed = driverBehavior != null
            ? driverBehavior.ModifySpeed(maxSpeed) : maxSpeed;
        float effectiveSafeDistance = driverBehavior != null
            ? driverBehavior.ModifySafeDistance(safeFollowDistance) : safeFollowDistance;
        float effectiveAcceleration = acceleration;

        if (DetectedObstacleDistance < effectiveSafeDistance)
        {
            float factor = Mathf.InverseLerp(emergencyBrakeDistance, effectiveSafeDistance, DetectedObstacleDistance);
            currentSpeed = Mathf.Lerp(0f, effectiveMaxSpeed, factor);
            braking = true;
        }
        else
        {
            currentSpeed = Mathf.MoveTowards(currentSpeed, effectiveMaxSpeed, effectiveAcceleration * Time.deltaTime);
            braking = false;
        }

        bool waypointPassed = false;
        if (loopRoute || currentWaypointIndex > 0)
        {
            Transform previous = waypoints[(currentWaypointIndex - 1 + waypoints.Count) % waypoints.Count];
            if (previous != null)
            {
                Vector3 segmentDirection = target.position - previous.position;
                segmentDirection.y = 0f;
                if (segmentDirection.sqrMagnitude > 0.01f)
                {
                    segmentDirection.Normalize();
                    bool beyondPlane = Vector3.Dot(towardTarget, segmentDirection) < 0f;
                    bool headingAlongRoute = Vector3.Dot(transform.forward, segmentDirection) > 0.3f;
                    waypointPassed = beyondPlane && (headingAlongRoute || distance < waypointPassRadius);
                }
            }
        }

        if (distance < waypointReachThreshold || waypointPassed)
        {
            if (!loopRoute && currentWaypointIndex + 1 >= waypoints.Count)
                StartAutoParking();
            else
                currentWaypointIndex = (currentWaypointIndex + 1) % waypoints.Count;
        }
    }

    private void StartAutoParking()
    {
        Debug.Log("[VehicleController] Route finished - starting auto-parking.");
        SetDrivingMode(DrivingMode.Parking);

        if (parkingSystem == null)
            parkingSystem = GetComponent<ParkingSystem>();
        if (parkingSystem == null)
            parkingSystem = gameObject.AddComponent<ParkingSystem>();

        parkingSystem.enabled = true;
        parkingSystem.StartParking();
    }

    private void BrakeGradual()
    {
        currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, brakeForce * Time.deltaTime);
        braking = true;
    }

    private void BrakeEmergency()
    {
        currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, brakeForce * 3f * Time.deltaTime);
        braking = true;

        if (SimulationManager.Instance != null)
            SimulationManager.Instance.RegisterObstacleDetection();
    }

    private void ApplyMovement()
    {
        if (currentSpeed < 0.01f && braking)
        {
            currentSpeed = 0f;
            return;
        }

        float steeringAngleRad = currentSteeringAngle * Mathf.Deg2Rad;
        float turnRadius = Mathf.Abs(steeringAngleRad) > 0.001f
            ? wheelBase / Mathf.Tan(steeringAngleRad)
            : float.MaxValue;

        float angularSpeed = currentSpeed / turnRadius;
        transform.Rotate(Vector3.up, angularSpeed * Mathf.Rad2Deg * Time.deltaTime);

        Vector3 movement = transform.forward * currentSpeed * Time.deltaTime;
        if (VehicleCollisionUtil.BlocksMove(transform, transform.position + movement, movement, bodySize))
        {
            currentSpeed = 0f;
            braking = true;
            return;
        }
        transform.position += movement;

        AlignToGround();
    }

    private static readonly RaycastHit[] groundHits = new RaycastHit[16];

    private void AlignToGround()
    {
        if (!snapToGround) return;

        float currentY = transform.position.y;

        Vector3 rayStart = transform.position + Vector3.up * groundRayMaxDistance;
        float rayLength = groundRayMaxDistance * 2f;

        int count = Physics.RaycastNonAlloc(rayStart, Vector3.down, groundHits,
                                            rayLength, groundLayer);

        float bestY = 0f;
        float bestDelta = float.MaxValue;
        bool found = false;
        for (int i = 0; i < count; i++)
        {
            if (groundHits[i].collider.transform.IsChildOf(transform)) continue;

            float delta = Mathf.Abs(groundHits[i].point.y - currentY);
            if (delta < bestDelta)
            {
                bestDelta = delta;
                bestY = groundHits[i].point.y;
                found = true;
            }
        }

        if (found)
        {
            float targetY = bestY + groundOffset;
            Vector3 position = transform.position;
            float difference = targetY - position.y;

            if (Mathf.Abs(difference) > 0.5f)
                position.y = targetY;
            else
                position.y = Mathf.Lerp(position.y, targetY, groundFollowSpeed * Time.deltaTime);

            transform.position = position;
        }
    }

    public void SetSpeed(float speed)
    {
        currentSpeed = Mathf.Clamp(speed, -maxSpeed, maxSpeed);
        braking = false;
    }

    public void SetSteering(float angle)
    {
        currentSteeringAngle = Mathf.Clamp(angle, -35f, 35f);
    }

    public void StopVehicle()
    {
        currentSpeed = 0f;
        braking = true;
    }
}
