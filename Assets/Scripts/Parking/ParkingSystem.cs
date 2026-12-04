using UnityEngine;
using System.Collections.Generic;

public class ParkingSystem : MonoBehaviour
{
    public enum ParkingPhase
    {
        Idle,
        Scanning,
        ApproachingSpot,
        Aligning,
        Reversing,
        Adjusting,
        Completed,
        Failed
    }

    [Header("Vehicle")]
    [SerializeField] private VehicleController vehicleController;
    [SerializeField] private VehicleLiDAR vehicleLiDAR;
    [SerializeField] private float vehicleLength = 4.5f;
    [SerializeField] private float vehicleWidth = 1.8f;

    [Header("Parking Parameters")]
    [SerializeField] private float scanSpeed = 3f;
    [SerializeField] private float approachSpeed = 2f;
    [SerializeField] private float reverseSpeed = 1.5f;
    [SerializeField] private float alignmentThreshold = 0.3f;
    [SerializeField] private float angleThreshold = 5f;
    [SerializeField] private float maxParkingAttempts = 3;

    [Tooltip("Rotation speed while turning in place during the Aligning phase (deg/sec). " +
             "Kinematic simplification: turning radius is zero at zero speed.")]
    [SerializeField] private float alignRotationSpeed = 45f;

    [Tooltip("Distance from EntryPoint under which the position is considered OK in Aligning.")]
    [SerializeField] private float entryPointTolerance = 0.6f;

    [Header("Scan")]
    [SerializeField] private float scanRange = 15f;

    [Header("Safety")]
    [SerializeField] private float alignTimeout = 15f;
    [SerializeField] private float reverseTimeout = 25f;
    [SerializeField] private float adjustTimeout = 10f;
    [SerializeField] private float rearObstacleStopDistance = 1f;
    [Tooltip("A frontal obstacle under this distance stops the approach (pedestrians etc.).")]
    [SerializeField] private float frontObstacleStopDistance = 2f;

    private ParkingPhase currentPhase = ParkingPhase.Idle;
    private ParkingSpot targetSpot;
    private ParkingSpot[] allSpots;
    private int parkingAttempts;
    private float phaseTimer;

    private readonly HashSet<ParkingSpot> rejectedSpots = new HashSet<ParkingSpot>();

    public ParkingPhase CurrentPhase => currentPhase;
    public ParkingSpot TargetSpot => targetSpot;
    public float ParkingProgress { get; private set; }

    void OnEnable()
    {
        if (vehicleController == null) vehicleController = GetComponent<VehicleController>();
        if (vehicleLiDAR == null) vehicleLiDAR = GetComponent<VehicleLiDAR>();

        allSpots = FindObjectsOfType<ParkingSpot>();
        Debug.Log($"[ParkingSystem] Enabled. Found {allSpots.Length} parking spots.");
    }

    void OnDisable()
    {
        currentPhase = ParkingPhase.Idle;
        targetSpot = null;
    }

    void Update()
    {
        if (SimulationManager.Instance != null && SimulationManager.Instance.IsPaused)
            return;

        switch (currentPhase)
        {
            case ParkingPhase.Scanning:
                UpdateScanning();
                break;
            case ParkingPhase.ApproachingSpot:
                UpdateApproaching();
                break;
            case ParkingPhase.Aligning:
                UpdateAligning();
                break;
            case ParkingPhase.Reversing:
                UpdateReversing();
                break;
            case ParkingPhase.Adjusting:
                UpdateAdjusting();
                break;
        }
    }

    private void ChangePhase(ParkingPhase phase)
    {
        currentPhase = phase;
        phaseTimer = Time.time;
    }

    private float TimeInPhase => Time.time - phaseTimer;

    private void RetryOrFail(string reason)
    {
        vehicleController.StopVehicle();
        vehicleController.SetSteering(0f);
        parkingAttempts++;

        if (parkingAttempts >= maxParkingAttempts)
        {
            Debug.Log($"[ParkingSystem] Spot '{targetSpot?.name}' abandoned - {reason} " +
                      $"(attempt {parkingAttempts}). Rescanning for another spot.");
            if (targetSpot != null)
                rejectedSpots.Add(targetSpot);
            targetSpot = null;
            parkingAttempts = 0;
            ChangePhase(ParkingPhase.Scanning);
        }
        else
        {
            ChangePhase(ParkingPhase.ApproachingSpot);
            Debug.Log($"[ParkingSystem] {reason} - re-approaching entry point (attempt {parkingAttempts}).");
        }
    }

    private void UpdateScanning()
    {
        ParkingProgress = 0.1f;

        vehicleController.SetSpeed(scanSpeed);
        vehicleController.SetSteering(0f);

        if (vehicleLiDAR != null)
            vehicleLiDAR.SetScanMode(VehicleLiDAR.ScanMode.Directional);

        ParkingSpot bestSpot = FindClosestFreeSpot();

        if (bestSpot != null)
        {
            targetSpot = bestSpot;
            ChangePhase(ParkingPhase.ApproachingSpot);
            Debug.Log($"[ParkingSystem] Found free spot: {targetSpot.name}");
        }
    }

    private void UpdateApproaching()
    {
        ParkingProgress = 0.3f;

        if (targetSpot == null)
        {
            ChangePhase(ParkingPhase.Scanning);
            return;
        }

        if (vehicleLiDAR != null &&
            vehicleLiDAR.ClosestObstacleDistance < frontObstacleStopDistance)
        {
            vehicleController.StopVehicle();
            return;
        }

        Vector3 entryPoint = targetSpot.EntryPoint;
        Vector3 towardEntry = entryPoint - vehicleController.transform.position;
        towardEntry.y = 0f;
        float distance = towardEntry.magnitude;

        Vector3 localEntry = vehicleController.transform.InverseTransformPoint(entryPoint);
        float steeringAngle = Mathf.Atan2(localEntry.x, localEntry.z) * Mathf.Rad2Deg;
        vehicleController.SetSteering(steeringAngle);
        vehicleController.SetSpeed(approachSpeed);

        if (distance < 2f)
        {
            vehicleController.StopVehicle();

            if (vehicleLiDAR != null)
                vehicleLiDAR.SetScanMode(VehicleLiDAR.ScanMode.Full360);

            ChangePhase(ParkingPhase.Aligning);
            Debug.Log("[ParkingSystem] Reached entry point, aligning...");
        }
    }

    private void UpdateAligning()
    {
        ParkingProgress = 0.5f;

        if (targetSpot == null)
        {
            ChangePhase(ParkingPhase.Failed);
            return;
        }

        if (TimeInPhase > alignTimeout)
        {
            RetryOrFail("Alignment timed out");
            return;
        }

        Transform vehicleTransform = vehicleController.transform;

        Vector3 towardEntry = targetSpot.EntryPoint - vehicleTransform.position;
        towardEntry.y = 0f;
        if (towardEntry.magnitude > entryPointTolerance)
        {
            Vector3 localEntry = vehicleTransform.InverseTransformPoint(targetSpot.EntryPoint);
            float steeringAngle = Mathf.Atan2(localEntry.x, localEntry.z) * Mathf.Rad2Deg;
            vehicleController.SetSteering(Mathf.Clamp(steeringAngle, -35f, 35f));
            vehicleController.SetSpeed(1f);
            return;
        }

        vehicleController.StopVehicle();
        vehicleController.SetSteering(0f);
        vehicleTransform.rotation = Quaternion.RotateTowards(
            vehicleTransform.rotation, targetSpot.ParkingRotation,
            alignRotationSpeed * Time.deltaTime);

        if (Quaternion.Angle(vehicleTransform.rotation, targetSpot.ParkingRotation) <= angleThreshold)
        {
            ChangePhase(ParkingPhase.Reversing);
            Debug.Log("[ParkingSystem] Aligned, reversing into spot...");
        }
    }

    private void UpdateReversing()
    {
        ParkingProgress = 0.7f;

        if (targetSpot == null)
        {
            ChangePhase(ParkingPhase.Failed);
            return;
        }

        if (TimeInPhase > reverseTimeout)
        {
            RetryOrFail("Reversing timed out");
            return;
        }

        if (vehicleLiDAR != null &&
            vehicleLiDAR.ClosestRearObstacleDistance < rearObstacleStopDistance &&
            !IsPointInTargetSpot(vehicleLiDAR.ClosestRearObstaclePoint))
        {
            RetryOrFail("Obstacle detected behind");
            return;
        }

        Vector3 spotCenter = targetSpot.CenterPoint;
        Vector3 towardCenter = spotCenter - vehicleController.transform.position;
        towardCenter.y = 0f;
        float distance = towardCenter.magnitude;

        Vector3 localCenter = vehicleController.transform.InverseTransformPoint(spotCenter);

        if (localCenter.z > 0.3f)
        {
            vehicleController.StopVehicle();
            ChangePhase(ParkingPhase.Adjusting);
            Debug.Log("[ParkingSystem] Overshot spot center, switching to adjustment...");
            return;
        }

        float steeringAngle = Mathf.Atan2(localCenter.x, Mathf.Abs(localCenter.z)) * Mathf.Rad2Deg;
        vehicleController.SetSteering(Mathf.Clamp(steeringAngle, -35f, 35f));
        vehicleController.SetSpeed(-reverseSpeed);

        if (distance < alignmentThreshold)
        {
            vehicleController.StopVehicle();
            ChangePhase(ParkingPhase.Adjusting);
            Debug.Log("[ParkingSystem] In spot, final adjustments...");
        }
    }

    private void UpdateAdjusting()
    {
        ParkingProgress = 0.9f;

        if (targetSpot == null)
        {
            ChangePhase(ParkingPhase.Failed);
            return;
        }

        if (TimeInPhase > adjustTimeout)
        {
            RetryOrFail("Adjustment timed out");
            return;
        }

        Vector3 spotCenter = targetSpot.CenterPoint;
        Vector3 offset = spotCenter - vehicleController.transform.position;
        offset.y = 0f;

        if (offset.magnitude > 0.1f)
        {
            Vector3 localOffset = vehicleController.transform.InverseTransformDirection(offset);
            float step = localOffset.z >= 0f ? 1f : -1f;
            float speed = offset.magnitude > 0.5f ? 0.5f : 0.2f;
            vehicleController.SetSpeed(speed * step);
            vehicleController.SetSteering(Mathf.Atan2(localOffset.x, Mathf.Abs(localOffset.z)) * Mathf.Rad2Deg);
        }
        else
        {
            vehicleController.StopVehicle();
            vehicleController.SetSteering(0f);

            Transform vehicleTransform = vehicleController.transform;
            float angleDifference = Quaternion.Angle(vehicleTransform.rotation, targetSpot.ParkingRotation);

            if (angleDifference > 2f)
            {
                vehicleTransform.rotation = Quaternion.RotateTowards(
                    vehicleTransform.rotation, targetSpot.ParkingRotation,
                    alignRotationSpeed * 0.5f * Time.deltaTime);
            }
            else
            {
                targetSpot.SetOccupied(true);
                ChangePhase(ParkingPhase.Completed);
                ParkingProgress = 1f;

                if (SimulationManager.Instance != null)
                    SimulationManager.Instance.RegisterParkingCompleted();

                Debug.Log("[ParkingSystem] Parking completed successfully!");
            }
        }
    }

    private bool IsPointInTargetSpot(Vector3 worldPoint)
    {
        if (targetSpot == null) return false;

        Vector3 localPoint = targetSpot.transform.InverseTransformPoint(worldPoint);
        float halfWidth = targetSpot.Width * 0.5f + 0.3f;
        float halfLength = targetSpot.Length * 0.5f + 0.3f;
        return Mathf.Abs(localPoint.x) <= halfWidth && Mathf.Abs(localPoint.z) <= halfLength;
    }

    private ParkingSpot FindClosestFreeSpot()
    {
        ParkingSpot closest = null;
        float closestDistance = float.MaxValue;

        foreach (var spot in allSpots)
        {
            if (rejectedSpots.Contains(spot))
                continue;

            if (!spot.CanFitVehicle(vehicleLength, vehicleWidth))
                continue;

            float distance = Vector3.Distance(
                vehicleController.transform.position, spot.transform.position);

            if (distance < scanRange && distance < closestDistance)
            {
                closestDistance = distance;
                closest = spot;
            }
        }

        return closest;
    }

    public void StartParking()
    {
        if (currentPhase == ParkingPhase.Idle || currentPhase == ParkingPhase.Failed)
        {
            allSpots = FindObjectsOfType<ParkingSpot>();
            rejectedSpots.Clear();
            ChangePhase(ParkingPhase.Scanning);
            parkingAttempts = 0;
            ParkingProgress = 0f;
            Debug.Log($"[ParkingSystem] Parking started: scanning for a free spot ({allSpots.Length} spots known).");
        }
    }

    public void CancelParking()
    {
        currentPhase = ParkingPhase.Idle;
        targetSpot = null;
        vehicleController.StopVehicle();
        ParkingProgress = 0f;
    }
}
