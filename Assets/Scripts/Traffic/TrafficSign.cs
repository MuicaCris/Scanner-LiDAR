using UnityEngine;

public class TrafficSign : MonoBehaviour
{
    public enum SignType
    {
        None,
        Stop,
        Yield,
        Priority,
        SpeedLimit,
        NoEntry
    }

    [Header("Sign Configuration")]
    [SerializeField] private SignType signType = SignType.Stop;
    [SerializeField] private float speedLimitValue = 50f;
    [SerializeField] private float detectionRadius = 20f;

    [Header("Facing (directional applicability)")]
    [Tooltip("The sign only applies to vehicles inside this cone (half-angle, degrees) around its facing axis. Prevents signs on the CROSS street from affecting the car.")]
    [SerializeField] private float facingConeAngle = 60f;
    [Tooltip("Convention: the sign FACES its traffic along -Z. Enable this if your model points +Z toward the traffic instead.")]
    [SerializeField] private bool faceAlongPositiveZ = false;
    [Tooltip("Extra yaw rotation (degrees, around world Y) applied ONLY to the facing/detection direction, independent of the object's actual transform rotation. Use this to correct which lane the sign 'sees' without rotating the visible mesh/body. Positive = rotates the cone to the right (clockwise from above); negative = rotates it to the left (counter-clockwise from above).")]
    [SerializeField] private float facingYawOffset = 0f;

    [Header("Visual")]
    [SerializeField] private Renderer signRenderer;
    [SerializeField] private Color signColor = Color.red;

    public SignType Type => signType;
    public float SpeedLimitValue => speedLimitValue;
    public float DetectionRadius => detectionRadius;

    public Vector3 FacingDirection
    {
        get
        {
            Vector3 baseDir = faceAlongPositiveZ ? transform.forward : -transform.forward;
            baseDir.y = 0f;
            return Quaternion.AngleAxis(facingYawOffset, Vector3.up) * baseDir;
        }
    }

    void Start()
    {
        UpdateVisual();
    }

    private void UpdateVisual()
    {
        if (signRenderer == null) return;

        switch (signType)
        {
            case SignType.Stop:
                signColor = Color.red;
                break;
            case SignType.Yield:
                signColor = new Color(1f, 0.5f, 0f);
                break;
            case SignType.Priority:
                signColor = Color.yellow;
                break;
            case SignType.SpeedLimit:
                signColor = Color.white;
                break;
            case SignType.NoEntry:
                signColor = new Color(0.8f, 0f, 0f);
                break;
        }

        signRenderer.material.color = signColor;
        signRenderer.material.SetColor("_EmissionColor", signColor * 0.5f);
    }

    public bool IsVehicleInRange(Vector3 vehiclePosition)
    {
        Vector3 towardVehicle = vehiclePosition - transform.position;
        towardVehicle.y = 0f;

        float distance = towardVehicle.magnitude;
        if (distance > detectionRadius) return false;
        if (distance < 0.01f) return true;

        return Vector3.Angle(FacingDirection, towardVehicle) <= facingConeAngle;
    }

    void OnDrawGizmosSelected()
    {
        switch (signType)
        {
            case SignType.Stop: Gizmos.color = Color.red; break;
            case SignType.Yield: Gizmos.color = new Color(1f, 0.5f, 0f); break;
            case SignType.Priority: Gizmos.color = Color.yellow; break;
            case SignType.SpeedLimit: Gizmos.color = Color.white; break;
            default: Gizmos.color = Color.gray; break;
        }

        Gizmos.DrawWireSphere(transform.position, detectionRadius);

        Vector3 facing = FacingDirection;
        if (facing.sqrMagnitude > 0.001f)
        {
            facing.Normalize();
            Gizmos.color = Color.magenta;
            Gizmos.DrawRay(transform.position, facing * detectionRadius);
            Gizmos.color = new Color(1f, 0f, 1f, 0.5f);
            Gizmos.DrawRay(transform.position,
                Quaternion.AngleAxis(facingConeAngle, Vector3.up) * facing * detectionRadius);
            Gizmos.DrawRay(transform.position,
                Quaternion.AngleAxis(-facingConeAngle, Vector3.up) * facing * detectionRadius);
        }
    }
}
