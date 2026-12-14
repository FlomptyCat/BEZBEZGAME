using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Builds the retro, pixelated Canvas UI from code: the Jersey 10 pixel font, black panels with crisp pixel
/// frames, and neon buttons in the style of Asteroids Destroyer.
/// The canvas uses a 360-unit-high reference resolution, so one UI unit is a few screen pixels and every
/// frame, border and letter stays chunky.
/// </summary>
public static class RetroUI
{
    public const float ReferenceHeight = 360f;

    public static readonly Color Black = new Color(0f, 0f, 0f, 1f);
    public static readonly Color PanelColor = new Color(0f, 0f, 0f, 0.82f);
    public static readonly Color White = new Color(0.94f, 0.96f, 1f, 1f);
    public static readonly Color Dim = new Color(0.55f, 0.6f, 0.68f, 1f);
    public static readonly Color Accent = new Color(1f, 0.82f, 0.25f, 1f);
    public static readonly Color PlayerOneColor = new Color(1f, 0.3f, 0.25f, 1f);
    public static readonly Color PlayerTwoColor = new Color(0.3f, 0.62f, 1f, 1f);

    public static Color PlayerColor(int playerNumber) => playerNumber == 2 ? PlayerTwoColor : PlayerOneColor;

    static Font font;
    static Sprite frameSprite, arrowSprite;

    // ---------------------------------------------------------------- resources

    /// <summary>The Jersey 10 pixel font (Resources/BezBez), with point filtering so it stays crisp.</summary>
    public static Font Font
    {
        get
        {
            if (font != null) return font;
            font = Resources.Load<Font>("BezBez/Jersey10-Regular");
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            UnityEngine.Font.textureRebuilt += OnFontTextureRebuilt;
            OnFontTextureRebuilt(font);
            return font;
        }
    }

    static void OnFontTextureRebuilt(Font rebuilt)
    {
        if (rebuilt == font && font != null && font.material != null && font.material.mainTexture != null)
            font.material.mainTexture.filterMode = FilterMode.Point;
    }

    /// <summary>
    /// A 3x3 pixel frame (1 px border, clear middle) used as a 9-sliced Image. It is an asset
    /// (Resources/BezBez/UI/Frame) so menus baked into a scene keep it; made in code if the asset is missing.
    /// </summary>
    static Sprite FrameSprite
    {
        get
        {
            if (frameSprite != null) return frameSprite;
            frameSprite = Resources.Load<Sprite>("BezBez/UI/Frame");
            if (frameSprite != null) return frameSprite;
            var texture = new Texture2D(3, 3, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[9];
            for (int i = 0; i < 9; i++) pixels[i] = i == 4 ? Color.clear : Color.white;
            texture.SetPixels(pixels);
            texture.Apply();
            frameSprite = Sprite.Create(texture, new Rect(0, 0, 3, 3), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(1, 1, 1, 1));
            return frameSprite;
        }
    }

    /// <summary>A small pixel arrow pointing up (9 x 9 px), for the "this way" hint.</summary>
    public static Sprite ArrowSprite
    {
        get
        {
            if (arrowSprite != null) return arrowSprite;
            string[] rows =
            {
                "....#....",
                "...###...",
                "..#####..",
                ".#######.",
                "#########",
                "...###...",
                "...###...",
                "...###...",
                "...###...",
            };
            var texture = new Texture2D(9, 9, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 9; y++)
                for (int x = 0; x < 9; x++)
                    texture.SetPixel(x, 8 - y, rows[y][x] == '#' ? Color.white : Color.clear);
            texture.Apply();
            arrowSprite = Sprite.Create(texture, new Rect(0, 0, 9, 9), new Vector2(0.5f, 0.5f), 100f);
            return arrowSprite;
        }
    }

    /// <summary>Set while selecting something from code, so it doesn't blip.</summary>
    public static bool MuteHover;

    /// <summary>The menu blip when something is hovered or selected.</summary>
    public static void PlayHover()
    {
        if (MuteHover) return;
        GameAudio.Play(Sfx.UiMove, 0.6f);
    }

    // ---------------------------------------------------------------- baked UI
    //
    // Every screen builds its UI with these helpers. "BezBez > Bake All UI" runs that build code in the editor
    // and saves the result into the scene. When the scene plays, the same code runs inside ReuseBaked(): each
    // helper first looks for the baked object (same name, same order under the same parent) and reuses it,
    // keeping its look and layout from the scene, and only the behaviour (clicks, sliders, live text) is
    // hooked up again. Anything missing from the scene is simply built, so un-baked scenes still work.

    /// <summary>True while the editor bakes UI into a scene (canvases get a BakedUI marker).</summary>
    public static bool Baking;

    static int reuseDepth;
    static readonly System.Collections.Generic.Dictionary<Transform, int> cursors = new System.Collections.Generic.Dictionary<Transform, int>();
    static readonly System.Collections.Generic.HashSet<GameObject> reused = new System.Collections.Generic.HashSet<GameObject>();

    public readonly struct ReuseScope : IDisposable
    {
        public void Dispose()
        {
            if (--reuseDepth > 0) return;
            reuseDepth = 0;
            cursors.Clear();
            reused.Clear();
        }
    }

    /// <summary>Inside this scope the helpers reuse baked objects instead of making new ones.</summary>
    public static ReuseScope ReuseBaked()
    {
        reuseDepth++;
        return new ReuseScope();
    }

    /// <summary>True when the object came from the scene (baked): its look and layout are left as they are.</summary>
    public static bool IsReused(Component component) => component != null && reused.Contains(component.gameObject);

    /// <summary>True when the object was just made, so the code should lay it out.</summary>
    public static bool Fresh(Component component) => !IsReused(component);

    public static T GetOrAdd<T>(GameObject go) where T : Component
    {
        T component = go.GetComponent<T>();
        return component != null ? component : go.AddComponent<T>();
    }

    /// <summary>Removes all children now (also in the editor), e.g. before rebuilding a list.</summary>
    public static void ClearChildren(Transform parent)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            Transform child = parent.GetChild(i);
            child.gameObject.SetActive(false);
            child.SetParent(null, false);
            if (Application.isPlaying) UnityEngine.Object.Destroy(child.gameObject);
            else UnityEngine.Object.DestroyImmediate(child.gameObject);
        }
        cursors.Remove(parent);
    }

    static Canvas FindBakedCanvas(string name)
    {
        foreach (GameObject root in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            if (root.name == name && root.TryGetComponent(out Canvas canvas))
                return canvas;
        return null;
    }

    // ---------------------------------------------------------------- canvas

    public static Canvas CreateCanvas(string name, int sortingOrder)
    {
        if (reuseDepth > 0)
        {
            Canvas baked = FindBakedCanvas(name);
            if (baked != null)
            {
                reused.Add(baked.gameObject);
                return baked;
            }
        }

        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.layer = 5; // UI
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        canvas.pixelPerfect = true;

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(640f, ReferenceHeight);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f; // always 360 units tall, so layouts fit any aspect ratio
        if (Baking) go.AddComponent<BakedUI>();
        return canvas;
    }

    public static void EnsureEventSystem()
    {
        if (UnityEngine.Object.FindAnyObjectByType<EventSystem>(FindObjectsInactive.Include) != null) return;
        // The Input System module (with its default actions) lets gamepads, keyboard and mouse all drive the menus.
        new GameObject("EventSystem", typeof(EventSystem), typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
    }

    // ---------------------------------------------------------------- layout helpers

    public static RectTransform Rect(string name, Transform parent)
    {
        if (reuseDepth > 0 && parent != null)
        {
            cursors.TryGetValue(parent, out int start);
            for (int i = start; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name != name || !(child is RectTransform found)) continue;
                cursors[parent] = i + 1;
                reused.Add(child.gameObject);
                return found;
            }
            if (reused.Contains(parent.gameObject))
                Debug.LogWarning($"[BezBez] UI '{name}' under '{parent.name}' is not baked into the scene: use 'BezBez > Bake All UI'.");
        }

        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        if (reuseDepth > 0 && parent != null) cursors[parent] = parent.childCount;
        return rect;
    }

    /// <summary>Anchors the rect to a point of its parent (anchor = pivot) with a size and offset.</summary>
    public static RectTransform Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        if (IsReused(rect)) return rect;
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    /// <summary>Stretches the rect over its parent, inset by the given margins.</summary>
    public static RectTransform Stretch(RectTransform rect, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
    {
        if (IsReused(rect)) return rect;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
        return rect;
    }

    public static LayoutElement Size(Component component, float preferredHeight = -1f, float preferredWidth = -1f, float flexibleWidth = -1f)
    {
        var element = component.GetComponent<LayoutElement>();
        if (element != null && IsReused(component)) return element;
        if (element == null) element = component.gameObject.AddComponent<LayoutElement>();
        element.preferredHeight = preferredHeight;
        element.minHeight = preferredHeight;
        element.preferredWidth = preferredWidth;
        element.flexibleWidth = flexibleWidth;
        return element;
    }

    public static VerticalLayoutGroup Column(RectTransform rect, float spacing, int padding)
    {
        var layout = rect.GetComponent<VerticalLayoutGroup>();
        if (layout != null && IsReused(rect)) return layout;
        if (layout == null) layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = spacing;
        layout.padding = new RectOffset(padding, padding, padding, padding);
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        return layout;
    }

    public static HorizontalLayoutGroup Row(Transform parent, float height, float spacing)
    {
        var rect = Rect("Row", parent);
        var layout = rect.GetComponent<HorizontalLayoutGroup>();
        if (layout != null && IsReused(rect)) return layout;
        if (layout == null) layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = spacing;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;
        layout.childAlignment = TextAnchor.MiddleLeft;
        Size(rect, height);
        return layout;
    }

    // ---------------------------------------------------------------- graphics

    public static Image Solid(Transform parent, Color color, string name = "Solid")
    {
        var rect = Rect(name, parent);
        var image = rect.GetComponent<Image>();
        if (image != null && IsReused(rect)) return image;
        if (image == null) image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>A crisp pixel frame of the given thickness (in UI units).</summary>
    public static Image Frame(Transform parent, Color color, float thickness = 1f, string name = "Frame")
    {
        var rect = Rect(name, parent);
        var image = rect.GetComponent<Image>();
        if (image != null && IsReused(rect)) return image;
        if (image == null) image = rect.gameObject.AddComponent<Image>();
        image.sprite = FrameSprite;
        image.type = Image.Type.Sliced;
        image.fillCenter = false;
        image.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.01f, thickness);
        image.color = color;
        image.raycastTarget = false;
        Stretch(image.rectTransform);
        return image;
    }

    /// <summary>A black panel with a pixel frame around it.</summary>
    public static RectTransform Panel(Transform parent, string name, Color frameColor, float alpha = 0.82f)
    {
        var background = Solid(parent, new Color(0f, 0f, 0f, alpha), name);
        if (IsReused(background)) return background.rectTransform;
        background.raycastTarget = true; // block clicks to whatever is behind
        Frame(background.transform, frameColor);
        return background.rectTransform;
    }

    /// <summary>Text in the pixel font. Sizes look best in multiples of 10.</summary>
    public static Text Label(Transform parent, string text, int size, Color color, TextAnchor alignment = TextAnchor.MiddleLeft, string name = "Label")
    {
        var rect = Rect(name, parent);
        var label = rect.GetComponent<Text>();
        if (label != null && IsReused(rect))
        {
            _ = Font; // point filtering for the pixel font
            label.text = text;
            return label;
        }
        if (label == null) label = rect.gameObject.AddComponent<Text>();
        label.font = Font;
        label.text = text;
        label.fontSize = size;
        label.color = color;
        label.alignment = alignment;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.supportRichText = true;
        label.raycastTarget = false;
        return label;
    }

    /// <summary>A soft glow / drop outline around text so it reads over the game.</summary>
    public static void Glow(Graphic graphic, Color color, float distance = 1f)
    {
        if (IsReused(graphic)) return; // baked with its outlines
        var outline = graphic.gameObject.AddComponent<Outline>();
        outline.effectColor = color;
        outline.effectDistance = new Vector2(distance, -distance);
    }

    /// <summary>
    /// A neon button: black fill, pixel frame and text in <paramref name="color"/>. It glows when hovered or
    /// selected with the keyboard, and blips like the Asteroids Destroyer menu (the click sound comes from
    /// RetroButton, so it also works on buttons baked into a scene). <paramref name="onClick"/> may be null
    /// when the click is wired up in the scene instead. A button whose text changes needs a fixed
    /// <paramref name="name"/>, so the baked one is found again.
    /// </summary>
    public static Button Button(Transform parent, string text, Action onClick, int fontSize = 20, Color? color = null, string name = null)
    {
        Color tint = color ?? White;
        var fill = Solid(parent, Black, name ?? text + " Button");
        Button button;
        if (IsReused(fill) && fill.TryGetComponent(out button))
        {
            if (onClick != null) button.onClick.AddListener(() => onClick());
            if (fill.TryGetComponent(out RetroButton baked)) baked.SetText(text);
            return button;
        }
        fill.raycastTarget = true;

        button = fill.gameObject.AddComponent<Button>();
        button.transition = Selectable.Transition.None;
        if (onClick != null) button.onClick.AddListener(() => onClick());

        var frame = Frame(fill.transform, tint);
        var innerGlow = Solid(fill.transform, new Color(tint.r, tint.g, tint.b, 0f), "Inner Glow");
        Stretch(innerGlow.rectTransform, 2, 2, 2, 2);
        var glowNear = frame.gameObject.AddComponent<Outline>();
        glowNear.effectDistance = new Vector2(1f, -1f);
        var glowFar = frame.gameObject.AddComponent<Outline>();
        glowFar.effectDistance = new Vector2(2f, -2f);

        var label = Label(fill.transform, text, fontSize, tint, TextAnchor.MiddleCenter);
        Stretch(label.rectTransform);

        var neon = fill.gameObject.AddComponent<RetroButton>();
        neon.Setup(tint, frame, new[] { glowNear, glowFar }, innerGlow, label);
        return button;
    }

    /// <summary>A pixel slider: framed track, colored fill and a white block handle. Its frame lights up when selected.</summary>
    public static Slider Slider(Transform parent, float min, float max, bool wholeNumbers, Color fillColor)
    {
        var root = Rect("Slider", parent);
        Slider slider;
        if (IsReused(root) && root.TryGetComponent(out slider)) return slider;

        slider = root.gameObject.AddComponent<Slider>();
        slider.transition = Selectable.Transition.None;

        var track = Solid(root, new Color(0f, 0f, 0f, 1f), "Track");
        track.raycastTarget = true;
        Stretch(track.rectTransform, 0, 4, 0, 4);
        var frame = Frame(track.transform, RetroUI.Dim);

        var fillArea = Rect("Fill Area", root);
        Stretch(fillArea, 1, 5, 1, 5);
        var fill = Solid(fillArea, fillColor, "Fill");
        fill.rectTransform.sizeDelta = Vector2.zero;

        var handleArea = Rect("Handle Slide Area", root);
        Stretch(handleArea, 2, 0, 2, 0);
        var handle = Solid(handleArea, White, "Handle");
        handle.raycastTarget = true;
        handle.rectTransform.sizeDelta = new Vector2(4f, 0f);

        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
        slider.minValue = min;
        slider.maxValue = max;
        slider.wholeNumbers = wholeNumbers;

        // Lights up when selected; hovering selects it, so the controller and mouse agree on what is active.
        GetOrAdd<RetroSelectable>(root.gameObject).Setup(frame, handle, White);
        return slider;
    }

    /// <summary>A framed text box in the pixel font (used for typing a track seed).</summary>
    public static InputField InputField(Transform parent, string placeholder, int fontSize, Color color, InputField.ContentType contentType, int characterLimit)
    {
        var fill = Solid(parent, Black, "Input Field");
        InputField field;
        if (IsReused(fill) && fill.TryGetComponent(out field)) return field;
        fill.raycastTarget = true;
        var frame = Frame(fill.transform, color);

        var placeholderText = Label(fill.transform, placeholder, fontSize, Dim, TextAnchor.MiddleCenter, "Placeholder");
        Stretch(placeholderText.rectTransform, 4, 0, 4, 0);

        var text = Label(fill.transform, "", fontSize, color, TextAnchor.MiddleCenter, "Text");
        text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        Stretch(text.rectTransform, 4, 0, 4, 0);

        field = fill.gameObject.AddComponent<InputField>();
        field.transition = Selectable.Transition.None;
        field.targetGraphic = fill;
        field.textComponent = text;
        field.placeholder = placeholderText;
        field.contentType = contentType;
        field.characterLimit = characterLimit;
        field.caretColor = color;
        field.customCaretColor = true;
        field.caretWidth = 2;
        field.selectionColor = new Color(color.r, color.g, color.b, 0.35f);
        GetOrAdd<RetroSelectable>(fill.gameObject).Setup(frame, null, White);
        return field;
    }
}
