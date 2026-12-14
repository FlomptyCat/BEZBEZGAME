using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Car-to-car collisions. The cars move themselves (kinematic bodies with their own velocity), so Unity's
/// physics doesn't push them apart; this does. Every physics step, before the cars move, overlapping cars are
/// pushed apart and bounce off each other: an impulse along the line between them that keeps their momentum
/// (using RaceCar2DController.mass) and loses a little energy. A frozen car (countdown, finished) is solid,
/// like a wall. Each car is a circle about the size of its body.
/// </summary>
[DefaultExecutionOrder(-50)]
[RequireComponent(typeof(RaceCar2DController))]
public class CarBumper : MonoBehaviour
{
    [Tooltip("Collision circle radius. 0 = from the car's collider.")]
    public float radius = 0f;
    [Tooltip("Bounciness of a car-to-car hit (0 = they stick, 1 = perfectly elastic).")]
    [Range(0f, 1f)] public float bounce = 0.55f;

    static readonly List<CarBumper> all = new List<CarBumper>();
    static int resolvedStep = -1;

    RaceCar2DController car;
    Rigidbody2D body;
    CarAudio carAudio;

    void Awake()
    {
        car = GetComponent<RaceCar2DController>();
        body = GetComponent<Rigidbody2D>();
        carAudio = GetComponent<CarAudio>();
        if (radius <= 0f)
        {
            var box = GetComponent<BoxCollider2D>();
            Vector2 size = box != null ? box.size : new Vector2(0.3f, 0.5f);
            Vector3 scale = transform.lossyScale;
            radius = (size.x * Mathf.Abs(scale.x) + size.y * Mathf.Abs(scale.y)) * 0.25f;
        }
    }

    void OnEnable() => all.Add(this);
    void OnDisable() => all.Remove(this);

    void FixedUpdate()
    {
        // The first car to run this step handles every pair.
        int step = Mathf.RoundToInt(Time.fixedTime / Mathf.Max(Time.fixedDeltaTime, 1e-4f));
        if (step == resolvedStep) return;
        resolvedStep = step;

        for (int i = 0; i < all.Count; i++)
            for (int j = i + 1; j < all.Count; j++)
                Resolve(all[i], all[j]);
    }

    static void Resolve(CarBumper a, CarBumper b)
    {
        if (a.body == null || b.body == null) return;
        Vector2 pa = a.body.position, pb = b.body.position;
        Vector2 delta = pb - pa;
        float reach = a.radius + b.radius;
        float distance = delta.magnitude;
        if (distance >= reach) return;
        Vector2 normal = distance > 1e-4f ? delta / distance : Vector2.right;

        // A frozen car doesn't move: it takes the hit like a wall.
        float invA = a.car.enabled ? 1f / Mathf.Max(0.01f, a.car.mass) : 0f;
        float invB = b.car.enabled ? 1f / Mathf.Max(0.01f, b.car.mass) : 0f;
        float invSum = invA + invB;
        if (invSum <= 0f) return;

        // Push apart, the lighter (or moving) car more.
        Vector2 push = normal * (reach - distance);
        Move(a, -push * (invA / invSum));
        Move(b, push * (invB / invSum));

        // Bounce: only while they move toward each other.
        float closing = Vector2.Dot(b.car.velocity - a.car.velocity, normal);
        if (closing >= 0f) return;
        float e = (a.bounce + b.bounce) * 0.5f;
        float impulse = -(1f + e) * closing / invSum;
        a.car.velocity -= normal * (impulse * invA);
        b.car.velocity += normal * (impulse * invB);

        float strength = -closing;
        if (strength > 0.8f)
        {
            if (a.carAudio != null) a.carAudio.PlayWallHit(strength);
            else if (b.carAudio != null) b.carAudio.PlayWallHit(strength);
        }
    }

    static void Move(CarBumper c, Vector2 offset)
    {
        if (offset == Vector2.zero) return;
        Vector2 p = c.body.position + offset;
        c.body.position = p;
        c.transform.position = new Vector3(p.x, p.y, c.transform.position.z);
    }
}
