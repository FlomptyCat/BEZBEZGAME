using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds a closed race track out of cubic Bezier segments from a <see cref="TrackSettings"/>.
///
/// 1. Corner points are placed around an ellipse with random radius/angle offsets (seeded). For every
///    crossing asked for, a run of corners is visited in reverse order, which makes the loop cross itself.
/// 2. Each pair of neighbouring corners becomes one cubic Bezier segment. The inner control points come from
///    Catmull-Rom tangents, so the loop is smooth (C1) where segments meet.
/// 3. The curve is resampled at equal arc-length steps; that centerline drives the road visuals, the
///    "Track" trigger circles the car uses for on-road grip, obstacle placement and lap tracking.
/// 4. Several seeded candidates are tried; the one whose crossings are closest to square and that has no
///    road overlapping road (except at the crossings) and no too-tight corners wins.
/// 5. Where the road crosses itself, one of the two passes is drawn again on top as a bridge
///    (shadow, walls, rails, deck) and the road underneath gets tunnel walls (see CrossingWalls). With
///    "intersections" the roads meet on the ground instead.
/// 6. Checkpoint gates and painted arrows show the way.
/// </summary>
public class ProceduralTrackGenerator : MonoBehaviour
{
    [Header("Assets")]
    [Tooltip("Unlit material for the road lines and mud (Sprites-Default).")]
    public Material lineMaterial;
    [Tooltip("Placed on the road as obstacles. Leave empty for no pylons.")]
    public GameObject pylonPrefab;

    [Header("Look")]
    public Color asphaltColor = new Color(0.23f, 0.23f, 0.25f);
    public Color curbColor = new Color(0.86f, 0.13f, 0.13f);
    public Color bridgeRailColor = new Color(0.72f, 0.75f, 0.8f);
    public Color bridgeDeckColor = new Color(0.29f, 0.29f, 0.32f);
    public Color bridgeWallColor = new Color(0.16f, 0.17f, 0.2f);
    public Color mudColor = new Color(0.42f, 0.28f, 0.13f, 0.95f);
    public Color handleColor = new Color(1f, 0.82f, 0.2f, 0.9f);
    [Tooltip("Width of the red/white curb on each side of the road.")]
    public float curbWidth = 0.4f;
    [Tooltip("Distance between centerline samples, in world units.")]
    public float sampleSpacing = 0.5f;

    [Header("Tire wall")]
    [Tooltip("Grass between the curbs and the white tire wall, in road widths (2/3: a bit closer than a road width).")]
    public float tireWallGap = 2f / 3f;
    public float tireDiameter = 0.4f;

    const int BezierStepsPerSegment = 48;
    const int ShapeAttempts = 48;
    const float MinCrossingAngle = 40f;
    const float SharpCornerAngle = 80f;

    // Sorting orders. Cars are 5, pylons 4; a car on a bridge is drawn at BridgeCarSortingOrder.
    const int SortCurb = 0, SortAsphalt = 1, SortMarkings = 2, SortMud = 3, SortJunction = 3, SortPosts = 6;
    const int SortTunnelWalls = 9, SortBridgeShadow = 10, SortBridgeWalls = 11, SortBridgeRails = 12, SortBridgeDeck = 13, SortBridgeMarkings = 14;
    const int SortGizmoLines = 30, SortGizmoDots = 31;
    const int SortTires = 4;
    public const int BridgeCarSortingOrder = 20;

    struct BezierSegment
    {
        public Vector2 p0, p1, p2, p3;

        public Vector2 Evaluate(float t)
        {
            float u = 1f - t;
            return u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
        }
    }

    /// <summary>A place where the road crosses itself. The pass through <see cref="upper"/> is the bridge.</summary>
    public struct Crossing
    {
        public int upper, lower;   // centerline indices of the two passes at the crossing point
        public Vector2 point;
        public float angle;        // 0..90 degrees between the two passes
        public int halfSpan;       // bridge length on each side of the crossing, in centerline samples
    }

    public TrackSettings Settings { get; private set; }
    /// <summary>Evenly spaced points along the middle of the road (closed loop; the last point connects to the first).</summary>
    public IReadOnlyList<Vector2> Centerline => centerline;
    public IReadOnlyList<Crossing> Crossings => crossings;
    public float Length { get; private set; }
    public Bounds Bounds { get; private set; }
    public int SegmentCount => segments.Count;

    /// <summary>The white tire wall around the track (null before the first Generate).</summary>
    public TireWall TireWall { get; private set; }

    /// <summary>Distance from the road centerlines to the middle of the tire wall.</summary>
    public float TireWallDistance => Settings.width * (0.5f + tireWallGap) + curbWidth + tireDiameter * 0.5f;

    /// <summary>Where to put the car: a little behind the start/finish line.</summary>
    public Vector2 StartPosition => centerline.Count > 0 ? centerline[0] - tangents[0] * 1.5f : (Vector2)transform.position;
    /// <summary>Direction of travel at the start line, in degrees (0 = +X).</summary>
    public float StartHeadingDegrees => centerline.Count > 0 ? Mathf.Atan2(tangents[0].y, tangents[0].x) * Mathf.Rad2Deg : 90f;

    /// <summary>
    /// Grid slot behind the start line. Up to 2 cars side by side across the road (slot 0 on the left),
    /// further cars in rows behind them.
    /// </summary>
    public Vector2 GetGridPosition(int slot, int carCount)
    {
        if (centerline.Count == 0 || carCount <= 1) return StartPosition;
        int row = slot / 2;
        int inRow = Mathf.Min(2, carCount - row * 2);
        float spacing = Settings.width * 0.45f;
        float across = ((inRow - 1) * 0.5f - slot % 2) * spacing; // positive = left of the direction of travel
        return StartPosition - tangents[0] * (row * 1.4f) + Perpendicular(tangents[0]) * across;
    }

    readonly List<Vector2> controlPoints = new List<Vector2>();
    readonly List<BezierSegment> segments = new List<BezierSegment>();
    readonly List<Vector2> centerline = new List<Vector2>();
    readonly List<Vector2> tangents = new List<Vector2>();
    readonly List<Crossing> crossings = new List<Crossing>();
    readonly List<int> checkpoints = new List<int>();
    float sampleStep = 0.5f;

    Transform trackRoot;
    GameObject controlPointRoot;
    bool controlPointsVisible = true;

    // Runtime-created materials, textures and sprites (destroyed with this component).
    Material roadMaterial, curbMaterial, dashMaterial, checkerMaterial;
    Sprite circleSprite;
    readonly List<Object> ownedAssets = new List<Object>();

    // ---------------------------------------------------------------- public API

    public void Generate(TrackSettings settings)
    {
        Settings = settings.Clone();
        Settings.Clamp();
        EnsureResources();
        Clear();

        trackRoot = new GameObject("Generated Track").transform;
        trackRoot.SetParent(transform, false);

        // Separate random streams, so e.g. changing the obstacle count doesn't change the shape.
        BuildShape(new System.Random(Settings.seed));

        BuildRoadVisuals();
        if (Settings.Intersections) BuildIntersections();
        else BuildBridges();
        BuildStartLine();
        BuildCheckpoints();
        BuildDirectionArrows();
        BuildRoadTriggers();
        BuildTireWall();
        BuildControlPointGizmos();
        PlaceMudPits(new System.Random(Settings.seed * 31 + 7));
        PlacePylons(new System.Random(Settings.seed * 131 + 3));
    }

    public void Clear()
    {
        if (trackRoot != null) Destroy(trackRoot.gameObject);
        trackRoot = null;
        controlPointRoot = null;
    }

    /// <summary>Show or hide the Bezier anchors and handles.</summary>
    public void SetControlPointsVisible(bool visible)
    {
        controlPointsVisible = visible;
        if (controlPointRoot != null) controlPointRoot.SetActive(visible);
    }

    /// <summary>
    /// Index of the centerline sample closest to <paramref name="position"/>.
    /// Pass the previous result as <paramref name="hint"/> to only search nearby and to stay on the same pass
    /// where the road crosses itself (samples far from the hint along the track count as further away).
    /// </summary>
    public int FindClosestIndex(Vector2 position, int hint = -1, int window = 60)
    {
        int n = centerline.Count;
        if (n == 0) return -1;

        bool searchAll = hint < 0 || window * 2 + 1 >= n;
        int from = searchAll ? 0 : hint - window;
        int to = searchAll ? n - 1 : hint + window;

        int best = 0;
        float bestCost = float.MaxValue;
        for (int k = from; k <= to; k++)
        {
            int i = ((k % n) + n) % n;
            float cost = (centerline[i] - position).sqrMagnitude;
            if (!searchAll)
            {
                float along = (k - hint) * sampleStep * 0.25f;
                cost += along * along;
            }
            if (cost < bestCost)
            {
                bestCost = cost;
                best = i;
            }
        }
        return best;
    }

    /// <summary>Centerline indices of the checkpoints, in driving order. Checkpoint 0 is the start / finish line.</summary>
    public IReadOnlyList<int> Checkpoints => checkpoints;

    /// <summary>Distance between centerline samples, in world units.</summary>
    public float SampleStep => sampleStep;

    public Vector2 TangentAt(int index) => tangents[Wrap(index)];

    /// <summary>Unit vector pointing to the left of the direction of travel.</summary>
    public Vector2 NormalAt(int index) => Perpendicular(tangents[Wrap(index)]);

    public Vector2 PointAt(int index) => centerline[Wrap(index)];

    public int Wrap(int index)
    {
        int n = centerline.Count;
        return n == 0 ? 0 : ((index % n) + n) % n;
    }

    /// <summary>How many samples you drive forward from <paramref name="from"/> to reach <paramref name="to"/> (0 .. n-1).</summary>
    public int ForwardDistance(int from, int to) => Wrap(to - from);

    /// <summary>The crossing whose bridge deck covers sample <paramref name="index"/> (-1 = none, or the track uses intersections).</summary>
    public int BridgeAt(int index)
    {
        if (Settings == null || Settings.Intersections) return -1;
        for (int k = 0; k < crossings.Count; k++)
            if (CircularDistance(index, crossings[k].upper) <= crossings[k].halfSpan) return k;
        return -1;
    }

    /// <summary>The crossing whose tunnel (the road under a bridge) covers sample <paramref name="index"/>, or -1.</summary>
    public int TunnelAt(int index)
    {
        if (Settings == null || Settings.Intersections) return -1;
        for (int k = 0; k < crossings.Count; k++)
            if (CircularDistance(index, crossings[k].lower) <= crossings[k].halfSpan) return k;
        return -1;
    }

    /// <summary>Half the drivable width between a bridge's walls.</summary>
    public float BridgeHalfWidth => Settings.width * 0.5f - curbWidth * 0.25f;

    /// <summary>Half the drivable width between the tunnel walls under a bridge (curbs included).</summary>
    public float TunnelHalfWidth => Settings.width * 0.5f + curbWidth;

    // ---------------------------------------------------------------- shape

    /// <summary>Tries several seeded candidates and keeps the best one (see the class summary).</summary>
    void BuildShape(System.Random rng)
    {
        var best = new List<Vector2>();
        float bestScore = float.MaxValue;
        bool lastIsBest = false;

        for (int attempt = 0; attempt < ShapeAttempts; attempt++)
        {
            BuildControlPoints(rng);
            BuildBezierSegments();
            SampleCenterline();
            FindCrossings();
            float score = ScoreShape();

            lastIsBest = score < bestScore;
            if (lastIsBest)
            {
                bestScore = score;
                best.Clear();
                best.AddRange(controlPoints);
            }
            if (score <= 0f) break;
        }

        if (!lastIsBest)
        {
            controlPoints.Clear();
            controlPoints.AddRange(best);
            BuildBezierSegments();
            SampleCenterline();
            FindCrossings();
        }

        MoveStartAwayFromCrossings();
        ChooseBridges();
    }

    void BuildControlPoints(System.Random rng)
    {
        controlPoints.Clear();
        int target = Settings.crossings;
        int n = Mathf.Max(Settings.turns, 4 + target * 2);
        // Each crossing needs a bit more room; a very compact track grows just enough to fit its crossings apart.
        float size = target >= 2 ? Mathf.Max(Settings.size, 4f * target + (Settings.width - 2f) * 1.5f) : Settings.size;
        float baseRadius = size * (1f + 0.12f * target);
        // A small loop only has room for so many corners (they are pushed at least minGap apart below).
        float loopLength = Mathf.PI * 2f * baseRadius * (1f + Settings.stretch) * 0.5f;
        n = Mathf.Clamp(Mathf.FloorToInt(loopLength / (Settings.width * 2.5f) * 0.8f), 4 + target * 2, n);
        float step = Mathf.PI * 2f / n;

        for (int i = 0; i < n; i++)
        {
            float angle = i * step + Range(rng, -1f, 1f) * Settings.angleJitter * step * 0.4f;
            float radius = baseRadius * (1f + Range(rng, -1f, 1f) * Settings.irregularity * 0.55f);
            controlPoints.Add(new Vector2(Mathf.Cos(angle) * radius * Settings.stretch, Mathf.Sin(angle) * radius));
        }

        // Visiting a run of corners backwards makes the loop cross itself once (a figure 8).
        for (int k = 0; k < target; k++)
        {
            int start = rng.Next(n);
            int run = rng.Next(2, n - 2);
            for (int a = 0, b = run - 1; a < b; a++, b--)
            {
                int i = (start + 1 + a) % n;
                int j = (start + 1 + b) % n;
                (controlPoints[i], controlPoints[j]) = (controlPoints[j], controlPoints[i]);
            }
        }

        // Push neighbouring corners apart so the road doesn't fold over itself between them.
        float minGap = Settings.width * 2.5f;
        for (int iteration = 0; iteration < 4; iteration++)
        {
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                Vector2 d = controlPoints[j] - controlPoints[i];
                float dist = d.magnitude;
                if (dist >= minGap || dist < 1e-4f) continue;

                Vector2 push = d / dist * ((minGap - dist) * 0.5f);
                controlPoints[i] -= push;
                controlPoints[j] += push;
            }
        }

        RoundSharpCorners();
    }

    /// <summary>
    /// Replaces every corner that turns more than <see cref="SharpCornerAngle"/> with two corners a little way
    /// along its two edges (a chamfer), so the road turns in two softer bends instead of one hairpin.
    /// </summary>
    void RoundSharpCorners()
    {
        for (int pass = 0; pass < 2; pass++)
        {
            int n = controlPoints.Count;
            var rounded = new List<Vector2>(n * 2);
            for (int i = 0; i < n; i++)
            {
                Vector2 previous = controlPoints[(i - 1 + n) % n], corner = controlPoints[i], next = controlPoints[(i + 1) % n];
                Vector2 toPrevious = previous - corner, toNext = next - corner;
                if (Vector2.Angle(-toPrevious, toNext) < SharpCornerAngle)
                {
                    rounded.Add(corner);
                    continue;
                }
                float cut = Mathf.Min(toPrevious.magnitude, toNext.magnitude) * 0.3f;
                rounded.Add(corner + toPrevious.normalized * cut);
                rounded.Add(corner + toNext.normalized * cut);
            }
            if (rounded.Count == n) return;
            controlPoints.Clear();
            controlPoints.AddRange(rounded);
        }
    }

    void BuildBezierSegments()
    {
        segments.Clear();
        int n = controlPoints.Count;
        float handleScale = Settings.smoothness / 3f; // 1/3 of the tangent = exact Catmull-Rom curve

        for (int i = 0; i < n; i++)
        {
            Vector2 previous = controlPoints[(i - 1 + n) % n];
            Vector2 a = controlPoints[i];
            Vector2 b = controlPoints[(i + 1) % n];
            Vector2 next = controlPoints[(i + 2) % n];

            // Centripetal Catmull-Rom: knot spacing = sqrt(distance). Unlike the uniform version it never makes
            // cusps or little loops when corners are unevenly spaced.
            float t0 = Knot(previous, a), t1 = Knot(a, b), t2 = Knot(b, next);
            Vector2 tangentA = ((a - previous) / t0 - (b - previous) / (t0 + t1) + (b - a) / t1) * t1;
            Vector2 tangentB = ((b - a) / t1 - (next - a) / (t1 + t2) + (next - b) / t2) * t1;

            segments.Add(new BezierSegment
            {
                p0 = a,
                p1 = a + tangentA * handleScale,
                p2 = b - tangentB * handleScale,
                p3 = b,
            });
        }
    }

    static float Knot(Vector2 from, Vector2 to) => Mathf.Max(0.01f, Mathf.Sqrt(Vector2.Distance(from, to)));

    void SampleCenterline()
    {
        // Dense samples in Bezier parameter space (t is not proportional to distance)...
        var raw = new List<Vector2>(segments.Count * BezierStepsPerSegment);
        foreach (BezierSegment segment in segments)
            for (int s = 0; s < BezierStepsPerSegment; s++)
                raw.Add(segment.Evaluate(s / (float)BezierStepsPerSegment));

        int m = raw.Count;
        var cumulative = new float[m + 1];
        for (int i = 0; i < m; i++)
            cumulative[i + 1] = cumulative[i] + Vector2.Distance(raw[i], raw[(i + 1) % m]);
        Length = cumulative[m];

        // ...then resampled at equal distances along the curve.
        int count = Mathf.Max(16, Mathf.RoundToInt(Length / sampleSpacing));
        float ds = Length / count;
        sampleStep = ds;
        centerline.Clear();
        int seg = 0;
        for (int k = 0; k < count; k++)
        {
            float d = k * ds;
            while (seg < m - 1 && cumulative[seg + 1] < d) seg++;
            float segLength = cumulative[seg + 1] - cumulative[seg];
            float t = segLength > 1e-6f ? (d - cumulative[seg]) / segLength : 0f;
            centerline.Add(Vector2.Lerp(raw[seg], raw[(seg + 1) % m], t));
        }

        ComputeTangentsAndBounds();
    }

    void ComputeTangentsAndBounds()
    {
        int count = centerline.Count;
        tangents.Clear();
        for (int i = 0; i < count; i++)
        {
            Vector2 t = centerline[(i + 1) % count] - centerline[(i - 1 + count) % count];
            tangents.Add(t.sqrMagnitude > 1e-8f ? t.normalized : Vector2.right);
        }

        Vector2 min = centerline[0], max = centerline[0];
        foreach (Vector2 p in centerline)
        {
            min = Vector2.Min(min, p);
            max = Vector2.Max(max, p);
        }
        float pad = Mathf.Max(Settings.width * 0.5f + curbWidth + 2f, TireWallDistance + tireDiameter + 0.3f); // the tire wall in view
        Bounds = new Bounds((min + max) * 0.5f, (Vector3)(max - min) + new Vector3(pad * 2f, pad * 2f, 0f));
    }

    // ---------------------------------------------------------------- crossings

    float RoadClearance => Settings.width + curbWidth * 2f + 0.5f;

    // Centerline samples bucketed by grid cell, so the crossing and overlap checks only compare nearby samples.
    readonly Dictionary<long, List<int>> grid = new Dictionary<long, List<int>>();
    float gridCell = 1f;

    void BuildGrid(float cell)
    {
        gridCell = cell;
        foreach (List<int> bucket in grid.Values) bucket.Clear();
        for (int i = 0; i < centerline.Count; i++)
        {
            long key = GridKey(Mathf.FloorToInt(centerline[i].x / cell), Mathf.FloorToInt(centerline[i].y / cell));
            if (!grid.TryGetValue(key, out List<int> bucket)) grid[key] = bucket = new List<int>();
            bucket.Add(i);
        }
    }

    static long GridKey(int x, int y) => ((long)x << 32) ^ (uint)y;

    /// <summary>Calls <paramref name="visit"/> for every sample in the 3x3 cells around <paramref name="p"/>.</summary>
    void ForEachNearby(Vector2 p, System.Action<int> visit)
    {
        int cx = Mathf.FloorToInt(p.x / gridCell), cy = Mathf.FloorToInt(p.y / gridCell);
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
                if (grid.TryGetValue(GridKey(cx + dx, cy + dy), out List<int> bucket))
                    foreach (int j in bucket) visit(j);
    }

    void FindCrossings()
    {
        crossings.Clear();
        int n = centerline.Count;
        BuildGrid(Mathf.Max(RoadClearance, 2f));

        for (int i = 0; i < n; i++)
        {
            Vector2 a = centerline[i], b = centerline[(i + 1) % n];
            ForEachNearby(a, j =>
            {
                if (j <= i + 1 || (i == 0 && j == n - 1)) return; // each pair once, skip neighbours
                Vector2 c = centerline[j], d = centerline[(j + 1) % n];

                Vector2 r = b - a, s = d - c;
                float denominator = r.x * s.y - r.y * s.x;
                if (Mathf.Abs(denominator) < 1e-9f) return;
                Vector2 ac = c - a;
                float t = (ac.x * s.y - ac.y * s.x) / denominator;
                float u = (ac.x * r.y - ac.y * r.x) / denominator;
                if (t < 0f || t >= 1f || u < 0f || u >= 1f) return;

                float angle = Vector2.Angle(r, s);
                if (angle > 90f) angle = 180f - angle;

                // The bridge reaches past the other road (wider when crossing at a slant) plus a short ramp.
                float span = (Settings.width + curbWidth * 2f) * 0.5f / Mathf.Sin(Mathf.Max(angle, 20f) * Mathf.Deg2Rad) + 1.5f;
                crossings.Add(new Crossing
                {
                    upper = i,
                    lower = j,
                    point = a + r * t,
                    angle = angle,
                    halfSpan = Mathf.CeilToInt(span / sampleStep),
                });
            });
        }
    }

    // Score parts of the last ScoreShape() call (handy when tuning).
    int lastOverlaps, lastTightSamples;

    /// <summary>0 = a great track. Penalties for the wrong number of crossings, shallow crossings, crossings
    /// close together, road running over road outside the crossings, and corners too tight to drive.</summary>
    float ScoreShape()
    {
        float score = Mathf.Abs(crossings.Count - Settings.crossings) * 100f;

        for (int k = 0; k < crossings.Count; k++)
        {
            if (crossings[k].angle < MinCrossingAngle) score += (MinCrossingAngle - crossings[k].angle) * 2f;
            // A tiny loop (the road folding over itself in a hairpin) is not a real crossing.
            if (CircularDistance(crossings[k].upper, crossings[k].lower) < crossings[k].halfSpan * 6) score += 80f;
            for (int m = k + 1; m < crossings.Count; m++)
                if (Vector2.Distance(crossings[k].point, crossings[m].point) < Settings.width * 5f) score += 50f;
        }

        // grid was built by FindCrossings with cells of RoadClearance (or bigger)
        int n = centerline.Count;
        float clearance = RoadClearance;
        float clearanceSqr = clearance * clearance;
        int minGap = Mathf.CeilToInt(clearance * 2.2f / sampleStep);
        int overlaps = 0;
        for (int i = 0; i < n; i += 2)
        {
            Vector2 p = centerline[i];
            ForEachNearby(p, j =>
            {
                if (CircularDistance(i, j) < minGap) return;
                if ((p - centerline[j]).sqrMagnitude >= clearanceSqr) return;
                if (!AtSameCrossing(i, j)) overlaps++;
            });
        }
        lastOverlaps = overlaps;
        score += overlaps * 0.5f;

        float minRadius = Settings.width * 0.7f;
        int tight = 0;
        for (int i = 0; i < n; i++)
            if (CurvatureRadius(i) < minRadius) tight++;
        lastTightSamples = tight;
        score += tight * 0.5f;
        return score;
    }

    bool AtSameCrossing(int i, int j)
    {
        foreach (Crossing c in crossings)
        {
            int zone = Mathf.CeilToInt(c.halfSpan * 2f);
            bool iUpper = CircularDistance(i, c.upper) <= zone, iLower = CircularDistance(i, c.lower) <= zone;
            bool jUpper = CircularDistance(j, c.upper) <= zone, jLower = CircularDistance(j, c.lower) <= zone;
            if ((iUpper && jLower) || (iLower && jUpper)) return true;
        }
        return false;
    }

    float CurvatureRadius(int i)
    {
        int n = centerline.Count;
        Vector2 p0 = centerline[(i - 2 + n) % n], p1 = centerline[i], p2 = centerline[(i + 2) % n];
        Vector2 a = p1 - p0, b = p2 - p1, c = p2 - p0;
        float cross = Mathf.Abs(a.x * b.y - a.y * b.x);
        if (cross < 1e-7f) return float.MaxValue;
        return a.magnitude * b.magnitude * c.magnitude / (2f * cross);
    }

    /// <summary>Rotates the centerline so the start line is as far as possible from every crossing.</summary>
    void MoveStartAwayFromCrossings()
    {
        int n = centerline.Count;
        if (crossings.Count == 0 || n == 0) return;

        int bestStart = 0, bestDistance = -1;
        for (int s = 0; s < n; s++)
        {
            int nearest = int.MaxValue;
            foreach (Crossing c in crossings)
                nearest = Mathf.Min(nearest, Mathf.Min(CircularDistance(s, c.upper), CircularDistance(s, c.lower)));
            if (nearest > bestDistance)
            {
                bestDistance = nearest;
                bestStart = s;
            }
        }
        if (bestStart == 0) return;

        var rotated = new List<Vector2>(n);
        for (int k = 0; k < n; k++) rotated.Add(centerline[(k + bestStart) % n]);
        centerline.Clear();
        centerline.AddRange(rotated);
        ComputeTangentsAndBounds();

        for (int k = 0; k < crossings.Count; k++)
        {
            Crossing c = crossings[k];
            c.upper = (c.upper - bestStart + n) % n;
            c.lower = (c.lower - bestStart + n) % n;
            crossings[k] = c;
        }
    }

    /// <summary>Alternates which pass goes over, so a figure 8 with several crossings weaves over and under.</summary>
    void ChooseBridges()
    {
        crossings.Sort((x, y) => Mathf.Min(x.upper, x.lower).CompareTo(Mathf.Min(y.upper, y.lower)));
        for (int k = 0; k < crossings.Count; k++)
        {
            if (k % 2 == 0) continue;
            Crossing c = crossings[k];
            (c.upper, c.lower) = (c.lower, c.upper);
            crossings[k] = c;
        }
    }

    int CircularDistance(int a, int b)
    {
        int n = centerline.Count;
        int d = Mathf.Abs(a - b) % n;
        return Mathf.Min(d, n - d);
    }

    bool NearCrossing(int index, float extraUnits)
    {
        int extra = Mathf.CeilToInt(extraUnits / sampleStep);
        foreach (Crossing c in crossings)
            if (CircularDistance(index, c.upper) <= c.halfSpan + extra || CircularDistance(index, c.lower) <= c.halfSpan + extra)
                return true;
        return false;
    }

    // ---------------------------------------------------------------- visuals & colliders

    void BuildRoadVisuals()
    {
        var points = new Vector3[centerline.Count];
        for (int i = 0; i < points.Length; i++) points[i] = centerline[i];

        // Curb texture is 2 px (red, white); a texture scale of 0.5 makes each stripe 1 unit long.
        CreateLine("Curbs", trackRoot, curbMaterial, Settings.width + curbWidth * 2f, Color.white, SortCurb, points, true, new Vector2(0.5f, 1f));
        CreateLine("Asphalt", trackRoot, roadMaterial, Settings.width, asphaltColor, SortAsphalt, points, true, Vector2.one);
        // Dash texture is 2 px (white, clear); 1/3 makes 1.5 unit dashes with 1.5 unit gaps.
        CreateLine("Center Line", trackRoot, dashMaterial, 0.14f, new Color(1f, 1f, 1f, 0.8f), SortMarkings, points, true, new Vector2(1f / 3f, 1f));
    }

    /// <summary>The upper pass of every crossing, drawn again on top: drop shadow, grey rails and the deck.</summary>
    void BuildBridges()
    {
        if (crossings.Count == 0) return;
        var parent = CreateChild("Bridges", trackRoot);
        Vector3 shadowOffset = new Vector3(0.35f, -0.5f, 0f);

        foreach (Crossing c in crossings)
        {
            Vector3[] deck = Span(c.upper, c.halfSpan, Vector3.zero);
            Vector3[] shadow = Span(c.upper, Mathf.Max(1, c.halfSpan - 2), shadowOffset);

            var bridge = CreateChild("Bridge", parent);
            float outer = Settings.width + curbWidth * 2f + 0.3f;
            CreateLine("Shadow", bridge, roadMaterial, outer, new Color(0f, 0f, 0f, 0.45f), SortBridgeShadow, shadow, false, Vector2.one);
            CreateLine("Walls", bridge, roadMaterial, outer, bridgeWallColor, SortBridgeWalls, deck, false, Vector2.one);
            CreateLine("Rails", bridge, roadMaterial, Settings.width + curbWidth * 2f - 0.2f, bridgeRailColor, SortBridgeRails, deck, false, Vector2.one);
            CreateLine("Deck", bridge, roadMaterial, Settings.width - curbWidth * 0.5f, bridgeDeckColor, SortBridgeDeck, deck, false, Vector2.one);
            CreateLine("Center Line", bridge, dashMaterial, 0.14f, new Color(1f, 1f, 1f, 0.8f), SortBridgeMarkings, deck, false, new Vector2(1f / 3f, 1f));

            // Tunnel walls along both sides of the road underneath; they show at the tunnel mouths.
            float side = Settings.width * 0.5f + curbWidth + 0.12f;
            for (int s = -1; s <= 1; s += 2)
            {
                var wall = new Vector3[c.halfSpan * 2 + 1];
                for (int k = -c.halfSpan; k <= c.halfSpan; k++)
                    wall[k + c.halfSpan] = PointAt(c.lower + k) + NormalAt(c.lower + k) * (side * s);
                CreateLine("Tunnel Wall", bridge, roadMaterial, 0.28f, bridgeWallColor, SortTunnelWalls, wall, false, Vector2.one);
            }
        }
    }

    /// <summary>
    /// Flat crossings: both roads meet on the ground. Plain asphalt over the junction covers the center
    /// lines and curbs where the roads overlap.
    /// </summary>
    void BuildIntersections()
    {
        if (crossings.Count == 0) return;
        var parent = CreateChild("Intersections", trackRoot);
        foreach (Crossing c in crossings)
        {
            float sin = Mathf.Sin(Mathf.Max(c.angle, 20f) * Mathf.Deg2Rad);
            int half = Mathf.CeilToInt(((Settings.width * 0.5f + curbWidth) / sin + 0.2f) / sampleStep);
            var junction = CreateChild("Intersection", parent);
            CreateLine("Junction A", junction, roadMaterial, Settings.width, asphaltColor, SortJunction, Span(c.upper, half, Vector3.zero), false, Vector2.one);
            CreateLine("Junction B", junction, roadMaterial, Settings.width, asphaltColor, SortJunction, Span(c.lower, half, Vector3.zero), false, Vector2.one);
        }
    }

    /// <summary>
    /// Evenly spread gates (yellow band across the road with a post on each side), away from the crossings.
    /// The race only counts a lap when every gate was passed in order.
    /// </summary>
    void BuildCheckpoints()
    {
        checkpoints.Clear();
        checkpoints.Add(0);
        int n = centerline.Count;
        int count = Mathf.Clamp(Mathf.RoundToInt(Length / 28f), 4, 10);
        var parent = CreateChild("Checkpoints", trackRoot);
        var gateColor = new Color(1f, 0.85f, 0.2f, 0.55f);
        float edge = Settings.width * 0.5f + curbWidth;

        for (int k = 1; k < count; k++)
        {
            int index = k * n / count;
            for (int tries = 0; tries < n / count / 2 && NearCrossing(index, 2f); tries++) index = Wrap(index + 1);
            checkpoints.Add(index);

            Vector2 p = PointAt(index), across = NormalAt(index);
            var gate = CreateChild($"Checkpoint {k}", parent);
            CreateLine("Band", gate, roadMaterial, 0.35f, gateColor, SortMarkings, new Vector3[] { p - across * edge, p + across * edge }, false, Vector2.one);
            CreateDot("Post", gate, p + across * (edge + 0.3f), 0.6f, new Color(1f, 0.85f, 0.2f), SortPosts);
            CreateDot("Post", gate, p - across * (edge + 0.3f), 0.6f, new Color(1f, 0.85f, 0.2f), SortPosts);
        }
    }

    /// <summary>Faint arrows painted on the road showing which way to drive.</summary>
    void BuildDirectionArrows()
    {
        int n = centerline.Count;
        int step = Mathf.Max(4, Mathf.RoundToInt(9f / sampleStep));
        var parent = CreateChild("Direction Arrows", trackRoot);
        var color = new Color(1f, 1f, 1f, 0.3f);

        for (int i = step / 2; i < n - 6; i += step)
        {
            if (i < 6 || NearCrossing(i, 1f) || NearCheckpoint(i, 2f)) continue;
            Vector2 p = PointAt(i), t = TangentAt(i), side = NormalAt(i);
            var chevron = new Vector3[] { p - t * 0.35f + side * 0.6f, p + t * 0.35f, p - t * 0.35f - side * 0.6f };
            CreateLine("Arrow", parent, roadMaterial, 0.16f, color, SortMarkings, chevron, false, Vector2.one).numCornerVertices = 0;
        }
    }

    bool NearCheckpoint(int index, float units)
    {
        int range = Mathf.CeilToInt(units / sampleStep);
        foreach (int c in checkpoints)
            if (CircularDistance(index, c) <= range) return true;
        return false;
    }

    Vector3[] Span(int center, int halfSpan, Vector3 offset)
    {
        int n = centerline.Count;
        var points = new Vector3[halfSpan * 2 + 1];
        for (int k = -halfSpan; k <= halfSpan; k++)
            points[k + halfSpan] = (Vector3)centerline[((center + k) % n + n) % n] + offset;
        return points;
    }

    void BuildStartLine()
    {
        Vector2 center = centerline[0];
        Vector2 across = Perpendicular(tangents[0]) * (Settings.width * 0.5f);
        var points = new Vector3[] { center - across, center + across };
        // A 1 unit wide line with a 2x2 checker texture tiled once per unit gives 0.5 x 0.5 squares.
        CreateLine("Start-Finish Line", trackRoot, checkerMaterial, 1f, Color.white, SortMarkings, points, false, Vector2.one);
    }

    /// <summary>
    /// Trigger circles tagged "Track" along the road, like the hand-made tracks use.
    /// RaceCar2DController counts them to know whether it is on the road.
    /// </summary>
    void BuildRoadTriggers()
    {
        var parent = CreateChild("Road Triggers", trackRoot);
        float spacing = Mathf.Max(0.75f, Settings.width * 0.45f);
        int stride = Mathf.Max(1, Mathf.RoundToInt(spacing / sampleStep));
        float radius = Settings.width * 0.5f + curbWidth * 0.5f;

        for (int i = 0; i < centerline.Count; i += stride)
        {
            var go = new GameObject("Road");
            go.tag = "Track";
            go.transform.SetParent(parent, false);
            go.transform.position = centerline[i];
            var trigger = go.AddComponent<CircleCollider2D>();
            trigger.isTrigger = true;
            trigger.radius = radius;
        }
    }

    /// <summary>The white tire wall, a road width of grass out from the edges of all the roads (see TireWall).</summary>
    void BuildTireWall()
    {
        TireWall = TireWall.Build(trackRoot, centerline, TireWallDistance, tireDiameter, roadMaterial, SortTires);
    }

    void BuildControlPointGizmos()
    {
        controlPointRoot = CreateChild("Bezier Control Points", trackRoot).gameObject;

        // Keep the handles readable when the overview camera zooms out on big tracks.
        float scale = Mathf.Max(1f, Settings.size * Mathf.Max(1f, Settings.stretch) / 25f);
        float lineWidth = 0.15f * scale;

        foreach (BezierSegment s in segments)
        {
            CreateLine("Handle", controlPointRoot.transform, roadMaterial, lineWidth, handleColor, SortGizmoLines, new Vector3[] { s.p0, s.p1 }, false, Vector2.one);
            CreateLine("Handle", controlPointRoot.transform, roadMaterial, lineWidth, handleColor, SortGizmoLines, new Vector3[] { s.p3, s.p2 }, false, Vector2.one);
            CreateDot("Anchor", controlPointRoot.transform, s.p0, 1.2f * scale, Color.white);
            CreateDot("Handle Point", controlPointRoot.transform, s.p1, 0.75f * scale, handleColor);
            CreateDot("Handle Point", controlPointRoot.transform, s.p2, 0.75f * scale, handleColor);
        }

        controlPointRoot.SetActive(controlPointsVisible);
    }

    void PlaceMudPits(System.Random rng)
    {
        if (Settings.MudPits <= 0) return;
        var parent = CreateChild("Mud Pits", trackRoot);
        var placed = new List<Vector2>();

        for (int i = 0; i < Settings.MudPits; i++)
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                // Keep the start straight and the bridges clear.
                int index = Mathf.FloorToInt(Range(rng, 0.12f, 0.95f) * centerline.Count);
                if (NearCrossing(index, Settings.width)) continue;
                Vector2 position = centerline[index] + Perpendicular(tangents[index]) * (Range(rng, -0.3f, 0.3f) * Settings.width);
                float radius = Settings.width * Range(rng, 0.3f, 0.45f);
                if (IsNear(placed, position, Settings.width * 2f)) continue;

                var go = new GameObject("Mud Pit");
                go.tag = "MudPit";
                go.transform.SetParent(parent, false);
                go.transform.position = position;
                go.transform.localScale = Vector3.one * (radius * 2f);

                var sprite = go.AddComponent<SpriteRenderer>();
                sprite.sprite = circleSprite;
                sprite.sharedMaterial = roadMaterial;
                sprite.color = mudColor;
                sprite.sortingOrder = SortMud;

                var trigger = go.AddComponent<CircleCollider2D>();
                trigger.isTrigger = true;
                trigger.radius = 0.5f;

                placed.Add(position);
                break;
            }
        }
    }

    void PlacePylons(System.Random rng)
    {
        if (pylonPrefab == null || Settings.Pylons <= 0) return;
        var parent = CreateChild("Pylons", trackRoot);
        var placed = new List<Vector2>();

        for (int i = 0; i < Settings.Pylons; i++)
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                int index = Mathf.FloorToInt(Range(rng, 0.1f, 0.96f) * centerline.Count);
                if (NearCrossing(index, Settings.width)) continue;
                Vector2 position = centerline[index] + Perpendicular(tangents[index]) * (Range(rng, -0.38f, 0.38f) * Settings.width);
                if (IsNear(placed, position, 1.2f)) continue;

                Instantiate(pylonPrefab, position, Quaternion.Euler(0f, 0f, Range(rng, 0f, 360f)), parent);
                placed.Add(position);
                break;
            }
        }
    }

    // ---------------------------------------------------------------- helpers

    LineRenderer CreateLine(string objectName, Transform parent, Material material, float width, Color color, int sortingOrder,
                            Vector3[] points, bool loop, Vector2 textureScale)
    {
        var go = new GameObject(objectName);
        go.transform.SetParent(parent, false);

        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.loop = loop;
        line.alignment = LineAlignment.TransformZ; // lie flat in the XY plane
        line.startWidth = width;
        line.endWidth = width;
        line.startColor = color;
        line.endColor = color;
        line.numCornerVertices = 3;
        line.textureMode = LineTextureMode.Tile;
        line.textureScale = textureScale;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.sortingOrder = sortingOrder;
        line.positionCount = points.Length;
        line.SetPositions(points);
        return line;
    }

    void CreateDot(string objectName, Transform parent, Vector2 position, float diameter, Color color, int sortingOrder = SortGizmoDots)
    {
        var go = new GameObject(objectName);
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.transform.localScale = Vector3.one * diameter;

        var sprite = go.AddComponent<SpriteRenderer>();
        sprite.sprite = circleSprite;
        sprite.sharedMaterial = roadMaterial;
        sprite.color = color;
        sprite.sortingOrder = sortingOrder;
    }

    static Transform CreateChild(string objectName, Transform parent)
    {
        var child = new GameObject(objectName).transform;
        child.SetParent(parent, false);
        return child;
    }

    static Vector2 Perpendicular(Vector2 direction) => new Vector2(-direction.y, direction.x);

    static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

    static bool IsNear(List<Vector2> points, Vector2 position, float distance)
    {
        float sqr = distance * distance;
        foreach (Vector2 p in points)
            if ((p - position).sqrMagnitude < sqr) return true;
        return false;
    }

    // ---------------------------------------------------------------- runtime resources

    void EnsureResources()
    {
        if (roadMaterial != null) return;

        Material baseMaterial = lineMaterial;
        if (baseMaterial == null)
        {
            baseMaterial = Own(new Material(Shader.Find("Sprites/Default")));
            Debug.LogWarning($"{name}: no line material assigned, using Sprites/Default.", this);
        }

        roadMaterial = Own(new Material(baseMaterial) { name = "Road (runtime)" });
        curbMaterial = MakeTexturedMaterial(baseMaterial, "Curb (runtime)", MakeTexture(2, 1, curbColor, Color.white));
        // Transparent pixels are black so they also stay invisible with premultiplied-alpha shaders.
        dashMaterial = MakeTexturedMaterial(baseMaterial, "Dash (runtime)", MakeTexture(2, 1, Color.white, Color.clear));
        checkerMaterial = MakeTexturedMaterial(baseMaterial, "Checker (runtime)", MakeTexture(2, 2, Color.white, Color.black, Color.black, Color.white));
        circleSprite = MakeCircleSprite(64);
    }

    Material MakeTexturedMaterial(Material baseMaterial, string materialName, Texture2D texture)
    {
        var material = Own(new Material(baseMaterial) { name = materialName });
        material.mainTexture = texture;
        return material;
    }

    Texture2D MakeTexture(int width, int height, params Color[] pixels)
    {
        var texture = Own(new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Repeat,
        });
        texture.SetPixels(pixels);
        texture.Apply();
        return texture;
    }

    Sprite MakeCircleSprite(int resolution)
    {
        var texture = Own(new Texture2D(resolution, resolution, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        });
        float r = resolution * 0.5f;
        var pixels = new Color[resolution * resolution];
        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                float alpha = Mathf.Clamp01((r - d) / 1.5f); // soft 1.5 px edge
                pixels[y * resolution + x] = new Color(1f, 1f, 1f, alpha);
            }
        }
        texture.SetPixels(pixels);
        texture.Apply();
        return Own(Sprite.Create(texture, new Rect(0, 0, resolution, resolution), new Vector2(0.5f, 0.5f), resolution));
    }

    T Own<T>(T asset) where T : Object
    {
        ownedAssets.Add(asset);
        return asset;
    }

    void OnDestroy()
    {
        foreach (Object asset in ownedAssets)
            if (asset != null) Destroy(asset);
        ownedAssets.Clear();
    }
}
