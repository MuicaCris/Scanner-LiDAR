using UnityEngine;

public class TrafficLightController : MonoBehaviour
{
    public enum LightState
    {
        Red,
        Yellow,
        Green
    }

    [Header("Cycle Timing (seconds)")]
    [SerializeField] private float greenDuration = 10f;
    [SerializeField] private float yellowDuration = 3f;
    [SerializeField] private float redDuration = 12f;

    [Header("Initial State")]
    [SerializeField] private LightState initialState = LightState.Red;
    [SerializeField] private float initialOffset = 0f;

    [Header("Light Renderers")]
    [SerializeField] private Renderer redLight;
    [SerializeField] private Renderer yellowLight;
    [SerializeField] private Renderer greenLight;

    [Header("Emission")]
    [SerializeField] private float emissionIntensity = 3f;

    [Header("Detection")]
    [SerializeField] private float detectionRadius = 30f;

    [Header("Facing (directional applicability)")]
    [Tooltip("The light only applies to vehicles inside this cone (half-angle, degrees) around its facing axis. Prevents the red light of the CROSS street from stopping the car.")]
    [SerializeField] private float facingConeAngle = 60f;
    [Tooltip("Convention: the light FACES its traffic along -Z (like the signs). Enable this if your model points +Z toward the traffic instead.")]
    [SerializeField] private bool faceAlongPositiveZ = false;
    [Tooltip("Extra yaw rotation (degrees, around world Y) applied ONLY to the facing/detection direction, independent of the object's actual transform rotation. Use this to correct which lane the light 'sees' without rotating the visible mesh/body. Positive = rotates the cone to the right (clockwise from above); negative = rotates it to the left (counter-clockwise from above).")]
    [SerializeField] private float facingYawOffset = -90f;

    private LightState currentState;
    private float stateTimer;

    public LightState CurrentState => currentState;
    public float DetectionRadius => detectionRadius;
    public float StateTimeRemaining => stateTimer;

    public Vector3 FacingDirection
    {
        get
        {
            Vector3 baseDir = faceAlongPositiveZ ? transform.forward : -transform.forward;
            baseDir.y = 0f;
            return Quaternion.AngleAxis(facingYawOffset, Vector3.up) * baseDir;
        }
    }

    public bool AppliesTo(Vector3 vehiclePosition)
    {
        Vector3 towardVehicle = vehiclePosition - transform.position;
        towardVehicle.y = 0f;

        float distance = towardVehicle.magnitude;
        if (distance > detectionRadius) return false;
        if (distance < 0.01f) return true;

        Vector3 facing = FacingDirection;
        return Vector3.Angle(facing, towardVehicle) <= facingConeAngle;
    }

    void Start()
    {
        currentState = initialState;
        stateTimer = GetDurationForState(currentState) - initialOffset;
        UpdateVisuals();
    }

    void Update()
    {
        stateTimer -= Time.deltaTime;

        if (stateTimer <= 0f)
        {
            AdvanceState();
        }
    }

    private void AdvanceState()
    {
        switch (currentState)
        {
            case LightState.Green:
                currentState = LightState.Yellow;
                stateTimer = yellowDuration;
                break;

            case LightState.Yellow:
                currentState = LightState.Red;
                stateTimer = redDuration;
                break;

            case LightState.Red:
                currentState = LightState.Green;
                stateTimer = greenDuration;
                break;
        }

        UpdateVisuals();
        Debug.Log($"[TrafficLight] {gameObject.name} -> {currentState} ({stateTimer:F1}s)");
    }

    private float GetDurationForState(LightState state)
    {
        switch (state)
        {
            case LightState.Green: return greenDuration;
            case LightState.Yellow: return yellowDuration;
            case LightState.Red: return redDuration;
            default: return redDuration;
        }
    }

    private void UpdateVisuals()
    {
        Color inactiveColor = Color.black;
        float inactiveIntensity = 0f;

        if (redLight != null)
        {
            Color c = currentState == LightState.Red ? Color.red : inactiveColor;
            float e = currentState == LightState.Red ? emissionIntensity : inactiveIntensity;
            redLight.material.color = c;
            redLight.material.SetColor("_EmissionColor", c * e);
        }

        if (yellowLight != null)
        {
            Color c = currentState == LightState.Yellow ? Color.yellow : inactiveColor;
            float e = currentState == LightState.Yellow ? emissionIntensity : inactiveIntensity;
            yellowLight.material.color = c;
            yellowLight.material.SetColor("_EmissionColor", c * e);
        }

        if (greenLight != null)
        {
            Color c = currentState == LightState.Green ? Color.green : inactiveColor;
            float e = currentState == LightState.Green ? emissionIntensity : inactiveIntensity;
            greenLight.material.color = c;
            greenLight.material.SetColor("_EmissionColor", c * e);
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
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