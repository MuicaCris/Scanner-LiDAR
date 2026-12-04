using UnityEngine;
using System.Collections.Generic;

public class LiDARObjectClassifier : MonoBehaviour
{
    public enum ObjectCategory
    {
        Unknown,
        Road,
        Vehicle,
        TrafficLight,
        TrafficSign,
        PoliceOfficer,
        Pedestrian,
        Building
    }

    public struct ClassifiedObject
    {
        public ObjectCategory category;
        public Vector3 centroid;
        public float distance;
        public int pointCount;
        public Bounds bounds;
    }

    [Header("Classification Thresholds")]
    [SerializeField] private float heightThresholdVehicle = 1.2f;
    [SerializeField] private float heightThresholdTrafficLight = 3.0f;
    [SerializeField] private float heightThresholdSign = 2.0f;
    [SerializeField] private float heightThresholdPerson = 1.8f;

    [Header("Clustering")]
    [SerializeField] private float clusterRadius = 1.5f;
    [SerializeField] private int minPointsPerCluster = 10;

    [Header("References")]
    [SerializeField] private VehicleController vehicleController;

    private List<ClassifiedObject> classifiedObjectsList = new List<ClassifiedObject>();
    public IReadOnlyList<ClassifiedObject> ClassifiedObjects => classifiedObjectsList;

    public TrafficLightController DetectedTrafficLight { get; private set; }
    public TrafficSign DetectedSign { get; private set; }
    public TrafficPoliceController DetectedPolice { get; private set; }

    public void ProcessHits(Vector3 sensorPosition)
    {
        classifiedObjectsList.Clear();
        DetectedTrafficLight = null;
        DetectedSign = null;
        DetectedPolice = null;

        ClassifyByProximityToKnownObjects(sensorPosition);
    }

    private bool IsAheadOfSensor(Vector3 sensorPosition, Vector3 objectPosition)
    {
        Transform vehicleTransform = vehicleController != null ? vehicleController.transform : transform;
        Vector3 towardObject = objectPosition - sensorPosition;
        towardObject.y = 0f;
        if (towardObject.sqrMagnitude < 0.01f) return true;
        return Vector3.Dot(vehicleTransform.forward, towardObject.normalized) > 0.1f;
    }

    private void ClassifyByProximityToKnownObjects(Vector3 sensorPosition)
    {
        float nearestLightDistance = float.MaxValue;
        float nearestSignDistance = float.MaxValue;
        float nearestPoliceDistance = float.MaxValue;

        TrafficLightController[] trafficLights = TrafficObjectCache.Lights;
        foreach (var trafficLight in trafficLights)
        {
            if (!trafficLight.AppliesTo(sensorPosition)) continue;

            if (!IsAheadOfSensor(sensorPosition, trafficLight.transform.position)) continue;

            float distance = Vector3.Distance(sensorPosition, trafficLight.transform.position);
            if (distance < nearestLightDistance)
            {
                nearestLightDistance = distance;
                DetectedTrafficLight = trafficLight;

                classifiedObjectsList.Add(new ClassifiedObject
                {
                    category = ObjectCategory.TrafficLight,
                    centroid = trafficLight.transform.position,
                    distance = distance,
                    pointCount = 0,
                    bounds = new Bounds(trafficLight.transform.position, Vector3.one * 2f)
                });
            }
        }

        TrafficSign[] signs = TrafficObjectCache.Signs;
        foreach (var sign in signs)
        {
            if ((sign.Type == TrafficSign.SignType.Stop || sign.Type == TrafficSign.SignType.Yield)
                && TrafficObjectCache.IsPoliceControlled(sign.transform.position)) continue;

            if (sign.IsVehicleInRange(sensorPosition))
            {
                float distance = Vector3.Distance(sensorPosition, sign.transform.position);
                if (distance < nearestSignDistance)
                {
                    nearestSignDistance = distance;
                    DetectedSign = sign;

                    classifiedObjectsList.Add(new ClassifiedObject
                    {
                        category = ObjectCategory.TrafficSign,
                        centroid = sign.transform.position,
                        distance = distance,
                        pointCount = 0,
                        bounds = new Bounds(sign.transform.position, Vector3.one * 1.5f)
                    });
                }
            }
        }

        TrafficPoliceController[] policeOfficers = TrafficObjectCache.Police;
        foreach (var policeOfficer in policeOfficers)
        {
            if (!IsAheadOfSensor(sensorPosition, policeOfficer.transform.position)) continue;

            if (policeOfficer.IsVehicleInRange(sensorPosition))
            {
                float distance = Vector3.Distance(sensorPosition, policeOfficer.transform.position);
                if (distance < nearestPoliceDistance)
                {
                    nearestPoliceDistance = distance;
                    DetectedPolice = policeOfficer;

                    classifiedObjectsList.Add(new ClassifiedObject
                    {
                        category = ObjectCategory.PoliceOfficer,
                        centroid = policeOfficer.transform.position,
                        distance = distance,
                        pointCount = 0,
                        bounds = new Bounds(policeOfficer.transform.position, Vector3.one * 1f)
                    });
                }
            }
        }

        if (vehicleController != null)
        {
            if (DetectedTrafficLight != null)
            {
                vehicleController.DetectedLightState = DetectedTrafficLight.CurrentState;
                vehicleController.DetectedLightDistance = nearestLightDistance;
                if (SimulationManager.Instance != null)
                    SimulationManager.Instance.RegisterTrafficLightDetection();
            }
            else
            {
                vehicleController.DetectedLightDistance = float.MaxValue;
            }

            if (DetectedSign != null)
            {
                vehicleController.DetectedSignType = DetectedSign.Type;
                vehicleController.DetectedSpeedLimit = DetectedSign.SpeedLimitValue;
            }
            else
            {
                vehicleController.DetectedSignType = TrafficSign.SignType.None;
            }

            if (DetectedPolice != null)
            {
                vehicleController.DetectedPoliceGesture = DetectedPolice.CurrentGesture;
                vehicleController.DetectedPoliceDistance = nearestPoliceDistance;
            }
            else
            {
                vehicleController.DetectedPoliceDistance = float.MaxValue;
            }
        }
    }
}
