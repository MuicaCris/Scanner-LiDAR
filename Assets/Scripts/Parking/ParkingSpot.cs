using UnityEngine;

public class ParkingSpot : MonoBehaviour
{
    [Header("Spot Dimensions")]
    [SerializeField] private float length = 5f;
    [SerializeField] private float width = 2.5f;

    [Header("State")]
    [SerializeField] private bool isOccupied = false;
    [Tooltip("At startup, mark the spot occupied automatically if any collider (a parked car dropped in the editor) already sits inside it.")]
    [SerializeField] private bool autoDetectOccupancy = true;

    [Header("Visual")]
    [SerializeField] private Renderer groundMarker;

    public float Length => length;
    public float Width => width;
    public bool IsOccupied => isOccupied;
    public Vector3 EntryPoint => transform.position + transform.forward * (length * 0.5f + 3.5f);
    public Vector3 CenterPoint => transform.position;
    public Vector3 ExitPoint => transform.position + transform.forward * (length * 0.5f + 2f);
    public Quaternion ParkingRotation => transform.rotation;

    void Start()
    {
        if (autoDetectOccupancy && !isOccupied && IsSomethingParkedHere())
        {
            isOccupied = true;
            Debug.Log($"[ParkingSpot] '{name}' auto-marked occupied (parked object detected).", this);
        }

        UpdateVisual();
    }

    private static readonly Collider[] occupancyColliders = new Collider[8];

    private bool IsSomethingParkedHere()
    {
        Vector3 center = transform.position + Vector3.up * 0.8f;
        Vector3 halfExtents = new Vector3(width * 0.45f, 0.6f, length * 0.45f);

        int count = Physics.OverlapBoxNonAlloc(center, halfExtents, occupancyColliders,
            transform.rotation, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            if (occupancyColliders[i].transform.IsChildOf(transform)) continue;
            return true;
        }
        return false;
    }

    public void SetOccupied(bool occupied)
    {
        isOccupied = occupied;
        UpdateVisual();
    }

    public bool CanFitVehicle(float vehicleLength, float vehicleWidth)
    {
        return !isOccupied && vehicleLength <= length && vehicleWidth <= width;
    }

    public float MeasureAvailableSpace(Vector3[] hitPoints, int hitCount)
    {
        Bounds spotBounds = new Bounds(transform.position, new Vector3(width, 2f, length));
        int pointsInSpot = 0;

        for (int i = 0; i < hitCount; i++)
        {
            if (spotBounds.Contains(hitPoints[i]))
                pointsInSpot++;
        }

        float occupancy = Mathf.Clamp01(pointsInSpot / 50f);
        return 1f - occupancy;
    }

    private void UpdateVisual()
    {
        if (groundMarker == null) return;

        if (isOccupied)
        {
            groundMarker.material.color = Color.red;
            groundMarker.material.SetColor("_EmissionColor", Color.red * 0.5f);
        }
        else
        {
            groundMarker.material.color = Color.green;
            groundMarker.material.SetColor("_EmissionColor", Color.green * 0.5f);
        }
    }

    void OnDrawGizmos()
    {
        Gizmos.color = isOccupied ? new Color(1f, 0f, 0f, 0.3f) : new Color(0f, 1f, 0f, 0.3f);

        Matrix4x4 previousMatrix = Gizmos.matrix;
        Gizmos.matrix = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
        Gizmos.DrawCube(Vector3.zero, new Vector3(width, 0.05f, length));
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(width, 0.05f, length));
        Gizmos.matrix = previousMatrix;

        Gizmos.color = Color.cyan;
        Gizmos.DrawSphere(EntryPoint, 0.3f);
        Gizmos.DrawLine(EntryPoint, transform.position);
    }
}
