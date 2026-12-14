using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Keeps menus usable with a gamepad or the keyboard. When nothing usable is selected (the mouse left a button,
/// or the selected button was hidden) the first d-pad / stick / arrow press selects the last used control again,
/// or else the top-left control of the front-most menu, instead of doing nothing.
/// Installs itself when play starts, in every scene.
/// </summary>
public class UISelectionKeeper : MonoBehaviour
{
    GameObject last;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var go = new GameObject(nameof(UISelectionKeeper));
        DontDestroyOnLoad(go);
        go.AddComponent<UISelectionKeeper>();
    }

    void Update()
    {
        EventSystem events = EventSystem.current;
        if (events == null) return;

        GameObject current = events.currentSelectedGameObject;
        if (Usable(current, allowUnnavigable: true))
        {
            last = current;
            return;
        }
        if (!NavigationPressed()) return;

        GameObject target = Usable(last, allowUnnavigable: false) ? last : FindDefault();
        if (target != null) events.SetSelectedGameObject(target);
    }

    static bool Usable(GameObject go, bool allowUnnavigable)
    {
        if (go == null || !go.activeInHierarchy) return false;
        var selectable = go.GetComponent<Selectable>();
        if (selectable == null || !selectable.IsInteractable()) return false;
        return allowUnnavigable || selectable.navigation.mode != Navigation.Mode.None;
    }

    /// <summary>The top-left control of the front-most menu (inside the options page when it is open).</summary>
    static GameObject FindDefault()
    {
        Transform modal = OptionsMenu.Current != null ? OptionsMenu.Current.transform : null;
        Selectable best = null;
        int bestOrder = int.MinValue;
        Vector3 bestPosition = Vector3.zero;

        foreach (Selectable s in Selectable.allSelectablesArray)
        {
            if (!Usable(s.gameObject, allowUnnavigable: false)) continue;
            if (modal != null && !s.transform.IsChildOf(modal)) continue;
            Canvas canvas = s.GetComponentInParent<Canvas>();
            int order = canvas != null ? canvas.rootCanvas.sortingOrder : 0;
            Vector3 position = s.transform.position;

            bool better = best == null || order > bestOrder
                || (order == bestOrder && (position.y > bestPosition.y + 1f
                    || (Mathf.Abs(position.y - bestPosition.y) <= 1f && position.x < bestPosition.x)));
            if (!better) continue;
            best = s;
            bestOrder = order;
            bestPosition = position;
        }
        return best != null ? best.gameObject : null;
    }

    static bool NavigationPressed()
    {
        foreach (Gamepad pad in Gamepad.all)
        {
            if (pad.dpad.up.wasPressedThisFrame || pad.dpad.down.wasPressedThisFrame ||
                pad.dpad.left.wasPressedThisFrame || pad.dpad.right.wasPressedThisFrame ||
                pad.leftStick.up.wasPressedThisFrame || pad.leftStick.down.wasPressedThisFrame ||
                pad.leftStick.left.wasPressedThisFrame || pad.leftStick.right.wasPressedThisFrame ||
                pad.buttonSouth.wasPressedThisFrame)
                return true;
        }

        Keyboard kb = Keyboard.current;
        if (kb == null) return false;
        return kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame ||
               kb.leftArrowKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame ||
               kb.wKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame ||
               kb.tabKey.wasPressedThisFrame;
    }
}
