using UnityEngine;

/// <summary>
/// Tire tracks: two dark marks from the rear tires while the car slides (it points one way but travels
/// another) or brakes hard. Every skid is its own pair of marks, left behind on the road to fade away,
/// so separate slides never get joined by a line. Works on any car with a RaceCar2DController; the main
/// menu's AI cars use it too.
/// </summary>
[RequireComponent(typeof(RaceCar2DController))]
public class SkidMarks : MonoBehaviour
{
    [Tooltip("Seconds a mark stays before it has faded away.")]
    public float lifetime = 5f;
    public float width = 0.06f;
    [Tooltip("Where the rear tires are, in the car's own space (x = half the track, y = behind the center).")]
    public Vector2 rearTires = new Vector2(0.1f, -0.19f);
    public Color color = new Color(0.05f, 0.05f, 0.06f, 0.6f);
    [Tooltip("Above the road and its markings, below the cars.")]
    public int sortingOrder = 3;

    [Header("When to mark")]
    [Tooltip("Degrees between where the car points and where it goes before the tires leave marks.")]
    public float slipAngle = 11f;
    public float minSpeed = 2.2f;
    [Tooltip("Braking (gas against the direction of travel) leaves marks above this speed.")]
    public float brakeSpeed = 3.5f;

    static Material sharedMaterial;

    RaceCar2DController car;
    CrossingWalls walls;
    TrailRenderer[] marks;
    Vector3 lastPosition;

    /// <summary>True while the tires are leaving marks.</summary>
    public bool Skidding => marks != null;

    /// <summary>How hard the car is sliding, 0..1 (for tire squeal).</summary>
    public float Slip { get; private set; }

    void Awake()
    {
        car = GetComponent<RaceCar2DController>();
        walls = GetComponent<CrossingWalls>();
        lastPosition = transform.position;
    }

    void LateUpdate()
    {
        if (walls == null) walls = GetComponent<CrossingWalls>(); // added after the car is spawned

        // A jump (respawn, recycled menu car) must not draw a line across the map.
        if ((transform.position - lastPosition).sqrMagnitude > 1f) Break();
        lastPosition = transform.position;

        Vector2 velocity = car.velocity;
        float speed = velocity.magnitude;
        float angle = speed > 0.5f ? Vector2.Angle(velocity, transform.up) : 0f;
        bool sliding = car.enabled && speed > minSpeed && angle > slipAngle && angle < 150f;
        bool braking = car.enabled && speed > brakeSpeed && (car.ThrottleInput < -0.5f || car.Handbrake) && Vector2.Dot(velocity, transform.up) > 0f;
        bool onBridge = walls != null && walls.OnBridge; // the marks would be drawn under the deck
        Slip = sliding ? Mathf.Clamp01((angle - slipAngle) / 25f) : braking ? 0.4f : 0f;

        bool skid = (sliding || braking) && !onBridge;
        if (skid && marks == null) Begin();
        else if (!skid && marks != null) Break();
    }

    void Begin()
    {
        if (sharedMaterial == null) sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Skid Marks" };

        marks = new TrailRenderer[2];
        for (int side = 0; side < 2; side++)
        {
            var tire = new GameObject("Skid Mark");
            tire.transform.SetParent(transform, false);
            tire.transform.localPosition = new Vector3(side == 0 ? -rearTires.x : rearTires.x, rearTires.y, 0f);
            var trail = tire.AddComponent<TrailRenderer>();
            trail.sharedMaterial = sharedMaterial;
            trail.time = lifetime;
            trail.widthMultiplier = width;
            trail.minVertexDistance = 0.05f;
            trail.numCapVertices = 0;
            trail.sortingOrder = sortingOrder;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.colorGradient = new Gradient
            {
                colorKeys = new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                alphaKeys = new[] { new GradientAlphaKey(color.a, 0f), new GradientAlphaKey(color.a * 0.6f, 0.6f), new GradientAlphaKey(0f, 1f) },
            };
            marks[side] = trail;
        }
    }

    /// <summary>Ends the current marks (they stay on the road and fade).</summary>
    public void Break()
    {
        if (marks == null) return;
        foreach (TrailRenderer trail in marks)
        {
            if (trail == null) continue;
            trail.emitting = false;
            trail.transform.SetParent(null, true);
            Destroy(trail.gameObject, lifetime + 0.5f);
        }
        marks = null;
    }

    // Switched off or torn down with the scene: the marks in progress go with the car.
    void OnDisable() => marks = null;
}
