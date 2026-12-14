using System;
using System.Reflection;
using UnityEngine;

/// <summary>
/// The variables that describe a generated track. The [Range] attributes are the single source of truth
/// for the limits: the slider UI and Clamp() both read them.
/// </summary>
[Serializable]
public class TrackSettings
{
    [Tooltip("Random seed. Same seed + same settings = same track.")]
    [Range(0, 9999)] public int seed = 2025;

    [Tooltip("How many times the road crosses itself. The upper road at each crossing is a bridge.")]
    [Range(0, 3)] public int crossings = 1;

    [Tooltip("0 = bridges (one road goes over the other), 1 = intersections (the roads meet on the same level).")]
    [Range(0, 1)] public int crossingStyle = 0;

    public bool Intersections => crossingStyle == 1;

    [Tooltip("Number of corners (very sharp ones are split in two, so there can be more Bezier segments).")]
    [Range(5, 10)] public int turns = 8;

    [Tooltip("Average distance of the corners from the track's center, in world units.")]
    [Range(6f, 30f)] public float size = 16f;

    [Tooltip("Road width in world units.")]
    [Range(2f, 4f)] public float width = 2.5f;

    [Tooltip("Pylons and mud pits on the road.")]
    [Range(0, 10)] public int obstacles = 3;

    [Range(1, 9)] public int laps = 3;

    [Tooltip("Race speed class: 0 = 50cc (normal), 1 = 100cc, 2 = 150cc, 3 = 200cc. Each is 1.5x faster than the one before.")]
    [Range(0, 3)] public int speedClass = 0;

    public static readonly string[] SpeedClassNames = { "50CC", "100CC", "150CC", "200CC" };
    public string SpeedClassName => SpeedClassNames[Mathf.Clamp(speedClass, 0, SpeedClassNames.Length - 1)];
    /// <summary>How much faster than 50cc: 1, 1.5, 2.25, 3.375.</summary>
    public float SpeedMultiplier => Mathf.Pow(1.5f, Mathf.Clamp(speedClass, 0, SpeedClassNames.Length - 1));

    // Fixed shape tuning (not on the sliders).
    [NonSerialized] public float stretch = 1.3f;        // horizontal stretch of the loop
    [NonSerialized] public float irregularity = 0.45f;  // how much each corner's distance from the center varies
    [NonSerialized] public float angleJitter = 0.35f;   // how unevenly the corners are spread around the loop
    [NonSerialized] public float smoothness = 1f;       // Bezier handle length (1 = Catmull-Rom)

    public int Pylons => obstacles * 6;
    public int MudPits => (obstacles + 1) / 3;

    public TrackSettings Clone() => (TrackSettings)MemberwiseClone();

    public static RangeAttribute GetRange(string fieldName) =>
        typeof(TrackSettings).GetField(fieldName)?.GetCustomAttribute<RangeAttribute>();

    /// <summary>Clamps every field to its [Range].</summary>
    public void Clamp()
    {
        foreach (FieldInfo field in typeof(TrackSettings).GetFields())
        {
            var range = field.GetCustomAttribute<RangeAttribute>();
            if (range == null) continue;

            if (field.FieldType == typeof(int))
                field.SetValue(this, Mathf.Clamp((int)field.GetValue(this), (int)range.min, (int)range.max));
            else if (field.FieldType == typeof(float))
                field.SetValue(this, Mathf.Clamp((float)field.GetValue(this), range.min, range.max));
        }
    }

    /// <summary>Picks a random value inside its [Range] for every track setting except laps and the speed class.</summary>
    public void Randomize()
    {
        foreach (FieldInfo field in typeof(TrackSettings).GetFields())
        {
            var range = field.GetCustomAttribute<RangeAttribute>();
            if (range == null || field.Name == nameof(laps) || field.Name == nameof(speedClass)) continue;

            if (field.FieldType == typeof(int))
                field.SetValue(this, UnityEngine.Random.Range((int)range.min, (int)range.max + 1));
            else if (field.FieldType == typeof(float))
                field.SetValue(this, UnityEngine.Random.Range(range.min, range.max));
        }
    }
}
