using UnityEngine;

// Cosmetic short streaks follow the resolved hitscan segment. No projectile physics.
public sealed class ShotVisual : MonoBehaviour
{
    public bool showTracers = true;
    private const int Capacity = 8;
    private readonly LineRenderer[] lines = new LineRenderer[Capacity];
    private readonly Vector3[] starts = new Vector3[Capacity];
    private readonly Vector3[] ends = new Vector3[Capacity];
    private readonly float[] times = new float[Capacity];
    private Material material;
    private int next;

    public void Emit(Vector3 start, Vector3 end)
    {
        if (!showTracers || (end - start).sqrMagnitude < 0.04f) return;
        if (material == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;
            material = new Material(shader);
            material.SetColor("_BaseColor", new Color(0.9f, 0.72f, 0.4f));
            for (int i = 0; i < Capacity; i++)
            {
                var child = new GameObject("ShotStreak_" + i);
                child.transform.SetParent(transform, false);
                var line = child.AddComponent<LineRenderer>();
                line.sharedMaterial = material; line.positionCount = 2;
                line.useWorldSpace = true; line.widthMultiplier = 0.003f;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false; line.enabled = false;
                lines[i] = line;
            }
        }
        starts[next] = start;
        ends[next] = start + Vector3.ClampMagnitude(end - start, 30f);
        times[next] = Time.time;
        lines[next].enabled = true;
        lines[next].SetPosition(0, start);
        lines[next].SetPosition(1, start);
        next = (next + 1) % Capacity;
    }

    private void Update()
    {
        for (int i = 0; i < Capacity; i++)
        {
            var line = lines[i];
            if (line == null || !line.enabled) continue;
            float length = Vector3.Distance(starts[i], ends[i]);
            float travel = (Time.time - times[i]) * 180f;
            if (!showTracers || travel > length + 0.3f) { line.enabled = false; continue; }
            var direction = (ends[i] - starts[i]).normalized;
            line.SetPosition(0, starts[i] + direction * Mathf.Clamp(travel - 0.3f, 0f, length));
            line.SetPosition(1, starts[i] + direction * Mathf.Min(travel, length));
        }
    }
    private void OnDisable() { foreach (var line in lines) if (line != null) line.enabled = false; }
    private void OnDestroy() { if (material != null) Destroy(material); }
}
