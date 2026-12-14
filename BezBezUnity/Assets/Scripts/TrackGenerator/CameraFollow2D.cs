using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Plain top-down race camera with three modes:
///  - Follow: locked on one car (no lag), looking ahead in the direction it moves and zooming out a little as
///    it goes faster, so the road ahead stays on screen even at 200cc.
///  - Group: one shared screen for several cars, framing all of them (never more than the whole track).
///  - Overview: frames a whole area (e.g. the full track).
/// The cars should use Rigidbody2D interpolation, or they stutter against the smooth camera at high speed.
/// </summary>
[RequireComponent(typeof(Camera))]
public class CameraFollow2D : MonoBehaviour
{
    [Header("Follow")]
    public Transform target;
    [Tooltip("Orthographic size (half the visible height) while following a car that stands still.")]
    public float followSize = 6.5f;
    [Tooltip("How far ahead the camera looks, in seconds of travel at the current velocity.")]
    public float lookAheadTime = 0.22f;
    [Tooltip("Most look-ahead, as a share of the visible half height, so the car never leaves the screen.")]
    [Range(0f, 0.9f)] public float maxLookAheadShare = 0.5f;
    [Tooltip("Seconds the look-ahead takes to swing round when the car changes direction.")]
    public float lookAheadSmoothTime = 0.2f;
    [Tooltip("Extra zoom-out per unit of speed above 3 (0.035 = 14% more view at 50cc top speed).")]
    public float zoomOutPerSpeed = 0.035f;
    [Tooltip("Most zoom-out from speed (1.7 = 70% more view).")]
    public float maxSpeedZoom = 1.7f;
    public float zoomSmoothTime = 0.35f;

    [Header("Group (shared screen)")]
    [Tooltip("Room around the cars of a shared screen (1 = cars at the very edge).")]
    public float groupPadding = 1.35f;

    [Header("Overview")]
    [Tooltip("Extra space around the framed area (1 = tight fit).")]
    public float overviewPadding = 1.08f;
    public float overviewSmoothTime = 0.1f;

    /// <summary>True when framing the overview area (also when there is nothing to follow).</summary>
    public bool IsOverview => overview || (target == null && group.Count == 0);

    Camera cam;
    bool overview;
    Bounds overviewBounds = new Bounds(Vector3.zero, new Vector3(20f, 20f, 0f));
    Vector3 moveVelocity;
    float zoomVelocity;
    RaceCar2DController car;
    Vector2 lookAhead, lookAheadVelocity;
    readonly List<Transform> group = new List<Transform>();
    readonly List<RaceCar2DController> groupCars = new List<RaceCar2DController>();

    void Awake()
    {
        cam = GetComponent<Camera>();
        cam.orthographic = true;
    }

    public void Follow(Transform newTarget, bool snap = false)
    {
        target = newTarget;
        car = newTarget != null ? newTarget.GetComponent<RaceCar2DController>() : null;
        group.Clear();
        groupCars.Clear();
        overview = false;
        lookAhead = lookAheadVelocity = Vector2.zero;
        if (snap) Snap();
    }

    /// <summary>One view for several cars: keeps them all on screen (up to the overview area, see SetOverviewBounds).</summary>
    public void FollowGroup(IEnumerable<Transform> targets, bool snap = false)
    {
        target = null;
        car = null;
        group.Clear();
        groupCars.Clear();
        foreach (Transform t in targets)
        {
            if (t == null) continue;
            group.Add(t);
            groupCars.Add(t.GetComponent<RaceCar2DController>());
        }
        overview = false;
        lookAhead = lookAheadVelocity = Vector2.zero;
        if (snap) Snap();
    }

    public void ShowOverview(Bounds area, bool snap = false)
    {
        overviewBounds = area;
        overview = true;
        if (snap) Snap();
    }

    public void SetOverviewBounds(Bounds area) => overviewBounds = area;

    /// <summary>Jump straight to the desired view without smoothing.</summary>
    public void Snap()
    {
        GetDesiredView(out Vector3 position, out float size, snapping: true);
        transform.SetPositionAndRotation(position, Quaternion.identity);
        cam.orthographicSize = size;
        moveVelocity = Vector3.zero;
        zoomVelocity = 0f;
    }

    void LateUpdate()
    {
        if (Time.deltaTime <= 0f) return;
        GetDesiredView(out Vector3 desiredPosition, out float desiredSize, snapping: false);
        cam.orthographicSize = Mathf.SmoothDamp(cam.orthographicSize, desiredSize, ref zoomVelocity, zoomSmoothTime);
        // Following: exactly on the car (the look-ahead is already smooth), so it never trails behind.
        transform.position = IsOverview
            ? Vector3.SmoothDamp(transform.position, desiredPosition, ref moveVelocity, overviewSmoothTime)
            : desiredPosition;
        transform.rotation = Quaternion.identity;
    }

    void GetDesiredView(out Vector3 position, out float size, bool snapping)
    {
        float z = transform.position.z;
        float aspect = Mathf.Max(0.1f, cam.aspect);

        if (IsOverview)
        {
            size = OverviewSize(aspect);
            position = new Vector3(overviewBounds.center.x, overviewBounds.center.y, z);
            return;
        }

        if (group.Count > 0)
        {
            GetGroupView(aspect, snapping, out Vector2 center, out size);
            position = new Vector3(center.x, center.y, z);
            return;
        }

        Vector2 velocity = car != null ? car.velocity : Vector2.zero;
        size = followSize * SpeedZoom(velocity.magnitude);
        // Look ahead, but never so far that the car leaves the screen.
        Vector2 wanted = Vector2.ClampMagnitude(velocity * lookAheadTime, maxLookAheadShare * Mathf.Max(size, cam.orthographicSize));
        UpdateLookAhead(wanted, snapping);
        Vector2 focus = (Vector2)target.position + lookAhead;
        position = new Vector3(focus.x, focus.y, z);
    }

    void GetGroupView(float aspect, bool snapping, out Vector2 center, out float size)
    {
        Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity, velocity = Vector2.zero;
        int count = 0;
        for (int i = 0; i < group.Count; i++)
        {
            if (group[i] == null) continue;
            Vector2 p = group[i].position;
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
            if (groupCars[i] != null) velocity += groupCars[i].velocity;
            count++;
        }
        if (count == 0)
        {
            center = overviewBounds.center;
            size = OverviewSize(aspect);
            return;
        }
        velocity /= count;

        Vector2 extents = (max - min) * 0.5f;
        float fit = Mathf.Max(extents.y, extents.x / aspect) * groupPadding;
        float closest = followSize * SpeedZoom(velocity.magnitude);
        size = Mathf.Min(Mathf.Max(fit + closest * 0.35f, closest), Mathf.Max(closest, OverviewSize(aspect)));

        // A little look-ahead for the pack, less when the cars are far apart.
        float spread = Mathf.Clamp01(fit / size);
        Vector2 wanted = Vector2.ClampMagnitude(velocity * lookAheadTime * (1f - spread), maxLookAheadShare * size * 0.5f);
        UpdateLookAhead(wanted, snapping);
        center = (min + max) * 0.5f + lookAhead;
    }

    void UpdateLookAhead(Vector2 wanted, bool snapping)
    {
        if (snapping)
        {
            lookAhead = wanted;
            lookAheadVelocity = Vector2.zero;
        }
        else lookAhead = Vector2.SmoothDamp(lookAhead, wanted, ref lookAheadVelocity, lookAheadSmoothTime, Mathf.Infinity, Time.deltaTime);
    }

    float SpeedZoom(float speed) => Mathf.Clamp(1f + zoomOutPerSpeed * Mathf.Max(0f, speed - 3f), 1f, maxSpeedZoom);

    float OverviewSize(float aspect)
    {
        float size = Mathf.Max(overviewBounds.extents.y, overviewBounds.extents.x / aspect) * overviewPadding;
        return Mathf.Max(size, 1f);
    }
}
