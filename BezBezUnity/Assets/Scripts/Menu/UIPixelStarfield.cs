using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The Atari-style pixel starfield from Asteroids Destroyer's start menu, for a UI canvas: plain square UI
/// Images in three layers that drift slowly downward, wrap around and sometimes blink. The stars pan a little
/// toward the mouse like a camera following it. Put it on a full-screen RectTransform.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public sealed class UIPixelStarfield : MonoBehaviour
{
    [System.Serializable]
    public class Layer
    {
        [Min(0)] public int count = 60;
        [Range(0f, 1f)] public float brightness = 1f;
        [Tooltip("Drift speed, in screen heights per second.")]
        public float driftSpeed = 0.01f;
        public bool bigStars = true;
    }

    [SerializeField] Layer[] layers =
    {
        new Layer { count = 90, brightness = 0.4f, driftSpeed = 0.004f, bigStars = false },
        new Layer { count = 45, brightness = 0.7f, driftSpeed = 0.01f, bigStars = true },
        new Layer { count = 18, brightness = 1f, driftSpeed = 0.022f, bigStars = true },
    };

    [Tooltip("The screen is this many star pixels tall.")]
    [SerializeField, Min(16f)] float pixelsPerScreenHeight = 160f;
    [SerializeField, Range(0f, 1f)] float twinkleChance = 0.08f;
    [SerializeField] Vector2 twinkleInterval = new Vector2(0.35f, 1.6f);
    [SerializeField] Color starColor = Color.white;
    [SerializeField] int seed = 1977;

    [Header("Follow the pointer")]
    [SerializeField] bool followPointer = true;
    [SerializeField, Range(0f, 0.2f)] float followAmount = 0.03f;
    [SerializeField, Min(0.01f)] float followSmoothing = 0.3f;

    sealed class Star
    {
        public RectTransform rect;
        public Image[] images;
        public Vector2 home;
        public float shade;
        public bool twinkles;
        public bool dim;
        public float nextTwinkle;
        public int layer;
    }

    readonly List<Star> stars = new List<Star>();
    RectTransform area;
    float builtPixel = -1f;
    Vector2 look;
    Vector2 lookVelocity;

    /// <summary>How far something at this depth pans right now, in canvas units (1 = the nearest star layer).</summary>
    public Vector2 PanAt(float depth) => area == null ? Vector2.zero : -look * followAmount * depth * area.rect.height;

    void Awake() => area = (RectTransform)transform;

    void Update()
    {
        float pixel = area.rect.height / pixelsPerScreenHeight;
        if (pixel <= 0f) return;
        if (!Mathf.Approximately(pixel, builtPixel)) Build(pixel);

        float now = Time.unscaledTime;
        UpdateLook();
        float aspect = area.rect.height / Mathf.Max(1f, area.rect.width);
        foreach (Star star in stars)
        {
            float depth = (star.layer + 1f) / layers.Length;
            Vector2 pan = -look * followAmount * depth;
            float x = Mathf.Repeat(star.home.x + pan.x * aspect, 1f);
            float y = Mathf.Repeat(star.home.y - now * layers[star.layer].driftSpeed + pan.y, 1f);
            star.rect.anchorMin = star.rect.anchorMax = new Vector2(x, y);
            if (star.twinkles && now >= star.nextTwinkle)
            {
                star.dim = !star.dim;
                star.nextTwinkle = now + Random.Range(twinkleInterval.x, Mathf.Max(twinkleInterval.x, twinkleInterval.y));
                Paint(star);
            }
        }
    }

    void UpdateLook()
    {
        Vector2 target = Vector2.zero;
        if (followPointer && Screen.width > 0 && Screen.height > 0)
        {
            Vector2 pointer = Input.mousePosition;
            target = new Vector2(pointer.x / Screen.width * 2f - 1f, pointer.y / Screen.height * 2f - 1f);
            target = new Vector2(Mathf.Clamp(target.x, -1f, 1f), Mathf.Clamp(target.y, -1f, 1f));
        }
        look = Vector2.SmoothDamp(look, target, ref lookVelocity, followSmoothing, Mathf.Infinity, Time.unscaledDeltaTime);
    }

    void Build(float pixel)
    {
        builtPixel = pixel;
        foreach (Star star in stars) if (star.rect != null) Destroy(star.rect.gameObject);
        stars.Clear();

        var random = new System.Random(seed);
        float[] shades = { 1f, 0.7f, 0.45f };
        for (int layerIndex = 0; layerIndex < layers.Length; layerIndex++)
        {
            Layer layer = layers[layerIndex];
            for (int i = 0; i < layer.count; i++)
            {
                double shape = random.NextDouble();
                Star star = layer.bigStars && shape < 0.06 ? MakePlus(pixel)
                    : layer.bigStars && shape < 0.22 ? MakeBlock(pixel * 2f)
                    : MakeBlock(pixel);
                star.layer = layerIndex;
                star.home = new Vector2((float)random.NextDouble(), (float)random.NextDouble());
                star.shade = shades[random.Next(shades.Length)];
                star.twinkles = random.NextDouble() < twinkleChance;
                star.nextTwinkle = Time.unscaledTime + (float)random.NextDouble() * twinkleInterval.y;
                Paint(star);
                stars.Add(star);
            }
        }
    }

    Star MakeBlock(float size)
    {
        Image square = MakeSquare(transform, new Vector2(size, size));
        return new Star { rect = square.rectTransform, images = new[] { square } };
    }

    Star MakePlus(float pixel)
    {
        var holder = new GameObject("Star", typeof(RectTransform)).GetComponent<RectTransform>();
        holder.SetParent(transform, false);
        holder.sizeDelta = new Vector2(pixel * 3f, pixel * 3f);
        Image across = MakeSquare(holder, new Vector2(pixel * 3f, pixel));
        Image down = MakeSquare(holder, new Vector2(pixel, pixel * 3f));
        return new Star { rect = holder, images = new[] { across, down } };
    }

    static Image MakeSquare(Transform parent, Vector2 size)
    {
        var square = new GameObject("Star", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        square.rectTransform.SetParent(parent, false);
        square.rectTransform.sizeDelta = size;
        square.raycastTarget = false;
        return square;
    }

    void Paint(Star star)
    {
        float brightness = star.shade * layers[star.layer].brightness * (star.dim ? 0.35f : 1f);
        Color color = new Color(starColor.r * brightness, starColor.g * brightness, starColor.b * brightness, 1f);
        foreach (Image image in star.images) image.color = color;
    }
}
