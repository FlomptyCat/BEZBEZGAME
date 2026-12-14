using UnityEngine;

/// <summary>
/// Sounds of one car: a V8 engine that revs through the gears (<see cref="EngineSound"/>), tire squeal in hard turns, gravel
/// rumble off the road, a splash when driving into mud, and knocks when hitting pylons or tire walls.
/// Works on any car with a RaceCar2DController (the main game and the track race).
/// </summary>
[RequireComponent(typeof(RaceCar2DController))]
public class CarAudio : MonoBehaviour
{
    [Range(0f, 1f)] public float engineVolume = 0.22f;
    [Range(0f, 1f)] public float skidVolume = 0.18f;
    [Range(0f, 1f)] public float offRoadVolume = 0.3f;
    [Tooltip("Speed at which the engine reaches its highest pitch.")]
    public float topSpeed = 7f;

    RaceCar2DController car;
    EngineSound engine;
    SkidMarks skidMarks;
    AudioSource skid, offRoad;
    bool wasOnMud;
    float lastHitTime;

    void Awake()
    {
        car = GetComponent<RaceCar2DController>();
        engine = gameObject.AddComponent<EngineSound>();
        engine.volume = engineVolume;
        skid = AddLoop("skid_loop");
        offRoad = AddLoop("offroad_loop");
    }

    AudioSource AddLoop(string clipName)
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.clip = GameAudio.Loop(clipName);
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = 0f;
        if (source.clip != null) source.Play();
        return source;
    }

    void Update()
    {
        float sfx = GameAudio.SfxVolume;
        float speed = car.CurrentSpeed;
        float speed01 = Mathf.Clamp01(speed / Mathf.Max(0.1f, topSpeed));

        // Engine: RPM through the gears from the speed; gas revs it (also on the grid during the countdown).
        engine.volume = engineVolume;
        engine.Speed01 = speed01;
        engine.Throttle = Mathf.Abs(car.ThrottleInput);

        // Tires squeal when the car slides or brakes hard on the road (the same moments it leaves tire tracks).
        if (skidMarks == null) skidMarks = GetComponent<SkidMarks>();
        float squeal = !car.OnRoad ? 0f
            : skidMarks != null ? skidMarks.Slip
            : Mathf.Clamp01((Mathf.Abs(car.SteerInput) - 0.5f) * 2f) * Mathf.Clamp01((speed - 3f) / 3f);
        skid.volume = Mathf.MoveTowards(skid.volume, skidVolume * sfx * squeal, Time.deltaTime * 2f);
        skid.pitch = 0.9f + speed01 * 0.2f;

        // Gravel / grass rumble off the road.
        float rumble = !car.OnRoad && !car.OnMud ? Mathf.Clamp01(speed / 3f) : 0f;
        offRoad.volume = Mathf.MoveTowards(offRoad.volume, offRoadVolume * sfx * rumble, Time.deltaTime * 3f);
        offRoad.pitch = 0.8f + speed01 * 0.5f;

        if (car.OnMud && !wasOnMud && speed > 0.5f) GameAudio.Play(Sfx.Splash, 0.8f, Random.Range(0.9f, 1.1f));
        wasOnMud = car.OnMud;
    }

    void OnCollisionEnter2D(Collision2D collision)
    {
        if (Time.time - lastHitTime < 0.1f) return;
        lastHitTime = Time.time;
        if (collision.collider.CompareTag("Pylon")) GameAudio.Play(Sfx.Pylon, 0.9f, Random.Range(0.9f, 1.15f));
        else GameAudio.Play(Sfx.Bump, 0.8f, Random.Range(0.9f, 1.1f));
    }

    /// <summary>For invisible walls that are not colliders (bridge rails).</summary>
    public void PlayWallHit(float strength)
    {
        if (Time.time - lastHitTime < 0.15f) return;
        lastHitTime = Time.time;
        GameAudio.Play(Sfx.Bump, Mathf.Clamp01(0.3f + strength * 0.15f), Random.Range(0.9f, 1.1f));
    }
}
