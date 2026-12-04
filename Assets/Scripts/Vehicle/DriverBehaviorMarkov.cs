using UnityEngine;

public class DriverBehaviorMarkov : MonoBehaviour
{
    public enum DriverState
    {
        Normal,
        Cautious,
        Aggressive,
        Distracted,
        Drowsy
    }

    [Header("Initial State Distribution")]
    [SerializeField] private DriverState initialState = DriverState.Normal;
    [SerializeField] private bool randomizeInitialState = true;
    [SerializeField] private int randomSeed = 0;

    [Header("Markov Sampling")]
    [SerializeField] private float transitionInterval = 1.0f;

    [Header("Per-State Parameters")]
    [SerializeField] private StateParameters[] stateParameters = DefaultStateParameters();

    [Header("Transition Matrix (rows must sum to 1.0)")]
    [SerializeField]
    private float[,] transitionMatrix = new float[5, 5]
    {
        { 0.970f, 0.010f, 0.010f, 0.005f, 0.005f },
        { 0.050f, 0.940f, 0.005f, 0.0025f, 0.0025f },
        { 0.030f, 0.005f, 0.960f, 0.0025f, 0.0025f },
        { 0.100f, 0.010f, 0.010f, 0.870f, 0.010f },
        { 0.050f, 0.020f, 0.005f, 0.005f,  0.920f }
    };

    [Header("Debug")]
    [SerializeField] private bool logStateChanges = true;

    [System.Serializable]
    public struct StateParameters
    {
        public DriverState state;
        public float speedFactor;
        public float reactionTimeMs;
        public float brakeFactor;
        public float safeDistanceFactor;
        public float incidentRatePerSec;
        public float steeringNoiseDeg;
    }

    private static StateParameters[] DefaultStateParameters()
    {
        return new StateParameters[]
        {
            new StateParameters {
                state = DriverState.Normal,
                speedFactor = 1.0f, reactionTimeMs = 250f,
                brakeFactor = 1.0f, safeDistanceFactor = 1.0f,
                incidentRatePerSec = 0.001f, steeringNoiseDeg = 0.5f
            },
            new StateParameters {
                state = DriverState.Cautious,
                speedFactor = 0.75f, reactionTimeMs = 200f,
                brakeFactor = 1.3f, safeDistanceFactor = 1.5f,
                incidentRatePerSec = 0.0002f, steeringNoiseDeg = 0.2f
            },
            new StateParameters {
                state = DriverState.Aggressive,
                speedFactor = 1.25f, reactionTimeMs = 180f,
                brakeFactor = 0.85f, safeDistanceFactor = 0.7f,
                incidentRatePerSec = 0.008f, steeringNoiseDeg = 1.0f
            },
            new StateParameters {
                state = DriverState.Distracted,
                speedFactor = 0.95f, reactionTimeMs = 800f,
                brakeFactor = 0.9f, safeDistanceFactor = 0.8f,
                incidentRatePerSec = 0.012f, steeringNoiseDeg = 1.5f
            },
            new StateParameters {
                state = DriverState.Drowsy,
                speedFactor = 0.85f, reactionTimeMs = 1200f,
                brakeFactor = 0.8f, safeDistanceFactor = 0.9f,
                incidentRatePerSec = 0.015f, steeringNoiseDeg = 2.5f
            }
        };
    }

    public enum IncidentType
    {
        None,
        SuddenBrake,
        Hesitation,
        LaneDrift,
        LateReaction,
        IgnoreSign
    }

    private DriverState currentState;
    private float lastTransitionTime;
    private float stateEntryTime;
    private System.Random randomGenerator;

    private float pendingReactionDelay;
    private bool reactionPending;

    private IncidentType currentIncident = IncidentType.None;
    private float incidentEndTime;

    public DriverState CurrentState => currentState;
    public IncidentType CurrentIncident => currentIncident;
    public float TimeInState => Time.time - stateEntryTime;

    public int TotalStateTransitions { get; private set; }
    public int TotalIncidents { get; private set; }

    void Awake()
    {
        int seed = randomSeed != 0 ? randomSeed : GetInstanceID();
        randomGenerator = new System.Random(seed);

        if (randomizeInitialState)
            currentState = (DriverState)randomGenerator.Next(0, 5);
        else
            currentState = initialState;

        stateEntryTime = Time.time;
        lastTransitionTime = Time.time;
    }

    void Update()
    {
        if (SimulationManager.Instance != null && SimulationManager.Instance.IsPaused)
            return;

        if (Time.time - lastTransitionTime >= transitionInterval)
        {
            SampleTransition();
            SampleIncident();
            lastTransitionTime = Time.time;
        }

        if (currentIncident != IncidentType.None && Time.time >= incidentEndTime)
        {
            currentIncident = IncidentType.None;
        }
    }

    private void SampleTransition()
    {
        if (randomGenerator == null) randomGenerator = new System.Random(randomSeed != 0 ? randomSeed : GetInstanceID());
        int row = (int)currentState;
        float u = (float)randomGenerator.NextDouble();
        float cumulative = 0f;

        for (int column = 0; column < 5; column++)
        {
            cumulative += transitionMatrix[row, column];
            if (u <= cumulative)
            {
                DriverState newState = (DriverState)column;
                if (newState != currentState)
                {
                    if (logStateChanges)
                        Debug.Log($"[DriverMarkov:{gameObject.name}] {currentState} -> {newState} at t={Time.time:F1}s");

                    currentState = newState;
                    stateEntryTime = Time.time;
                    TotalStateTransitions++;
                }
                return;
            }
        }
    }

    private void SampleIncident()
    {
        if (currentIncident != IncidentType.None) return;

        StateParameters p = GetCurrentParameters();
        float u = (float)randomGenerator.NextDouble();

        if (u < p.incidentRatePerSec)
        {
            currentIncident = SampleIncidentType();
            incidentEndTime = Time.time + Random.Range(0.5f, 2.5f);
            TotalIncidents++;

            if (logStateChanges)
                Debug.Log($"[DriverMarkov:{gameObject.name}] INCIDENT: {currentIncident} (state={currentState})");
        }
    }

    private IncidentType SampleIncidentType()
    {
        float u = (float)randomGenerator.NextDouble();

        switch (currentState)
        {
            case DriverState.Aggressive:
                if (u < 0.30f) return IncidentType.SuddenBrake;
                if (u < 0.60f) return IncidentType.LateReaction;
                if (u < 0.85f) return IncidentType.LaneDrift;
                return IncidentType.IgnoreSign;

            case DriverState.Distracted:
                if (u < 0.40f) return IncidentType.LateReaction;
                if (u < 0.70f) return IncidentType.Hesitation;
                if (u < 0.90f) return IncidentType.LaneDrift;
                return IncidentType.SuddenBrake;

            case DriverState.Drowsy:
                if (u < 0.50f) return IncidentType.LaneDrift;
                if (u < 0.80f) return IncidentType.LateReaction;
                return IncidentType.Hesitation;

            case DriverState.Cautious:
                if (u < 0.70f) return IncidentType.SuddenBrake;
                return IncidentType.Hesitation;

            default:
                if (u < 0.50f) return IncidentType.Hesitation;
                if (u < 0.85f) return IncidentType.SuddenBrake;
                return IncidentType.LaneDrift;
        }
    }

    public StateParameters GetCurrentParameters()
    {
        for (int i = 0; i < stateParameters.Length; i++)
        {
            if (stateParameters[i].state == currentState)
                return stateParameters[i];
        }
        return stateParameters[0];
    }

    public float ModifySpeed(float baseSpeed)
    {
        return baseSpeed * GetCurrentParameters().speedFactor;
    }

    public float ModifyBrakeForce(float baseBrakeForce)
    {
        return baseBrakeForce * GetCurrentParameters().brakeFactor;
    }

    public float ModifySafeDistance(float baseDistance)
    {
        return baseDistance * GetCurrentParameters().safeDistanceFactor;
    }

    public float GetSteeringNoise()
    {
        StateParameters p = GetCurrentParameters();
        float u1 = (float)randomGenerator.NextDouble();
        float u2 = (float)randomGenerator.NextDouble();
        float gaussian = Mathf.Sqrt(-2f * Mathf.Log(u1 + 0.0001f))
                       * Mathf.Cos(2f * Mathf.PI * u2);
        return gaussian * p.steeringNoiseDeg;
    }

    public bool IsHesitating()
    {
        return currentIncident == IncidentType.Hesitation;
    }

    public bool IsSuddenBraking()
    {
        return currentIncident == IncidentType.SuddenBrake;
    }

    public bool IsIgnoringRules()
    {
        return currentIncident == IncidentType.IgnoreSign;
    }

    public float GetReactionDelay()
    {
        return GetCurrentParameters().reactionTimeMs * 0.001f;
    }

    void OnDrawGizmosSelected()
    {
        Color stateColor = Color.white;
        switch (currentState)
        {
            case DriverState.Normal: stateColor = Color.green; break;
            case DriverState.Cautious: stateColor = Color.cyan; break;
            case DriverState.Aggressive: stateColor = Color.red; break;
            case DriverState.Distracted: stateColor = Color.yellow; break;
            case DriverState.Drowsy: stateColor = new Color(0.5f, 0f, 0.8f); break;
        }
        Gizmos.color = stateColor;
        Gizmos.DrawSphere(transform.position + Vector3.up * 3f, 0.3f);
    }
}
