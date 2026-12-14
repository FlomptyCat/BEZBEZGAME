using UnityEngine;

/// <summary>
/// Marks a canvas that "BezBez > Bake All UI" saved into the scene. The screen's code finds the baked objects
/// by name when the scene starts and only hooks up their behaviour; a re-bake replaces every marked canvas.
/// </summary>
[DisallowMultipleComponent]
public class BakedUI : MonoBehaviour
{
}
