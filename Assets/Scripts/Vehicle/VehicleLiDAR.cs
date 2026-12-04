using UnityEngine;
using UnityEngine.Rendering;

public class VehicleLiDAR : MonoBehaviour
{
    private bool readbackInProgress;
    private int lastRaysSent;
    private bool isDestroyed;
    public enum ScanMode
    {
        Full360,
        FrontalCone,
        Directional
    }

    [Header("LiDAR Configuration")]
    [SerializeField] private int raysPerPulse = 8192;
    [SerializeField] private float scanRadius = 60f;
    [SerializeField] private float pulseInterval = 0.05f;
    [SerializeField] private int maxPoints = 800000;
    [SerializeField] private float pointLifetime = 8f;
    [SerializeField] private float pointSize = 0.03f;

    [Header("Scan Pattern")]
    [SerializeField] private ScanMode scanMode = ScanMode.Full360;
    [SerializeField] private float coneHalfAngle = 60f;
    [SerializeField] private float directionalYaw = 0f;
    [SerializeField] private float directionalPitch = 0f;
    [SerializeField] private float directionalSpread = 30f;

    [Header("Obstacle Detection")]
    [SerializeField] private float obstacleDetectionRange = 40f;
    [SerializeField] private float obstacleAlertRange = 15f;
    [SerializeField] private int obstacleBurstRays = 16384;
    [SerializeField] private float obstacleVerticalBand = 1.0f;
    [SerializeField] private float obstacleConeDot = 0.8f;
    [SerializeField] private int minObstacleHits = 8;
    [SerializeField] private float obstacleClusterWindow = 2f;

    private const float minObstacleDistance = 0.4f;

    [Header("References")]
    [SerializeField] private ComputeShader lidarComputeShader;
    [SerializeField] private Material pointCloudMaterial;
    [SerializeField] private VehicleController vehicleController;
    [SerializeField] private LiDARObjectClassifier classifier;

    struct RayHit
    {
        public Vector3 position;
        public Vector3 normal;
        public float distance;
        public int didHit;
    }

    struct PointData
    {
        public Vector3 position;
        public float birthTime;
        public Vector3 normal;
        public float padding;
    }

    private ComputeBuffer rayDirectionsBuffer;
    private ComputeBuffer rayHitsBuffer;
    private ComputeBuffer pointCloudBuffer;
    private ComputeBuffer indirectArgsBuffer;

    private int writeHead;

    private float lastPulseTime;

    private GeometryBaker geometryBaker;
    private int kernelIndex;
    private RayHit[] readHits;
    private PointData[] pendingNewPoints;

    public int TotalPulsesEmitted { get; private set; }
    public int TotalPointsCreated { get; private set; }
    public long TotalRayTriangleTests { get; private set; }
    public float ClosestObstacleDistance { get; private set; } = float.MaxValue;
    public Vector3 ClosestObstaclePoint { get; private set; }
    public float ClosestRearObstacleDistance { get; private set; } = float.MaxValue;
    public Vector3 ClosestRearObstaclePoint { get; private set; }

    private float dispatchStartTime;
    private int lastTrianglesSent;
    private double accumulatedPulseMs;
    private int measuredPulseCount;
    private float lastTimingLogTime;
    private float lastNearObstacleLogTime;

    void Awake()
    {
        geometryBaker = GetComponent<GeometryBaker>();
        if (geometryBaker == null)
            geometryBaker = gameObject.AddComponent<GeometryBaker>();

        raysPerPulse = Mathf.CeilToInt(raysPerPulse / 64f) * 64;
        Debug.Log($"[VehicleLiDAR] raysPerPulse rounded to {raysPerPulse}");
        Debug.Log($"[VehicleLiDAR] GPU: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}) | " +
                  $"compute shaders supported: {SystemInfo.supportsComputeShaders}");

        kernelIndex = lidarComputeShader.FindKernel("CSRaycast");

        rayDirectionsBuffer = new ComputeBuffer(raysPerPulse, 12);
        rayHitsBuffer = new ComputeBuffer(raysPerPulse, 32);
        pointCloudBuffer = new ComputeBuffer(maxPoints, 32);

        indirectArgsBuffer = new ComputeBuffer(1, 5 * sizeof(uint), ComputeBufferType.IndirectArguments);
        uint[] args = new uint[5] { (uint)maxPoints, 1, 0, 0, 0 };
        indirectArgsBuffer.SetData(args);

        readHits = new RayHit[raysPerPulse];
        pendingNewPoints = new PointData[raysPerPulse];

        PointData[] initialData = new PointData[maxPoints];
        for (int i = 0; i < maxPoints; i++)
            initialData[i].birthTime = -9999f;
        pointCloudBuffer.SetData(initialData);
    }

    void Update()
    {
        if (SimulationManager.Instance != null && SimulationManager.Instance.IsPaused)
            return;

        if (!readbackInProgress && Time.time - lastPulseTime >= pulseInterval)
        {
            EmitPulse(scanMode, 0);
            lastPulseTime = Time.time;
        }
    }

    void LateUpdate()
    {
        if (pointCloudMaterial == null || indirectArgsBuffer == null || pointCloudBuffer == null) return;

        pointCloudMaterial.SetBuffer("_PointCloud", pointCloudBuffer);
        pointCloudMaterial.SetFloat("_PointSize", pointSize);
        pointCloudMaterial.SetFloat("_Lifetime", pointLifetime);
        pointCloudMaterial.SetFloat("_CurrentTime", Time.time);

        Graphics.DrawProceduralIndirect(
            pointCloudMaterial,
            new Bounds(Vector3.zero, Vector3.one * 10000f),
            MeshTopology.Points,
            indirectArgsBuffer
        );
    }

    private Vector3[] fibonacciCache;
    private Vector3[] tempDirections;

    private Vector3[] EnsureTempSpace(int count)
    {
        if (tempDirections == null || tempDirections.Length < count)
            tempDirections = new Vector3[count];
        return tempDirections;
    }

    private Vector3[] GenerateFibonacciSphere(int count)
    {
        if (fibonacciCache != null && fibonacciCache.Length == count)
            return fibonacciCache;

        Vector3[] directions = new Vector3[count];
        float goldenRatio = (1f + Mathf.Sqrt(5f)) / 2f;
        float goldenAngle = 2f * Mathf.PI / goldenRatio;

        for (int i = 0; i < count; i++)
        {
            float cosTheta = 1f - 2f * i / (float)(count - 1);
            float sinTheta = Mathf.Sqrt(1f - cosTheta * cosTheta);
            float phi = goldenAngle * i;

            directions[i] = new Vector3(
                sinTheta * Mathf.Cos(phi),
                cosTheta,
                sinTheta * Mathf.Sin(phi)
            );
        }
        fibonacciCache = directions;
        return directions;
    }

    private Vector3[] GenerateFrontalCone(int count, float halfAngle)
    {
        Vector3[] directions = EnsureTempSpace(count);
        float goldenRatio = (1f + Mathf.Sqrt(5f)) / 2f;
        float goldenAngle = 2f * Mathf.PI / goldenRatio;
        float cosLimit = Mathf.Cos(halfAngle * Mathf.Deg2Rad);

        int generated = 0;
        int sampleAttempt = 0;

        while (generated < count)
        {
            float cosTheta = 1f - 2f * sampleAttempt / (float)(count * 4);
            float sinTheta = Mathf.Sqrt(1f - cosTheta * cosTheta);
            float phi = goldenAngle * sampleAttempt;
            sampleAttempt++;

            Vector3 localDirection = new Vector3(
                sinTheta * Mathf.Cos(phi),
                sinTheta * Mathf.Sin(phi),
                cosTheta
            );

            if (localDirection.z >= cosLimit)
            {
                directions[generated] = transform.TransformDirection(localDirection);
                generated++;
            }

            if (sampleAttempt > count * 10) break;
        }

        for (int i = generated; i < count; i++)
        {
            float t = (float)i / count;
            float angle = t * halfAngle * Mathf.Deg2Rad;
            float azimuth = goldenAngle * i;
            directions[i] = transform.TransformDirection(new Vector3(
                Mathf.Sin(angle) * Mathf.Cos(azimuth),
                Mathf.Sin(angle) * Mathf.Sin(azimuth),
                Mathf.Cos(angle)
            ));
        }

        return directions;
    }

    private Vector3[] GenerateDirectional(int count, float yaw, float pitch, float spread)
    {
        Vector3[] directions = EnsureTempSpace(count);
        Quaternion directionRotation = Quaternion.Euler(pitch, yaw, 0f);
        float goldenRatio = (1f + Mathf.Sqrt(5f)) / 2f;
        float goldenAngle = 2f * Mathf.PI / goldenRatio;
        float spreadRad = spread * Mathf.Deg2Rad;

        for (int i = 0; i < count; i++)
        {
            float t = (float)i / count;
            float angle = t * spreadRad;
            float azimuth = goldenAngle * i;

            Vector3 localDirection = new Vector3(
                Mathf.Sin(angle) * Mathf.Cos(azimuth),
                Mathf.Sin(angle) * Mathf.Sin(azimuth),
                Mathf.Cos(angle)
            );

            directions[i] = transform.TransformDirection(directionRotation * localDirection);
        }

        return directions;
    }

    public void EmitPulse(ScanMode mode, int rayCountOverride)
    {
        if (geometryBaker.TriangleBuffer == null || geometryBaker.TriangleCount == 0)
            return;

        int triangleCount;
        ComputeBuffer triangleBuffer = geometryBaker.GetCulledTriangleBuffer(transform.position, scanRadius, out triangleCount);
        if (triangleBuffer == null || triangleCount == 0)
            return;

        int rayCount = rayCountOverride > 0 ? rayCountOverride : raysPerPulse;
        rayCount = Mathf.CeilToInt(rayCount / 64f) * 64;

        if (rayCount > rayDirectionsBuffer.count)
        {
            rayDirectionsBuffer.Release();
            rayHitsBuffer.Release();
            rayDirectionsBuffer = new ComputeBuffer(rayCount, 12);
            rayHitsBuffer = new ComputeBuffer(rayCount, 32);
            readHits = new RayHit[rayCount];
            pendingNewPoints = new PointData[rayCount];
        }

        Vector3[] directions;
        switch (mode)
        {
            case ScanMode.FrontalCone:
                directions = GenerateFrontalCone(rayCount, coneHalfAngle);
                break;
            case ScanMode.Directional:
                directions = GenerateDirectional(rayCount, directionalYaw, directionalPitch, directionalSpread);
                break;
            default:
                directions = GenerateFibonacciSphere(rayCount);
                break;
        }

        rayDirectionsBuffer.SetData(directions, 0, 0, rayCount);

        lidarComputeShader.SetBuffer(kernelIndex, "_RayDirections", rayDirectionsBuffer);
        lidarComputeShader.SetBuffer(kernelIndex, "_RayHits", rayHitsBuffer);
        lidarComputeShader.SetBuffer(kernelIndex, "_Triangles", triangleBuffer);
        lidarComputeShader.SetVector("_RayOrigin", transform.position);
        lidarComputeShader.SetFloat("_MaxDistance", scanRadius);
        lidarComputeShader.SetInt("_RayCount", rayCount);
        lidarComputeShader.SetInt("_TriangleCount", triangleCount);

        int threadGroups = rayCount / 64;
        lidarComputeShader.Dispatch(kernelIndex, threadGroups, 1, 1);

        lastRaysSent = rayCount;
        lastTrianglesSent = triangleCount;
        dispatchStartTime = Time.realtimeSinceStartup;
        readbackInProgress = true;
        AsyncGPUReadback.Request(rayHitsBuffer, rayCount * 32, 0, OnReadbackComplete);
    }

    private void OnReadbackComplete(AsyncGPUReadbackRequest request)
    {
        if (isDestroyed || this == null) return;

        readbackInProgress = false;
        if (request.hasError) return;

        accumulatedPulseMs += (Time.realtimeSinceStartup - dispatchStartTime) * 1000.0;
        measuredPulseCount++;
        if (Time.time - lastTimingLogTime >= 2f)
        {
            double avgMs = accumulatedPulseMs / measuredPulseCount;
            Debug.Log($"[VehicleLiDAR] GPU pulse avg: {avgMs:F1} ms " +
                      $"({lastRaysSent:N0} rays x {lastTrianglesSent:N0} culled tris, " +
                      $"{measuredPulseCount} pulses / {Time.time - lastTimingLogTime:F1}s)");
            accumulatedPulseMs = 0;
            measuredPulseCount = 0;
            lastTimingLogTime = Time.time;
        }

        var data = request.GetData<RayHit>();
        int rayCount = Mathf.Min(lastRaysSent, data.Length);
        for (int i = 0; i < rayCount; i++) readHits[i] = data[i];

        int hitCount = 0;
        float currentTime = Time.time;
        float nearestFrontDistance = float.MaxValue;
        Vector3 nearestFrontPoint = Vector3.zero;
        float nearestRearDistance = float.MaxValue;
        Vector3 nearestRearPoint = Vector3.zero;

        const float minValidDistance = 2.5f;

        Vector3 horizontalForward = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;

        for (int i = 0; i < rayCount; i++)
        {
            if (readHits[i].didHit != 1) continue;

            if (readHits[i].distance >= minValidDistance)
            {
                pendingNewPoints[hitCount] = new PointData
                {
                    position = readHits[i].position,
                    birthTime = currentTime,
                    normal = readHits[i].normal,
                    padding = 0f
                };
                hitCount++;
            }

            if (readHits[i].distance < minObstacleDistance) continue;

            Vector3 towardHit = readHits[i].position - transform.position;

            if (Mathf.Abs(towardHit.y) > obstacleVerticalBand) continue;

            if (Mathf.Abs(readHits[i].normal.y) > 0.7f) continue;

            Vector3 horizontalTowardHit = new Vector3(towardHit.x, 0f, towardHit.z);
            if (horizontalTowardHit.sqrMagnitude < 0.0001f) continue;

            float forwardDot = Vector3.Dot(horizontalTowardHit.normalized, horizontalForward);
            float horizontalDistance = horizontalTowardHit.magnitude;

            if (forwardDot > obstacleConeDot)
            {
                if (horizontalDistance < nearestFrontDistance)
                {
                    nearestFrontDistance = horizontalDistance;
                    nearestFrontPoint = readHits[i].position;
                }
            }
            else if (forwardDot < -obstacleConeDot)
            {
                if (horizontalDistance < nearestRearDistance)
                {
                    nearestRearDistance = horizontalDistance;
                    nearestRearPoint = readHits[i].position;
                }
            }
        }

        if (nearestFrontDistance < float.MaxValue &&
            CountClusterHits(rayCount, horizontalForward, nearestFrontDistance) < minObstacleHits)
        {
            nearestFrontDistance = float.MaxValue;
            nearestFrontPoint = Vector3.zero;
        }
        if (nearestRearDistance < float.MaxValue &&
            CountClusterHits(rayCount, -horizontalForward, nearestRearDistance) < minObstacleHits)
        {
            nearestRearDistance = float.MaxValue;
            nearestRearPoint = Vector3.zero;
        }

        ClosestObstacleDistance = nearestFrontDistance;
        ClosestObstaclePoint = nearestFrontPoint;
        ClosestRearObstacleDistance = nearestRearDistance;
        ClosestRearObstaclePoint = nearestRearPoint;

        if (nearestFrontDistance < 2f && Time.time - lastNearObstacleLogTime >= 2f)
        {
            lastNearObstacleLogTime = Time.time;
            Vector3 localPoint = transform.InverseTransformPoint(nearestFrontPoint);
            Debug.Log($"[VehicleLiDAR] NEAR obstacle {nearestFrontDistance:F2} m ahead - " +
                      $"local(x={localPoint.x:F2}, y={localPoint.y:F2}, z={localPoint.z:F2}) world={nearestFrontPoint}", this);
        }

        if (vehicleController != null)
            vehicleController.DetectedObstacleDistance = nearestFrontDistance;

        if (classifier != null)
            classifier.ProcessHits(transform.position);

        if (hitCount > 0)
            WriteToCircularBuffer(pendingNewPoints, hitCount);

        TotalPulsesEmitted++;
        TotalPointsCreated += hitCount;
        TotalRayTriangleTests += (long)rayCount * lastTrianglesSent;

        if (SimulationManager.Instance != null)
            SimulationManager.Instance.RegisterPulse(rayCount, hitCount, lastTrianglesSent);
    }

    private int CountClusterHits(int rayCount, Vector3 horizontalDirection, float nearDistance)
    {
        int clusterHits = 0;
        for (int i = 0; i < rayCount; i++)
        {
            if (readHits[i].didHit != 1) continue;
            if (readHits[i].distance < minObstacleDistance) continue;

            Vector3 towardHit = readHits[i].position - transform.position;
            if (Mathf.Abs(towardHit.y) > obstacleVerticalBand) continue;

            if (Mathf.Abs(readHits[i].normal.y) > 0.7f) continue;

            Vector3 horizontalTowardHit = new Vector3(towardHit.x, 0f, towardHit.z);
            if (horizontalTowardHit.sqrMagnitude < 0.0001f) continue;

            if (Vector3.Dot(horizontalTowardHit.normalized, horizontalDirection) <= obstacleConeDot) continue;

            if (horizontalTowardHit.magnitude <= nearDistance + obstacleClusterWindow)
                clusterHits++;
        }
        return clusterHits;
    }

    private void WriteToCircularBuffer(PointData[] points, int count)
    {
        int remaining = maxPoints - writeHead;

        if (count <= remaining)
        {
            pointCloudBuffer.SetData(points, 0, writeHead, count);
        }
        else
        {
            int firstChunk = remaining;
            int secondChunk = count - firstChunk;
            pointCloudBuffer.SetData(points, 0, writeHead, firstChunk);
            pointCloudBuffer.SetData(points, firstChunk, 0, secondChunk);
        }

        writeHead = (writeHead + count) % maxPoints;
    }

    public void RequestObstacleBurst()
    {
        EmitPulse(ScanMode.FrontalCone, obstacleBurstRays);
    }

    public void SetScanMode(ScanMode mode)
    {
        scanMode = mode;
    }

    void OnDestroy()
    {
        isDestroyed = true;
        AsyncGPUReadback.WaitAllRequests();
        rayDirectionsBuffer?.Release();
        rayHitsBuffer?.Release();
        pointCloudBuffer?.Release();
        indirectArgsBuffer?.Release();
    }
}
