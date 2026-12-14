using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Retro pixelated views. Every camera renders into a small RenderTexture (its screen area divided by
/// <see cref="pixelSize"/>) with point filtering, shown on a canvas behind the UI.
/// Layouts: one view anywhere on screen (e.g. the track preview in a corner), or a split screen like
/// Asteroids Destroyer: 1 player = full screen, 2 = left / right, 3-4 = quadrants.
/// </summary>
public class PixelSplitScreen : MonoBehaviour
{
    [Tooltip("Screen pixels per game pixel. Higher = chunkier.")]
    [Range(1, 8)] public int pixelSize = 3;

    readonly List<Camera> cameras = new List<Camera>();
    readonly List<RawImage> views = new List<RawImage>();
    readonly List<RenderTexture> textures = new List<RenderTexture>();
    readonly List<Rect> layout = new List<Rect>();
    RectTransform verticalDivider, horizontalDivider;
    Vector2Int builtFor;
    int builtPixelSize;

    public int ActiveViews => layout.Count;
    public int CameraCount => cameras.Count;
    public Camera GetCamera(int index) => cameras[index];

    /// <summary>Normalized screen rects for a split screen: full, left / right, or 4 quadrants (TL, TR, BL, BR).</summary>
    public static Rect[] SplitRects(int players)
    {
        if (players <= 1) return new[] { new Rect(0f, 0f, 1f, 1f) };
        if (players == 2) return new[] { new Rect(0f, 0f, 0.5f, 1f), new Rect(0.5f, 0f, 0.5f, 1f) };
        return new[]
        {
            new Rect(0f, 0.5f, 0.5f, 0.5f), new Rect(0.5f, 0.5f, 0.5f, 0.5f),
            new Rect(0f, 0f, 0.5f, 0.5f), new Rect(0.5f, 0f, 0.5f, 0.5f),
        };
    }

    /// <summary>Sets up <paramref name="viewCount"/> cameras. The first is <paramref name="firstCamera"/>; the rest are copies of it.</summary>
    public void Init(Camera firstCamera, int viewCount)
    {
        Canvas canvas = RetroUI.CreateCanvas("Game Views", -100);
        Destroy(canvas.GetComponent<GraphicRaycaster>());
        canvas.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;

        for (int i = 0; i < viewCount; i++)
        {
            Camera cam = firstCamera;
            if (i > 0)
            {
                cam = new GameObject($"View {i + 1} Camera").AddComponent<Camera>();
                cam.CopyFrom(firstCamera);
                cam.transform.SetPositionAndRotation(firstCamera.transform.position, firstCamera.transform.rotation);
            }
            cameras.Add(cam);
            textures.Add(null);

            var view = RetroUI.Rect($"View {i + 1}", canvas.transform).gameObject.AddComponent<RawImage>();
            view.raycastTarget = false;
            views.Add(view);
        }

        verticalDivider = RetroUI.Solid(canvas.transform, Color.black, "Vertical Divider").rectTransform;
        verticalDivider.anchorMin = new Vector2(0.5f, 0f);
        verticalDivider.anchorMax = new Vector2(0.5f, 1f);
        verticalDivider.sizeDelta = new Vector2(4f, 0f);

        horizontalDivider = RetroUI.Solid(canvas.transform, Color.black, "Horizontal Divider").rectTransform;
        horizontalDivider.anchorMin = new Vector2(0f, 0.5f);
        horizontalDivider.anchorMax = new Vector2(1f, 0.5f);
        horizontalDivider.sizeDelta = new Vector2(0f, 4f);

        // Something has to draw to the actual screen, or the editor shows "No cameras rendering".
        var screenCamera = new GameObject("Screen Camera").AddComponent<Camera>();
        screenCamera.cullingMask = 0;
        screenCamera.clearFlags = CameraClearFlags.SolidColor;
        screenCamera.backgroundColor = Color.black;
        screenCamera.orthographic = true;
        screenCamera.depth = -100;

        SetSplit(1);
    }

    /// <summary>Split screen for <paramref name="players"/> players. With 3 players the 4th quadrant is also active (free for an overview).</summary>
    public void SetSplit(int players)
    {
        SetLayout(SplitRects(Mathf.Min(players, cameras.Count)));
        verticalDivider.gameObject.SetActive(layout.Count > 1);
        horizontalDivider.gameObject.SetActive(layout.Count > 2);
    }

    /// <summary>A single view in part of the screen (normalized rect, 0..1).</summary>
    public void SetSingle(Rect area)
    {
        SetLayout(area);
        verticalDivider.gameObject.SetActive(false);
        horizontalDivider.gameObject.SetActive(false);
    }

    void SetLayout(params Rect[] rects)
    {
        layout.Clear();
        for (int i = 0; i < rects.Length && i < cameras.Count; i++) layout.Add(rects[i]);

        for (int i = 0; i < cameras.Count; i++)
        {
            bool on = i < layout.Count;
            cameras[i].enabled = on;
            views[i].enabled = on;
            if (!on) continue;
            var rect = views[i].rectTransform;
            rect.anchorMin = layout[i].min;
            rect.anchorMax = layout[i].max;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        verticalDivider.SetAsLastSibling();
        horizontalDivider.SetAsLastSibling();
        Rebuild();
    }

    void LateUpdate()
    {
        if (builtFor.x != Screen.width || builtFor.y != Screen.height || builtPixelSize != pixelSize) Rebuild();
    }

    void Rebuild()
    {
        builtFor = new Vector2Int(Screen.width, Screen.height);
        builtPixelSize = pixelSize;

        for (int i = 0; i < layout.Count; i++)
        {
            int width = Mathf.Max(16, Mathf.RoundToInt(Screen.width * layout[i].width / pixelSize));
            int height = Mathf.Max(16, Mathf.RoundToInt(Screen.height * layout[i].height / pixelSize));

            RenderTexture texture = textures[i];
            if (texture != null && texture.width == width && texture.height == height) continue;

            if (texture != null)
            {
                cameras[i].targetTexture = null;
                texture.Release();
                Destroy(texture);
            }
            texture = new RenderTexture(width, height, 24) { name = $"View {i + 1}", filterMode = FilterMode.Point };
            texture.Create();
            textures[i] = texture;
            cameras[i].targetTexture = texture;
            cameras[i].ResetAspect();
            views[i].texture = texture;
        }
    }

    void OnDestroy()
    {
        for (int i = 0; i < textures.Count; i++)
        {
            if (textures[i] == null) continue;
            if (cameras[i] != null) cameras[i].targetTexture = null;
            textures[i].Release();
            Destroy(textures[i]);
        }
    }
}
