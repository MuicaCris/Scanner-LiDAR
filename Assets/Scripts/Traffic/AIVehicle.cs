using UnityEngine;
using System.Collections.Generic;

public class AIVehicle : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float maxSpeed = 10f;
    [SerializeField] private float acceleration = 4f;
    [SerializeField] private float brakeForce = 8f;
    [SerializeField] private float steeringSpeed = 45f;
    [SerializeField] private float wheelBase = 2.5f;
    [Tooltip("Body box (width, height, length) used for vehicle-vehicle blocking.")]
    [SerializeField] private Vector3 bodySize = new Vector3(1.8f, 1.2f, 4.5f);

    [Header("Waypoints")]
    [SerializeField] private List<Transform> waypoints = new List<Transform>();
    [SerializeField] private float waypointReachThreshold = 2f;
    [Tooltip("A missed waypoint still counts as reached once the car is past it but closer than this (prevents U-turns after running a light/sign).")]
    [SerializeField] private float waypointPassRadius = 8f;
    [SerializeField] private bool loop = true;
    [Tooltip("On start, teleport the car onto the first waypoint and aim it at the second, so it begins on the route.")]
    [SerializeField] private bool startAtFirstWaypoint = true;

    [Header("Traffic Awareness")]
    [SerializeField] private float detectionRange = 20f;
    [SerializeField] private float safeDistance = 6f;
    [SerializeField] private float emergencyBrakeDistance = 2.5f;
    [SerializeField] private float lightStopDistance = 14f;

    [Header("Vehicle Encounters (outcome rolled once when two AI cars meet)")]
    [SerializeField] private float encounterTriggerRange = 10f;
    [Tooltip("Base accident probability; scaled up by both drivers' Markov states.")]
    [SerializeField, Range(0f, 1f)] private float accidentChance = 0.06f;
    [SerializeField, Range(0f, 1f)] private float oneYieldsChance = 0.42f;
    [SerializeField, Range(0f, 1f)] private float bothStopChance = 0.27f;
    [SerializeField] private float yieldDuration = 2.5f;
    [SerializeField] private float accidentDuration = 8f;
    [SerializeField] private float encounterCooldown = 12f;

    [Header("Visual")]
    [SerializeField] private Renderer bodyRenderer;
    [SerializeField] private Color vehicleColor = Color.blue;
    [SerializeField] private Renderer brakeLightRenderer;

    [Header("Driver Behavior")]
    [SerializeField] private DriverBehaviorMarkov driverBehavior;

    [Header("Model Orientation (fixes face-down / sideways models)")]
    [Tooltip("Assign the visual mesh child (NOT the root). Its local rotation is forced every frame.")]
    [SerializeField] private Transform modelTransform;
    [Tooltip("Tune live in Play mode until the car stands upright facing +Z. Try X=90 or X=-90.")]
    [SerializeField] private Vector3 modelLocalEuler = Vector3.zero;

    [Header("Ground Snapping (terrain with Y levels)")]
    [SerializeField] private bool snapToGround = true;
    [SerializeField] private LayerMask groundLayer = ~0;
    [SerializeField] private float groundRayMaxDistance = 10f;
    [SerializeField] private float groundOffset = 0.1f;
    [SerializeField] private float groundFollowSpeed = 10f;

    [Header("Proximity Activation (sleep until the main car is near)")]
    [Tooltip("If on, this car stays frozen (parked) until the main vehicle gets close, so a few cars can cover the whole map.")]
    [SerializeField] private bool activateNearMainVehicleOnly = true;
    [SerializeField] private float activationRange = 60f;
    [Tooltip("Must be larger than Activation Range: the car only goes back to sleep beyond this, so it doesn't flicker at the boundary.")]
    [SerializeField] private float deactivationRange = 80f;
    [Tooltip("Auto-filled with the VehicleController vehicle if left empty.")]
    [SerializeField] private Transform mainVehicle;
    [SerializeField] private float proximityCheckInterval = 0.5f;

    private float currentSpeed;
    private float currentSteeringAngle;
    private int currentWaypointIndex;
    private bool braking;
    private bool stopped;
    private bool active = true;

    private bool dormant;
    private float nextProximityCheckTime;
    public bool IsDormant => dormant;

    private float encounterHoldUntil;
    private float encounterCooldownUntil;
    public bool IsInAccident { get; private set; }

    [Header("Traffic Signs")]
    [SerializeField] private float stopSignWaitDuration = 3f;
    [SerializeField] private float stopSignTriggerDistance = 10f;
    private TrafficSign awaitedSign;
    private float signWaitUntil;
    private TrafficSign clearedSign;

    private TrafficLightController committedTrafficLight;
    private TrafficLightController waitingRedLight;

    public float CurrentSpeed => currentSpeed;
    public bool IsBraking => braking;

    private float baseMaxSpeed;

    private Vector3 modelLocalPosition;

    void Start()
    {
        baseMaxSpeed = maxSpeed;

        if (driverBehavior == null)
        {
            driverBehavior = GetComponent<DriverBehaviorMarkov>();
            if (driverBehavior == null)
                driverBehavior = gameObject.AddComponent<DriverBehaviorMarkov>();
        }

        if (modelTransform != null && modelTransform != transform)
        {
            Vector3 localPosition = modelTransform.localPosition;
            if (Mathf.Abs(localPosition.x) > 0.5f || Mathf.Abs(localPosition.z) > 0.5f)
                Debug.LogWarning($"[AIVehicle] '{name}': visual model was offset by ({localPosition.x:F1}, {localPosition.z:F1}) " +
                                 $"from the root — recentering it. To reposition the car, move the ROOT " +
                                 $"object '{name}', not the model child.", this);
            modelLocalPosition = new Vector3(0f, localPosition.y, 0f);
        }

        if (startAtFirstWaypoint)
            PlaceAtFirstWaypoint();

        if (bodyRenderer != null)
        {
            bodyRenderer.material.color = vehicleColor;
            bodyRenderer.material.SetColor("_EmissionColor", vehicleColor * 0.3f);
        }

        if (activateNearMainVehicleOnly)
        {
            if (mainVehicle == null)
            {
                VehicleController foundController = FindObjectOfType<VehicleController>();
                if (foundController != null)
                    mainVehicle = foundController.transform;
            }

            if (mainVehicle != null)
            {
                dormant = true;
                if (driverBehavior != null) driverBehavior.enabled = false;
                nextProximityCheckTime = Time.time + Random.value * proximityCheckInterval;
            }
            else
            {
                Debug.LogWarning($"[AIVehicle] '{name}': no VehicleController found for proximity " +
                                 $"activation - staying always active.", this);
            }
        }
    }

    private void PlaceAtFirstWaypoint()
    {
        if (waypoints.Count == 0 || waypoints[0] == null) return;

        transform.position = waypoints[0].position;

        if (waypoints.Count > 1 && waypoints[1] != null)
        {
            Vector3 direction = waypoints[1].position - waypoints[0].position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
            currentWaypointIndex = 1;
        }
        else
        {
            currentWaypointIndex = 0;
        }
    }

    void Update()
    {
        if (!active) return;
        if (SimulationManager.Instance != null && SimulationManager.Instance.IsPaused) return;

        UpdateProximityActivation();
        if (dormant) return;

        if (waypoints.Count == 0) return;

        maxSpeed = baseMaxSpeed;

        CheckTrafficRules();
        NavigateToWaypoint();
        ApplyMovement();
        UpdateBrakeLights();
    }

    void LateUpdate()
    {
        if (modelTransform != null && modelTransform != transform)
        {
            modelTransform.localRotation = Quaternion.Euler(modelLocalEuler);
            modelTransform.localPosition = modelLocalPosition;
        }
        else if (modelTransform == transform)
            Debug.LogWarning($"[AIVehicle] '{name}': Model Transform is the root — that breaks " +
                             $"steering. Assign the visual CHILD instead (or leave it empty).", this);
    }

    private void UpdateProximityActivation()
    {
        if (!activateNearMainVehicleOnly || mainVehicle == null) return;
        if (Time.time < nextProximityCheckTime) return;

        nextProximityCheckTime = Time.time + proximityCheckInterval;
        float distance = Vector3.Distance(transform.position, mainVehicle.position);

        if (dormant)
        {
            if (distance < activationRange)
            {
                dormant = false;
                if (driverBehavior != null) driverBehavior.enabled = true;
                Debug.Log($"[AIVehicle] '{name}' activated (main vehicle at {distance:F0} m)", this);
            }
        }
        else if (distance > Mathf.Max(deactivationRange, activationRange))
        {
            dormant = true;
            currentSpeed = 0f;
            braking = false;
            stopped = false;
            UpdateBrakeLights();
            if (driverBehavior != null) driverBehavior.enabled = false;
            Debug.Log($"[AIVehicle] '{name}' dormant (main vehicle at {distance:F0} m)", this);
        }
    }

    private void CheckTrafficRules()
    {
        stopped = false;

        bool ignoringRules = driverBehavior != null && driverBehavior.IsIgnoringRules();
        float effectiveSafeDistance = driverBehavior != null
            ? driverBehavior.ModifySafeDistance(safeDistance) : safeDistance;

        bool policeDirecting = false;
        TrafficPoliceController[] policeOfficers = TrafficObjectCache.Police;
        foreach (var policeOfficer in policeOfficers)
        {
            if (!policeOfficer.IsVehicleInRange(transform.position)) continue;
            if (policeOfficer.CurrentGesture == TrafficPoliceController.GestureType.Idle) continue;

            Vector3 towardPolice = policeOfficer.transform.position - transform.position;
            towardPolice.y = 0f;
            bool policeAhead = Vector3.Dot(transform.forward, towardPolice.normalized) > 0.1f;

            if (!policeAhead) continue;

            policeDirecting = true;

            if (policeOfficer.CurrentGesture == TrafficPoliceController.GestureType.Stop)
            {
                if (towardPolice.magnitude < effectiveSafeDistance * 3f)
                {
                    stopped = true;
                    return;
                }
            }
            else if (policeOfficer.CurrentGesture == TrafficPoliceController.GestureType.SlowDown)
            {
                maxSpeed = Mathf.Min(maxSpeed, baseMaxSpeed * 0.33f);
            }
            break;
        }

        if (!policeDirecting && !ignoringRules)
        {
            if (committedTrafficLight != null)
            {
                Vector3 towardCommittedLight = committedTrafficLight.transform.position - transform.position;
                towardCommittedLight.y = 0f;
                if (towardCommittedLight.magnitude > lightStopDistance ||
                    Vector3.Dot(transform.forward, towardCommittedLight.normalized) <= 0.1f)
                    committedTrafficLight = null;
            }

            if (waitingRedLight != null)
            {
                Vector3 towardWaitingLight = waitingRedLight.transform.position - transform.position;
                towardWaitingLight.y = 0f;

                if (waitingRedLight.CurrentState == TrafficLightController.LightState.Green)
                {
                    committedTrafficLight = waitingRedLight;
                    waitingRedLight = null;
                }
                else if (Vector3.Dot(transform.forward, towardWaitingLight.normalized) <= 0.1f ||
                         towardWaitingLight.magnitude > lightStopDistance * 1.5f)
                {
                    waitingRedLight = null;
                }
                else
                {
                    stopped = true;
                    return;
                }
            }

            TrafficLightController[] trafficLights = TrafficObjectCache.Lights;
            foreach (var trafficLight in trafficLights)
            {
                if (!trafficLight.AppliesTo(transform.position)) continue;

                Vector3 towardTrafficLight = trafficLight.transform.position - transform.position;
                towardTrafficLight.y = 0f;

                if (Vector3.Dot(transform.forward, towardTrafficLight.normalized) <= 0.1f) continue;
                if (towardTrafficLight.magnitude >= lightStopDistance) continue;

                if (trafficLight.CurrentState == TrafficLightController.LightState.Green)
                {
                    committedTrafficLight = trafficLight;
                    continue;
                }

                if (trafficLight == committedTrafficLight) continue;

                waitingRedLight = trafficLight;
                stopped = true;
                return;
            }
        }

        if (!policeDirecting && !ignoringRules)
        {
            if (awaitedSign != null)
            {
                if (TrafficObjectCache.IsPoliceControlled(awaitedSign.transform.position) ||
                    Time.time >= signWaitUntil)
                {
                    clearedSign = awaitedSign;
                    awaitedSign = null;
                }
                else
                {
                    stopped = true;
                    return;
                }
            }

            TrafficSign[] signs = TrafficObjectCache.Signs;
            foreach (var sign in signs)
            {
                if ((sign.Type == TrafficSign.SignType.Stop || sign.Type == TrafficSign.SignType.Yield)
                    && TrafficObjectCache.IsPoliceControlled(sign.transform.position)) continue;

                if (!sign.IsVehicleInRange(transform.position))
                {
                    if (sign == clearedSign) clearedSign = null;
                    continue;
                }

                float distance = Vector3.Distance(transform.position, sign.transform.position);

                switch (sign.Type)
                {
                    case TrafficSign.SignType.Stop:
                        if (sign == clearedSign) break;
                        if (distance < stopSignTriggerDistance)
                        {
                            awaitedSign = sign;
                            signWaitUntil = Time.time + stopSignWaitDuration;
                            stopped = true;
                            return;
                        }
                        break;

                    case TrafficSign.SignType.Yield:
                        if (distance < effectiveSafeDistance * 1.5f && IsVehicleAheadNearby(effectiveSafeDistance * 1.5f))
                        {
                            stopped = true;
                            return;
                        }
                        maxSpeed = Mathf.Min(maxSpeed, baseMaxSpeed * 0.5f);
                        break;

                    case TrafficSign.SignType.SpeedLimit:
                        maxSpeed = Mathf.Min(maxSpeed, sign.SpeedLimitValue / 3.6f);
                        break;

                    case TrafficSign.SignType.NoEntry:
                        if (distance < effectiveSafeDistance * 1.5f)
                        {
                            stopped = true;
                            return;
                        }
                        break;
                }
            }
        }

        RaycastHit hit;
        if (Physics.Raycast(transform.position + Vector3.up * 0.5f, transform.forward, out hit, detectionRange))
        {
            AIVehicle otherVehicle = hit.collider.GetComponentInParent<AIVehicle>();
            VehicleController playerVehicle = hit.collider.GetComponentInParent<VehicleController>();

            if (otherVehicle != null || playerVehicle != null)
            {
                if (otherVehicle != null && otherVehicle != this && hit.distance < encounterTriggerRange)
                    TryStartEncounter(otherVehicle);

                if (hit.distance < emergencyBrakeDistance)
                {
                    stopped = true;
                    return;
                }
                else if (hit.distance < effectiveSafeDistance)
                {
                    float aheadSpeed = otherVehicle != null ? otherVehicle.CurrentSpeed : 0f;
                    maxSpeed = Mathf.Min(maxSpeed, aheadSpeed);
                }
            }
        }
    }

    private bool IsVehicleAheadNearby(float radius)
    {
        RaycastHit hit;
        if (Physics.Raycast(transform.position + Vector3.up * 0.5f, transform.forward, out hit, radius))
        {
            return hit.collider.GetComponentInParent<AIVehicle>() != null
                || hit.collider.GetComponentInParent<VehicleController>() != null;
        }
        return false;
    }

    private void TryStartEncounter(AIVehicle other)
    {
        if (Time.time < encounterCooldownUntil || Time.time < other.encounterCooldownUntil)
            return;

        if (currentSpeed < 1f)
            return;

        float cooldownEnd = Time.time + encounterCooldown;
        encounterCooldownUntil = cooldownEnd;
        other.encounterCooldownUntil = cooldownEnd;

        float risk = Mathf.Clamp01(accidentChance * StateRiskFactor() * other.StateRiskFactor());
        float u = Random.value;

        if (u < risk)
        {
            StartAccident();
            other.StartAccident();
            Debug.Log($"[AIVehicle] ACCIDENT: '{name}' and '{other.name}' collided " +
                      $"(risk={risk:P0}, states: {DescribeState()} vs {other.DescribeState()})", this);
        }
        else if (u < risk + bothStopChance)
        {
            HoldFor(yieldDuration);
            other.HoldFor(yieldDuration + Random.Range(1.5f, 3f));
            Debug.Log($"[AIVehicle] Encounter: '{name}' and '{other.name}' both stop, then continue", this);
        }
        else if (u < risk + bothStopChance + oneYieldsChance)
        {
            AIVehicle yieldingVehicle = Random.value < 0.5f ? this : other;
            yieldingVehicle.HoldFor(yieldDuration);
            Debug.Log($"[AIVehicle] Encounter: '{yieldingVehicle.name}' yields and lets the other pass", this);
        }
    }

    private float StateRiskFactor()
    {
        if (driverBehavior == null) return 1f;
        switch (driverBehavior.CurrentState)
        {
            case DriverBehaviorMarkov.DriverState.Aggressive: return 2.5f;
            case DriverBehaviorMarkov.DriverState.Distracted: return 2.0f;
            case DriverBehaviorMarkov.DriverState.Drowsy: return 1.8f;
            case DriverBehaviorMarkov.DriverState.Cautious: return 0.4f;
            default: return 1f;
        }
    }

    private string DescribeState()
    {
        return driverBehavior != null ? driverBehavior.CurrentState.ToString() : "n/a";
    }

    private void HoldFor(float duration)
    {
        encounterHoldUntil = Mathf.Max(encounterHoldUntil, Time.time + duration);
    }

    private void StartAccident()
    {
        IsInAccident = true;
        HoldFor(accidentDuration);
        currentSpeed = 0f;
        transform.Rotate(Vector3.up, Random.Range(-15f, 15f));
    }

    private void NavigateToWaypoint()
    {
        bool hesitating = driverBehavior != null && driverBehavior.IsHesitating();
        bool suddenBraking = driverBehavior != null && driverBehavior.IsSuddenBraking();

        bool holdingEncounter = Time.time < encounterHoldUntil;
        if (IsInAccident && !holdingEncounter)
            IsInAccident = false;

        if (stopped || hesitating || suddenBraking || holdingEncounter)
        {
            float effectiveBrakeForce = driverBehavior != null
                ? driverBehavior.ModifyBrakeForce(brakeForce) : brakeForce;
            if (suddenBraking) effectiveBrakeForce *= 2f;

            currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, effectiveBrakeForce * Time.deltaTime);
            braking = true;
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
        currentSpeed = Mathf.MoveTowards(currentSpeed, effectiveMaxSpeed, acceleration * Time.deltaTime);
        braking = false;

        bool waypointPassed = false;
        if (loop || currentWaypointIndex > 0)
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
            currentWaypointIndex++;
            if (currentWaypointIndex >= waypoints.Count)
            {
                if (loop)
                    currentWaypointIndex = 0;
                else
                {
                    active = false;
                    currentSpeed = 0f;
                }
            }
        }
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

    private void UpdateBrakeLights()
    {
        if (brakeLightRenderer == null) return;

        if (braking || stopped)
        {
            brakeLightRenderer.material.color = Color.red;
            brakeLightRenderer.material.SetColor("_EmissionColor", Color.red * 3f);
        }
        else
        {
            brakeLightRenderer.material.color = new Color(0.3f, 0f, 0f);
            brakeLightRenderer.material.SetColor("_EmissionColor", Color.black);
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = vehicleColor;

        for (int i = 0; i < waypoints.Count; i++)
        {
            if (waypoints[i] == null) continue;
            Gizmos.DrawSphere(waypoints[i].position, 0.5f);

            if (i < waypoints.Count - 1 && waypoints[i + 1] != null)
                Gizmos.DrawLine(waypoints[i].position, waypoints[i + 1].position);
        }

        if (loop && waypoints.Count > 1 && waypoints[0] != null && waypoints[waypoints.Count - 1] != null)
            Gizmos.DrawLine(waypoints[waypoints.Count - 1].position, waypoints[0].position);

        Gizmos.color = Color.yellow;
        Gizmos.DrawRay(transform.position + Vector3.up * 0.5f, transform.forward * detectionRange);
    }
}
