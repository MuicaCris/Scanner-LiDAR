using UnityEngine;

public class TrafficPoliceController : MonoBehaviour
{
    public enum GestureType
    {
        Idle,
        Stop,
        Go,
        SlowDown
    }

    [Header("Gesture Sequence")]
    [SerializeField] private GestureEntry[] gestureSequence = new GestureEntry[]
    {
        new GestureEntry { gesture = GestureType.Stop, duration = 5f },
        new GestureEntry { gesture = GestureType.Go, duration = 8f },
        new GestureEntry { gesture = GestureType.SlowDown, duration = 4f },
    };

    [Header("Detection")]
    [SerializeField] private float detectionRadius = 25f;
    [SerializeField] private float gestureHeight = 2f;

    [Header("Visual Feedback")]
    [SerializeField] private Renderer bodyRenderer;
    [SerializeField] private TextMesh gestureLabel;
    [SerializeField] private bool colorWholeBody = true;
    [SerializeField] private bool billboardLabel = true;

    [Header("Visual Feedback (optional arms)")]
    [SerializeField] private Renderer leftArmRenderer;
    [SerializeField] private Renderer rightArmRenderer;
    [SerializeField] private Transform leftArm;
    [SerializeField] private Transform rightArm;

    private GestureType currentGesture = GestureType.Idle;
    private int currentSequenceIndex;
    private float gestureTimer;

    public GestureType CurrentGesture => currentGesture;
    public float DetectionRadius => detectionRadius;

    [System.Serializable]
    public struct GestureEntry
    {
        public GestureType gesture;
        public float duration;
    }

    void Start()
    {
        if (gestureSequence.Length > 0)
        {
            currentSequenceIndex = 0;
            currentGesture = ValidateGesture(gestureSequence[0].gesture);
            gestureTimer = gestureSequence[0].duration;
            ApplyGestureVisual();
        }
    }

    void Update()
    {
        if (gestureSequence.Length == 0) return;

        gestureTimer -= Time.deltaTime;

        if (gestureTimer <= 0f)
        {
            AdvanceGesture();
        }
    }

    void LateUpdate()
    {
        if (billboardLabel && gestureLabel != null && Camera.main != null)
        {
            gestureLabel.transform.rotation = Quaternion.LookRotation(
                gestureLabel.transform.position - Camera.main.transform.position);
        }
    }

    private void AdvanceGesture()
    {
        currentSequenceIndex = (currentSequenceIndex + 1) % gestureSequence.Length;
        currentGesture = ValidateGesture(gestureSequence[currentSequenceIndex].gesture);
        gestureTimer = gestureSequence[currentSequenceIndex].duration;

        ApplyGestureVisual();
        Debug.Log($"[Police] Gesture: {currentGesture} ({gestureTimer:F1}s)");
    }

    private static GestureType ValidateGesture(GestureType gesture)
    {
        if (!System.Enum.IsDefined(typeof(GestureType), gesture))
        {
            Debug.LogWarning($"[Police] Gesture sequence contains a removed gesture " +
                             $"(raw value {(int)gesture}) - treating it as Go. " +
                             $"Clean up the Gesture Sequence in the Inspector.");
            return GestureType.Go;
        }
        return gesture;
    }

    private void ApplyGestureVisual()
    {
        Color color = GetGestureColor(currentGesture);

        if (colorWholeBody && bodyRenderer != null)
        {
            bodyRenderer.material.color = color;
            bodyRenderer.material.SetColor("_EmissionColor", color * 1.5f);
        }

        if (gestureLabel != null)
        {
            gestureLabel.text = GetGestureText(currentGesture);
            gestureLabel.color = color;
        }

        ApplyGestureArms(color);
    }

    private Color GetGestureColor(GestureType gesture)
    {
        switch (gesture)
        {
            case GestureType.Stop:     return Color.red;
            case GestureType.Go:       return Color.green;
            case GestureType.SlowDown: return Color.yellow;
            default:                   return Color.gray;
        }
    }

    private string GetGestureText(GestureType gesture)
    {
        switch (gesture)
        {
            case GestureType.Stop:     return "STOP";
            case GestureType.Go:       return "GO";
            case GestureType.SlowDown: return "SLOW";
            default:                   return "...";
        }
    }

    private void ApplyGestureArms(Color color)
    {
        if (leftArm != null) leftArm.localRotation = Quaternion.identity;
        if (rightArm != null) rightArm.localRotation = Quaternion.identity;

        switch (currentGesture)
        {
            case GestureType.Stop:
                if (leftArm != null) leftArm.localRotation = Quaternion.Euler(0f, 0f, 90f);
                if (rightArm != null) rightArm.localRotation = Quaternion.Euler(0f, 0f, -90f);
                break;
            case GestureType.Go:
                if (rightArm != null) rightArm.localRotation = Quaternion.Euler(-45f, 0f, 0f);
                break;
            case GestureType.SlowDown:
                if (rightArm != null) rightArm.localRotation = Quaternion.Euler(0f, 0f, -45f);
                break;
        }

        if (leftArmRenderer != null)
        {
            leftArmRenderer.material.color = color;
            leftArmRenderer.material.SetColor("_EmissionColor", color * 1.5f);
        }
        if (rightArmRenderer != null)
        {
            rightArmRenderer.material.color = color;
            rightArmRenderer.material.SetColor("_EmissionColor", color * 1.5f);
        }
    }

    public bool IsVehicleInRange(Vector3 vehiclePosition)
    {
        return Vector3.Distance(transform.position, vehiclePosition) <= detectionRadius;
    }

    public Vector3 GetGestureWorldPosition()
    {
        return transform.position + Vector3.up * gestureHeight;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(transform.position, detectionRadius);
    }
}
