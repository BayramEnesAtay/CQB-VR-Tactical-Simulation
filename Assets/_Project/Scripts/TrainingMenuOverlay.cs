using UnityEngine;
using UnityEngine.UI;

// Only navigation UI bypasses scene depth. Keep the canvas in world space for XR input.
[RequireComponent(typeof(Canvas))]
public sealed class TrainingMenuOverlay : MonoBehaviour
{
    Material overlay;

    void Start()
    {
        var shader = Resources.Load<Shader>("TrainingMenu/VisibleUI");
        if (!shader) return;
        overlay = new Material(shader);
        foreach (var graphic in GetComponentsInChildren<Graphic>(true))
            graphic.material = overlay;
    }

    void OnDestroy()
    {
        if (overlay) Destroy(overlay);
    }
}
