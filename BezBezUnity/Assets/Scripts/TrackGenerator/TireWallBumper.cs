using UnityEngine;

/// <summary>
/// Bounces one car off the track's tire wall. The car moves itself (kinematic, RaceCar2DController.FixedUpdate);
/// this runs after it, and when the move would take the car into the tires it keeps the car in front of
/// them and throws it back with most of its speed, and the tires it hit wobble.
/// </summary>
[DefaultExecutionOrder(110)]
[RequireComponent(typeof(RaceCar2DController))]
public class TireWallBumper : MonoBehaviour
{
    public ProceduralTrackGenerator track;
    [Tooltip("How far the car's body reaches from its center toward the wall.")]
    public float carRadius = 0.22f;
    [Tooltip("Share of the speed into the wall that comes back out (1 = perfectly bouncy).")]
    [Range(0f, 1.5f)] public float bounce = 0.85f;
    [Tooltip("Even a slow bump pushes the car off the tires at least this fast.")]
    public float minBounceSpeed = 1.5f;
    [Tooltip("Speed kept along the wall after a hit.")]
    [Range(0f, 1f)] public float scrape = 0.9f;

    RaceCar2DController car;
    Rigidbody2D body;
    CarAudio carAudio;

    void Awake()
    {
        car = GetComponent<RaceCar2DController>();
        body = GetComponent<Rigidbody2D>();
        carAudio = GetComponent<CarAudio>();
    }

    void FixedUpdate()
    {
        TireWall wall = track != null ? track.TireWall : null;
        if (wall == null || wall.Field == null || !car.enabled || body == null) return;

        Vector2 target = body.position + car.velocity * Time.fixedDeltaTime; // where the car is moving to this step
        float limit = wall.Distance - wall.TireRadius - carRadius;
        float distance = wall.Field.Sample(target);
        if (distance <= limit) return;

        Vector2 outward = wall.Field.Gradient(target);
        if (outward == Vector2.zero) return;

        target -= outward * (distance - limit);
        Vector2 velocity = car.velocity;
        float into = Vector2.Dot(velocity, outward); // speed toward the tires
        if (into > 0f)
        {
            Vector2 along = velocity - outward * into;
            car.velocity = along * scrape - outward * Mathf.Max(into * bounce, minBounceSpeed);
            wall.Hit(target + outward * (carRadius + wall.TireRadius), into);
            if (carAudio != null && into > 0.6f) carAudio.PlayWallHit(into + 1f);
        }
        body.MovePosition(target);
    }
}
