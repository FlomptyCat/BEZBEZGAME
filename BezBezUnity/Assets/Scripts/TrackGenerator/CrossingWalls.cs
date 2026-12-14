using UnityEngine;

/// <summary>
/// The walls at a bridge crossing, for one car. A car is only on a bridge if it drove onto the deck from one
/// of its ends; then the bridge walls keep it on the deck. A car on the road underneath is in a tunnel and its
/// walls keep it on that road. So you can't drive onto a bridge from the side, or fall off it.
///
/// The car moves itself (kinematic, RaceCar2DController.FixedUpdate); this runs right after it and corrects the
/// move when it would go through a wall, bouncing the car off the wall.
/// </summary>
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(RaceCar2DController))]
public class CrossingWalls : MonoBehaviour
{
    [Tooltip("Half the car's width, so the body and not its center touches the wall.")]
    public float carHalfWidth = 0.18f;
    [Range(0f, 1f)] public float bounce = 0.35f;
    [Tooltip("Speed kept along the wall after a hit.")]
    [Range(0f, 1f)] public float scrape = 0.85f;

    public ProceduralTrackGenerator track;

    /// <summary>Crossing whose bridge the car is on, or -1.</summary>
    public int Bridge { get; private set; } = -1;
    /// <summary>Crossing whose tunnel the car is in, or -1.</summary>
    public int Tunnel { get; private set; } = -1;
    public bool OnBridge => Bridge >= 0;

    RaceCar2DController car;
    Rigidbody2D body;
    CarAudio carAudio;
    int index = -1;

    void Awake()
    {
        car = GetComponent<RaceCar2DController>();
        body = GetComponent<Rigidbody2D>();
        carAudio = GetComponent<CarAudio>();
    }

    /// <summary>Forget the current level, e.g. after the car was put back on the track.</summary>
    public void ResetState(int trackIndex)
    {
        index = trackIndex;
        Bridge = -1;
        Tunnel = -1;
    }

    void FixedUpdate()
    {
        if (track == null || track.Centerline.Count == 0 || !car.enabled || body == null) return;

        float dt = Time.fixedDeltaTime;
        Vector2 target = body.position + car.velocity * dt; // where the car is moving to this step
        index = track.FindClosestIndex(target, index);

        int bridgeHere = track.BridgeAt(index);
        int tunnelHere = track.TunnelAt(index);
        Vector2 normal = track.NormalAt(index);
        float offset = Vector2.Dot(target - track.PointAt(index), normal);

        // Leave a bridge / tunnel at its ends.
        if (Bridge >= 0 && bridgeHere != Bridge) Bridge = -1;
        if (Tunnel >= 0 && tunnelHere != Tunnel) Tunnel = -1;

        // Enter only from the road, i.e. through an end of the span, not from the grass beside it.
        if (Bridge < 0 && Tunnel < 0)
        {
            if (bridgeHere >= 0 && Mathf.Abs(offset) <= track.BridgeHalfWidth + 0.4f) Bridge = bridgeHere;
            else if (tunnelHere >= 0 && Mathf.Abs(offset) <= track.TunnelHalfWidth + 0.4f) Tunnel = tunnelHere;
        }

        float limit = Bridge >= 0 ? track.BridgeHalfWidth : Tunnel >= 0 ? track.TunnelHalfWidth : -1f;
        if (limit <= 0f) return;
        limit = Mathf.Max(0.2f, limit - carHalfWidth);
        if (Mathf.Abs(offset) <= limit) return;

        // Hit the wall: stay inside and bounce off it.
        float side = Mathf.Sign(offset);
        target -= normal * (offset - side * limit);
        Vector2 velocity = car.velocity;
        float into = Vector2.Dot(velocity, normal) * side; // speed toward the wall
        if (into > 0f)
        {
            velocity -= normal * side * into * (1f + bounce);
            velocity *= scrape;
            car.velocity = velocity;
            if (into > 0.8f && carAudio != null) carAudio.PlayWallHit(into);
        }
        body.MovePosition(target);
    }
}
