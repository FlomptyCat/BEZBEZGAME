using UnityEngine;

/// <summary>
/// A car engine that sounds like the real thing: two recorded-style loops (low and high RPM, see
/// Resources/BezBez/Sfx/engine_low and engine_high) are crossfaded and pitched by a simulated RPM. The RPM
/// comes from the speed through a gearbox, so it climbs through each gear and drops on every upshift; the
/// throttle makes it louder and revs it while standing still.
/// Set <see cref="Speed01"/> and <see cref="Throttle"/> every frame. <see cref="Fade"/>, <see cref="Pan"/> and
/// <see cref="PitchScale"/> are for whoever places the car in the mix (the main menu fades cars in and out).
/// </summary>
public class EngineSound : MonoBehaviour
{
    [Range(0f, 1f)] public float volume = 0.25f;

    /// <summary>Speed as a fraction of top speed (0..1).</summary>
    public float Speed01 { get; set; }
    /// <summary>Gas pedal, 0..1.</summary>
    public float Throttle { get; set; }
    /// <summary>Extra volume factor, 0..1.</summary>
    public float Fade { get; set; } = 1f;
    /// <summary>Stereo position, -1 (left) .. 1 (right).</summary>
    public float Pan { get; set; }
    /// <summary>Extra pitch factor (e.g. a Doppler shift).</summary>
    public float PitchScale { get; set; } = 1f;

    public float Rpm => rpm;
    public int Gear => gear + 1;

    const float IdleRpm = 900f;
    const float RedlineRpm = 7200f;
    const float LowClipRpm = 1000f;   // RPM at which engine_low plays at pitch 1
    const float HighClipRpm = 3500f;  // RPM at which engine_high plays at pitch 1
    const float CrossfadeFrom = 1500f, CrossfadeTo = 3300f;
    // Top of each gear as a fraction of top speed.
    static readonly float[] GearTop = { 0.2f, 0.36f, 0.53f, 0.7f, 0.86f, 1.04f };

    AudioSource low, high;
    float rpm = IdleRpm;
    int gear;
    float wobbleSeed;

    void Awake()
    {
        low = AddLoop("engine_low");
        high = AddLoop("engine_high");
        wobbleSeed = Random.value * 100f;
    }

    AudioSource AddLoop(string clipName)
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.clip = GameAudio.Loop(clipName);
        source.loop = true;
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = 0f;
        source.dopplerLevel = 0f;
        if (source.clip != null)
        {
            source.Play();
            source.time = Random.value * source.clip.length; // engines side by side don't phase together
        }
        return source;
    }

    void Update()
    {
        float speed = Mathf.Clamp01(Speed01);
        float throttle = Mathf.Clamp01(Throttle);

        // Gearbox: shift up near the redline, down when the engine would bog.
        if (gear < GearTop.Length - 1 && speed > GearTop[gear] * 0.96f) gear++;
        else if (gear > 0 && speed < GearTop[gear - 1] * 0.62f) gear--;

        float target = speed / GearTop[gear] * RedlineRpm;
        if (speed < 0.06f) target = Mathf.Max(target, IdleRpm + throttle * 3200f); // revving on the line
        target = Mathf.Clamp(target, IdleRpm, RedlineRpm);
        // Climbs with the load, drops fast on a shift.
        float rate = target > rpm ? 6f + throttle * 6f : 14f;
        rpm = Mathf.Lerp(rpm, target, 1f - Mathf.Exp(-rate * Time.deltaTime));

        float wobble = 1f + (Mathf.PerlinNoise(wobbleSeed, Time.time * 3f) - 0.5f) * 0.02f;
        float blend = Mathf.InverseLerp(CrossfadeFrom, CrossfadeTo, rpm);
        float load = 0.55f + 0.45f * Mathf.Max(throttle, rpm / RedlineRpm * 0.6f);
        float master = volume * GameAudio.SfxVolume * Mathf.Clamp01(Fade) * load;

        low.volume = master * Mathf.Cos(blend * Mathf.PI * 0.5f);
        high.volume = master * Mathf.Sin(blend * Mathf.PI * 0.5f) * 0.85f;
        low.pitch = Mathf.Clamp(rpm / LowClipRpm * wobble * PitchScale, 0.3f, 3f);
        high.pitch = Mathf.Clamp(rpm / HighClipRpm * wobble * PitchScale, 0.3f, 3f);
        low.panStereo = high.panStereo = Mathf.Clamp(Pan, -1f, 1f);
    }
}
