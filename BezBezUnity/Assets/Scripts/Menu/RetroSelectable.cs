using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Shows which slider or text box is selected (with a gamepad, the keyboard or the mouse): its frame lights up
/// and the slider handle turns gold. Hovering selects it, so mouse and controller agree on what is active.
/// </summary>
public class RetroSelectable : MonoBehaviour, IPointerEnterHandler, ISelectHandler, IDeselectHandler
{
    [SerializeField] Graphic frame;
    [SerializeField] Graphic handle;
    [SerializeField] Color frameColor = new Color(0.55f, 0.6f, 0.68f, 1f);
    [SerializeField] Color selectedFrameColor = Color.white;
    [SerializeField] Color handleColor = Color.white;
    [SerializeField] Color selectedHandleColor = new Color(1f, 0.82f, 0.25f, 1f);

    bool selected;

    public void Setup(Graphic frameGraphic, Graphic handleGraphic, Color selectedFrame)
    {
        frame = frameGraphic;
        handle = handleGraphic;
        if (frame != null) frameColor = frame.color;
        if (handle != null) handleColor = handle.color;
        selectedFrameColor = selectedFrame;
        Apply();
    }

    void OnEnable()
    {
        selected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
        Apply();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != gameObject)
            EventSystem.current.SetSelectedGameObject(gameObject);
    }

    public void OnSelect(BaseEventData eventData)
    {
        if (!selected) RetroUI.PlayHover();
        selected = true;
        Apply();
    }

    public void OnDeselect(BaseEventData eventData)
    {
        selected = false;
        Apply();
    }

    void Apply()
    {
        if (frame != null) frame.color = selected ? selectedFrameColor : frameColor;
        if (handle != null) handle.color = selected ? selectedHandleColor : handleColor;
    }
}
