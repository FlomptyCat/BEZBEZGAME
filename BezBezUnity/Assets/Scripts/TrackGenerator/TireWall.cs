using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A ring of white tires around the whole track, a set distance (the grass) out from the edges of the roads.
/// It follows the outline of all the roads together: around the outside of the track, and around any infield
/// big enough to have grass far from every road. It never crosses a road, so crossings and intersections stay
/// open. Cars bounce off it (TireWallBumper) and the tires they hit wobble.
///
/// How: a distance field holds, for points around the track, the distance to the nearest piece of road
/// centerline. The wall is the line where that distance equals <see cref="Distance"/> (found with marching
/// squares), and a car is too far out where the distance is bigger than that minus the tire and the car.
/// </summary>
public class TireWall : MonoBehaviour
{
    /// <summary>Distance from the road centerlines to the middle of the tires.</summary>
    public float Distance { get; private set; }
    public float TireRadius { get; private set; }
    public DistanceField Field { get; private set; }
    public int TireCount => tires.Count;

    [Tooltip("How far a hit tire is pushed out, per unit of impact speed.")]
    public float wobblePush = 0.035f;
    public float wobbleFrequency = 28f;
    public float wobbleDamping = 7f;

    class Tire
    {
        public Transform transform;
        public Vector2 home, outward;
        public float amount, startTime = -10f;
    }

    readonly List<Tire> tires = new List<Tire>();
    readonly List<Tire> wobbling = new List<Tire>();
    static Sprite tireSprite;

    // ---------------------------------------------------------------- building

    /// <summary>Builds the tire wall for a closed road <paramref name="centerline"/>.</summary>
    public static TireWall Build(Transform parent, IReadOnlyList<Vector2> centerline, float distance, float tireDiameter,
                                 Material material, int sortingOrder)
    {
        var go = new GameObject("Tire Wall");
        go.transform.SetParent(parent, false);
        var wall = go.AddComponent<TireWall>();
        wall.Distance = distance;
        wall.TireRadius = tireDiameter * 0.5f;
        // Exact a little past the wall, so a fast car that pokes through still gets pushed back.
        wall.Field = new DistanceField(centerline, distance + 1.2f, 0.2f);

        float spacing = tireDiameter * 0.9f; // slightly overlapping, like a real tire wall
        int number = 0;
        foreach (List<Vector2> loop in wall.Field.Contours(distance))
        {
            Smooth(loop, 2);
            foreach (Vector2 position in Resample(loop, spacing))
                wall.AddTire(position, tireDiameter, material, sortingOrder, number++);
        }
        return wall;
    }

    void AddTire(Vector2 position, float diameter, Material material, int sortingOrder, int number)
    {
        var go = new GameObject("Tire");
        go.transform.SetParent(transform, false);
        go.transform.position = position;
        // A little variety so it doesn't look stamped.
        go.transform.rotation = Quaternion.Euler(0f, 0f, (number * 137.5f) % 360f);
        go.transform.localScale = Vector3.one * diameter;

        var sprite = go.AddComponent<SpriteRenderer>();
        sprite.sprite = TireSprite;
        if (material != null) sprite.sharedMaterial = material;
        sprite.sortingOrder = sortingOrder;
        float shade = number % 3 == 0 ? 0.9f : 1f;
        sprite.color = new Color(shade, shade, shade, 1f);

        tires.Add(new Tire { transform = go.transform, home = position, outward = Field.Gradient(position) });
    }

    /// <summary>Evens out the marching squares stair steps.</summary>
    static void Smooth(List<Vector2> loop, int passes)
    {
        int n = loop.Count;
        if (n < 4) return;
        var copy = new Vector2[n];
        for (int pass = 0; pass < passes; pass++)
        {
            loop.CopyTo(copy);
            for (int i = 0; i < n; i++)
                loop[i] = (copy[(i - 1 + n) % n] + copy[i] * 2f + copy[(i + 1) % n]) * 0.25f;
        }
    }

    /// <summary>Points evenly spaced around a closed loop (a single point in the middle of a tiny loop).</summary>
    static IEnumerable<Vector2> Resample(List<Vector2> loop, float spacing)
    {
        int n = loop.Count;
        float length = 0f;
        Vector2 centroid = Vector2.zero;
        for (int i = 0; i < n; i++)
        {
            length += Vector2.Distance(loop[i], loop[(i + 1) % n]);
            centroid += loop[i];
        }
        int count = Mathf.RoundToInt(length / spacing);
        if (count < 3)
        {
            if (n > 0) yield return centroid / n;
            yield break;
        }

        float step = length / count, next = 0f, walked = 0f;
        int placed = 0;
        for (int i = 0; i < n && placed < count; i++)
        {
            Vector2 a = loop[i], b = loop[(i + 1) % n];
            float segment = Vector2.Distance(a, b);
            while (placed < count && next <= walked + segment)
            {
                yield return Vector2.Lerp(a, b, segment > 1e-6f ? (next - walked) / segment : 0f);
                placed++;
                next += step;
            }
            walked += segment;
        }
    }

    /// <summary>A white tire seen from above, in chunky pixels: white rubber, a grey rim and a dark hole.</summary>
    static Sprite TireSprite
    {
        get
        {
            if (tireSprite != null) return tireSprite;
            const int size = 14;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = "Tire (runtime)",
            };
            float r = size * 0.5f;
            var light = new Vector2(-1f, 1f).normalized;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 offset = new Vector2(x + 0.5f - r, y + 0.5f - r);
                    float d = offset.magnitude;
                    float lit = Vector2.Dot(offset / Mathf.Max(d, 0.01f), light); // -1 (shadow side) .. 1 (lit)
                    Color c;
                    if (d > r) c = Color.clear;
                    else if (d > r - 1.2f) c = Grey(lit > 0.2f ? 0.95f : 0.62f);  // outer edge, shaded away from the light
                    else if (d > r * 0.52f) c = Grey(lit > 0.5f ? 1f : 0.9f);    // white rubber
                    else if (d > r * 0.32f) c = Grey(lit < -0.2f ? 0.72f : 0.5f); // rim, lit on the far side
                    else c = Grey(0.16f);                                          // the hole
                    pixels[y * size + x] = c;
                }
            }
            texture.SetPixels(pixels);
            texture.Apply();
            tireSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            tireSprite.name = "Tire (runtime)";
            return tireSprite;
        }
    }

    static Color Grey(float v) => new Color(v, v, v, 1f);

    // ---------------------------------------------------------------- bouncing

    /// <summary>A car hit the wall at <paramref name="point"/> with <paramref name="speed"/> into it: nearby tires wobble.</summary>
    public void Hit(Vector2 point, float speed)
    {
        const float reach = 0.9f;
        float now = Time.time;
        foreach (Tire tire in tires)
        {
            float distance = Vector2.Distance(tire.home, point);
            if (distance > reach) continue;
            float amount = wobblePush * speed * (1f - distance / reach);
            if (now - tire.startTime < 0.5f && amount < tire.amount * 0.7f) continue; // still wobbling harder
            tire.amount = amount;
            tire.startTime = now;
            if (!wobbling.Contains(tire)) wobbling.Add(tire);
        }
    }

    void Update()
    {
        float now = Time.time;
        for (int i = wobbling.Count - 1; i >= 0; i--)
        {
            Tire tire = wobbling[i];
            float t = now - tire.startTime;
            float envelope = Mathf.Exp(-t * wobbleDamping);
            if (envelope < 0.02f || tire.transform == null)
            {
                if (tire.transform != null)
                {
                    tire.transform.position = tire.home;
                    tire.transform.localScale = Vector3.one * (TireRadius * 2f);
                }
                wobbling.RemoveAt(i);
                continue;
            }
            // Pushed out by the car, then springs back and overshoots a few times.
            float push = tire.amount * envelope * Mathf.Cos(t * wobbleFrequency);
            tire.transform.position = tire.home + tire.outward * push;
            float squash = 1f + Mathf.Clamp(push * 2f, -0.25f, 0.25f);
            tire.transform.localScale = Vector3.one * (TireRadius * 2f * squash);
        }
    }

    // ---------------------------------------------------------------- distance field

    /// <summary>
    /// Distance to the nearest point of a closed polyline, on a grid around it. Exact up to
    /// <c>reach</c> from the line; farther cells only hold a value bigger than that.
    /// </summary>
    public sealed class DistanceField
    {
        readonly float[] values;
        readonly int nx, ny;
        readonly Vector2 origin;
        readonly float cell, far;

        public DistanceField(IReadOnlyList<Vector2> line, float reach, float cellSize)
        {
            cell = cellSize;
            far = reach + 1f;
            Vector2 min = line[0], max = line[0];
            foreach (Vector2 p in line)
            {
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            float margin = reach + cell * 3f;
            origin = min - Vector2.one * margin;
            nx = Mathf.CeilToInt((max.x - min.x + margin * 2f) / cell) + 1;
            ny = Mathf.CeilToInt((max.y - min.y + margin * 2f) / cell) + 1;
            values = new float[nx * ny];
            for (int i = 0; i < values.Length; i++) values[i] = far;

            // Stamp every segment onto the cells within reach of it.
            int n = line.Count;
            for (int s = 0; s < n; s++)
            {
                Vector2 a = line[s], b = line[(s + 1) % n];
                Vector2 ab = b - a;
                float abLength = Mathf.Max(ab.sqrMagnitude, 1e-8f);
                int x0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.x, b.x) - reach - origin.x) / cell));
                int x1 = Mathf.Min(nx - 1, Mathf.CeilToInt((Mathf.Max(a.x, b.x) + reach - origin.x) / cell));
                int y0 = Mathf.Max(0, Mathf.FloorToInt((Mathf.Min(a.y, b.y) - reach - origin.y) / cell));
                int y1 = Mathf.Min(ny - 1, Mathf.CeilToInt((Mathf.Max(a.y, b.y) + reach - origin.y) / cell));
                for (int y = y0; y <= y1; y++)
                {
                    float py = origin.y + y * cell;
                    int row = y * nx;
                    for (int x = x0; x <= x1; x++)
                    {
                        var p = new Vector2(origin.x + x * cell, py);
                        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / abLength);
                        float d = (p - (a + ab * t)).magnitude;
                        if (d < values[row + x]) values[row + x] = d;
                    }
                }
            }
        }

        float At(int x, int y) => x < 0 || y < 0 || x >= nx || y >= ny ? far : values[y * nx + x];

        /// <summary>Distance to the nearest road centerline (bilinear between grid points).</summary>
        public float Sample(Vector2 p)
        {
            float fx = (p.x - origin.x) / cell, fy = (p.y - origin.y) / cell;
            int x = Mathf.FloorToInt(fx), y = Mathf.FloorToInt(fy);
            float tx = fx - x, ty = fy - y;
            float bottom = Mathf.Lerp(At(x, y), At(x + 1, y), tx);
            float top = Mathf.Lerp(At(x, y + 1), At(x + 1, y + 1), tx);
            return Mathf.Lerp(bottom, top, ty);
        }

        /// <summary>Direction away from the nearest road (zero where the field is flat).</summary>
        public Vector2 Gradient(Vector2 p)
        {
            var g = new Vector2(Sample(p + new Vector2(cell, 0f)) - Sample(p - new Vector2(cell, 0f)),
                                Sample(p + new Vector2(0f, cell)) - Sample(p - new Vector2(0f, cell)));
            return g.sqrMagnitude > 1e-10f ? g.normalized : Vector2.zero;
        }

        /// <summary>The closed lines where the distance equals <paramref name="level"/> (marching squares).</summary>
        public List<List<Vector2>> Contours(float level)
        {
            // Each crossing point lies on a grid edge; link it to the two crossing points it connects to.
            var links = new Dictionary<int, (int a, int b)>();
            void Link(int p, int q)
            {
                Add(p, q);
                Add(q, p);
            }
            void Add(int from, int to)
            {
                if (links.TryGetValue(from, out var pair)) links[from] = (pair.a, to);
                else links[from] = (to, -1);
            }
            int H(int x, int y) => (y * nx + x) * 2;     // edge from (x, y) to (x + 1, y)
            int V(int x, int y) => (y * nx + x) * 2 + 1; // edge from (x, y) to (x, y + 1)

            for (int y = 0; y < ny - 1; y++)
            {
                for (int x = 0; x < nx - 1; x++)
                {
                    bool c0 = At(x, y) < level, c1 = At(x + 1, y) < level;
                    bool c2 = At(x + 1, y + 1) < level, c3 = At(x, y + 1) < level;
                    int bottom = H(x, y), right = V(x + 1, y), top = H(x, y + 1), left = V(x, y);
                    var cut = new List<int>(4);
                    if (c0 != c1) cut.Add(bottom);
                    if (c1 != c2) cut.Add(right);
                    if (c3 != c2) cut.Add(top);
                    if (c0 != c3) cut.Add(left);
                    if (cut.Count == 2) Link(cut[0], cut[1]);
                    else if (cut.Count == 4)
                    {
                        // Saddle: the middle decides which opposite corners are joined.
                        float center = (At(x, y) + At(x + 1, y) + At(x + 1, y + 1) + At(x, y + 1)) * 0.25f;
                        if ((center < level) == c0)
                        {
                            Link(bottom, right);
                            Link(top, left);
                        }
                        else
                        {
                            Link(bottom, left);
                            Link(right, top);
                        }
                    }
                }
            }

            var loops = new List<List<Vector2>>();
            var done = new HashSet<int>();
            foreach (int start in links.Keys)
            {
                if (done.Contains(start)) continue;
                var loop = new List<Vector2>();
                int previous = -1, current = start;
                while (current >= 0 && done.Add(current))
                {
                    loop.Add(EdgePoint(current, level));
                    var pair = links[current];
                    int next = pair.a != previous ? pair.a : pair.b;
                    previous = current;
                    current = next;
                }
                if (loop.Count >= 2) loops.Add(loop);
            }
            return loops;
        }

        Vector2 EdgePoint(int id, float level)
        {
            int index = id >> 1;
            int x = index % nx, y = index / nx;
            bool vertical = (id & 1) == 1;
            int x2 = vertical ? x : x + 1, y2 = vertical ? y + 1 : y;
            float a = At(x, y), b = At(x2, y2);
            float t = Mathf.Abs(b - a) > 1e-6f ? Mathf.Clamp01((level - a) / (b - a)) : 0.5f;
            return origin + new Vector2(Mathf.Lerp(x, x2, t), Mathf.Lerp(y, y2, t)) * cell;
        }
    }
}
