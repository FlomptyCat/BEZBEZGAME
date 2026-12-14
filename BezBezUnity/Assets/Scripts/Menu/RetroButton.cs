using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Neon-sign button, after Asteroids Destroyer's NeonButtonLight: dim until the pointer is over it (or it is
/// selected with the keyboard), then its frame, glow and label light up and it plays the hover blip.
/// Hovering also selects it, so mouse and keyboard always agree on which button is active.
/// </summary>
[RequireComponent(typeof(Button))]
public class RetroButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    [SerializeField] Color color = Color.white;
    [SerializeField] Graphic frame;
    [SerializeField] Outline[] glows;
    [SerializeField] Graphic innerGlow;
    [SerializeField] Text label;
    [Tooltip("How lit the button is when not active (0 = off, 1 = fully lit).")]
    [SerializeField, Range(0f, 1f)] float dimmed = 0.3f;
    [SerializeField, Min(0.1f)] float switchSpeed = 8f;

    static readonly float[] GlowOpacity = { 0.45f, 0.15f };

    Button button;
    bool active;
    float lit;

    public void Setup(Color tint, Graphic frameGraphic, Outline[] glowOutlines, Graphic inner, Text text)
    {
        color = tint;
        frame = frameGraphic;
        glows = glowOutlines;
        innerGlow = inner;
        label = text;
        lit = dimmed;
        Apply();
    }

    public void SetText(string text)
    {
        if (label != null) label.text = text;
    }

    void Awake()
    {
        button = GetComponent<Button>();
        // Added when the game runs (not saved), so baked and code-built buttons both click.
        if (Application.isPlaying) button.onClick.AddListener(() => GameAudio.Play(Sfx.UiSelect, 0.7f));
    }

    void OnEnable()
    {
        active = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
        lit = active ? 1f : dimmed;
        Apply();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(gameObject);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject)
            EventSystem.current.SetSelectedGameObject(null);
    }

    public void OnSelect(BaseEventData eventData)
    {
        if (!active) RetroUI.PlayHover();
        active = true;
    }

    public void OnDeselect(BaseEventData eventData) => active = false;

    void Update()
    {
        bool on = active && (button == null || button.IsInteractable());
        float target = on ? 1f : dimmed;
        if (Mathf.Approximately(lit, target)) return;
        lit = Mathf.MoveTowards(lit, target, Time.unscaledDeltaTime * switchSpeed);
        Apply();
    }

    void Apply()
    {
        if (frame != null) frame.color = WithAlpha(color, Mathf.Lerp(0.35f, 1f, lit));
        if (glows != null)
            for (int i = 0; i < glows.Length; i++)
                if (glows[i] != null) glows[i].effectColor = WithAlpha(color, GlowOpacity[Mathf.Min(i, GlowOpacity.Length - 1)] * lit);
        if (innerGlow != null) innerGlow.color = WithAlpha(color, 0.18f * lit);
        if (label != null) label.color = WithAlpha(color, Mathf.Lerp(0.4f, 1f, lit));
    }

    static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);
}
