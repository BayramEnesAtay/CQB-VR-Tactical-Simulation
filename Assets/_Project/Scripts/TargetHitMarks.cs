using UnityEngine;

// One bounded mesh per target. Marks follow the board without separate renderers/colliders.
[DisallowMultipleComponent]
public sealed class TargetHitMarks : MonoBehaviour
{
    public Material markerMaterial;
    [Range(1, 64)] public int capacity = 32;
    [Min(0.001f)] public float radius = 0.012f;
    public int MarkCount { get; private set; }
    private const int Segments = 12;
    private Mesh mesh;
    private GameObject surface;
    private Vector3[] vertices;
    private int nextMark;
    private int allocatedCapacity;

    public void AddMark(Vector3 point, Vector3 normal)
    {
        if (markerMaterial == null || !IsFinite(point) || !IsFinite(normal) || normal.sqrMagnitude < 0.001f
            || radius <= 0f || float.IsNaN(radius) || float.IsInfinity(radius)) return;
        EnsureMesh();
        normal.Normalize();
        Vector3 tangent = Vector3.Cross(normal, Vector3.up);
        if (tangent.sqrMagnitude < 0.01f) tangent = Vector3.Cross(normal, Vector3.right);
        tangent.Normalize();
        Vector3 bitangent = Vector3.Cross(normal, tangent).normalized;
        Vector3 center = point + normal * 0.0015f;
        int start = nextMark * (Segments + 1);
        vertices[start] = transform.InverseTransformPoint(center);
        for (int i = 0; i < Segments; i++)
        {
            float angle = i * Mathf.PI * 2 / Segments;
            var offset = radius * (Mathf.Cos(angle) * tangent + Mathf.Sin(angle) * bitangent);
            vertices[start + i + 1] = transform.InverseTransformPoint(center + offset);
        }
        mesh.vertices = vertices;
        mesh.RecalculateBounds();
        MarkCount = Mathf.Min(MarkCount + 1, allocatedCapacity);
        nextMark = (nextMark + 1) % allocatedCapacity;
    }

    private void EnsureMesh()
    {
        if (mesh != null) return;
        capacity = Mathf.Clamp(capacity, 1, 64);
        // Fix the buffer size for this mesh lifetime, including Inspector edits during Play Mode.
        allocatedCapacity = capacity;
        vertices = new Vector3[capacity * (Segments + 1)];
        var indices = new int[capacity * Segments * 3];
        for (int mark = 0; mark < capacity; mark++)
        for (int i = 0; i < Segments; i++)
        {
            int triangle = (mark * Segments + i) * 3;
            int start = mark * (Segments + 1);
            indices[triangle] = start;
            indices[triangle + 1] = start + i + 1;
            indices[triangle + 2] = start + (i + 1) % Segments + 1;
        }
        mesh = new Mesh { name = "Target_HitMarks" };
        mesh.MarkDynamic(); mesh.vertices = vertices; mesh.triangles = indices;
        surface = new GameObject("HitMarks", typeof(MeshFilter), typeof(MeshRenderer));
        surface.transform.SetParent(transform, false);
        surface.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = surface.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = markerMaterial;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    public void ClearMarks()
    {
        MarkCount = nextMark = 0;
        if (vertices == null) return;
        System.Array.Clear(vertices, 0, vertices.Length);
        mesh.vertices = vertices;
        mesh.RecalculateBounds();
    }

    private static bool IsFinite(Vector3 value)
    {
        return !float.IsNaN(value.x) && !float.IsInfinity(value.x)
            && !float.IsNaN(value.y) && !float.IsInfinity(value.y)
            && !float.IsNaN(value.z) && !float.IsInfinity(value.z);
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
        if (surface != null) Destroy(surface);
    }
}
