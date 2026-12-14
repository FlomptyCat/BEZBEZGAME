using UnityEngine;

/// <summary>
/// Moves background art with a UIPixelStarfield's pointer panning (like Asteroids Destroyer's menu ships),
/// plus an optional gentle bob, so it feels like part of the scene. Menus and buttons should not use this.
/// </summary>
[RequireComponent(typeof(RectTransform))]
[DefaultExecutionOrder(100)] // after the starfield has eased toward the pointer this frame
public class UIParallaxFollow : MonoBehaviour
{
    public UIPixelStarfield starfield;
    [Tooltip("1 pans exactly like the nearest star layer; higher values feel closer to the viewer.")]
    [Min(0f)] public float depth = 1.4f;
    [Tooltip("Up/down bob in canvas units.")]
    public float bobAmount = 3f;
    public float bobSpeed = 1.5f;

    RectTransform rect;
    Vector2 home;
    float phase;

    void Awake()
    {
        rect = (RectTransform)transform;
        home = rect.anchoredPosition;
        phase = Random.value * 10f;
        if (starfield == null) starfield = FindAnyObjectByType<UIPixelStarfield>();
    }

    void LateUpdate()
    {
        Vector2 pan = starfield != null ? starfield.PanAt(depth) : Vector2.zero;
        // Bob in whole units so the pixel art never sits between pixels.
        float bob = Mathf.Round(Mathf.Sin(Time.unscaledTime * bobSpeed + phase) * bobAmount);
        rect.anchoredPosition = home + pan + new Vector2(0f, bob);
    }
}
