using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class RailTargetInteractable : MonoBehaviour
{
    public Transform donusPivot;
    public float darbeSiddeti = 30f;
    public float sonumlemeKatsayisi = 2.4f;
    public float yaylanmaFrekansi = 8.5f;
    [Range(1f, 25f)] public float maximumAngle = 12f;
    public Renderer hedefRenderer;
    public Color vurusFlashRengi = Color.red;
    public float flashSuresi = 0.15f;
    public AudioSource audioSource;
    public AudioClip vurusSesi;
    public TargetHitMarks hitMarks;
    private Vector2 angle;
    private Vector2 velocity;
    private Quaternion restRotation;
    private readonly List<Material> materials = new List<Material>();
    private readonly List<Color> originalColors = new List<Color>();
    private Coroutine flash;

    private void Awake()
    {
        if (donusPivot == null) donusPivot = transform.Find("Swing_Pivot");
        if (donusPivot == null) donusPivot = transform;
        restRotation = donusPivot.localRotation;
        if (hedefRenderer == null)
        {
            var board = transform.Find("Swing_Pivot/Target_Board");
            if (board != null) hedefRenderer = board.GetComponent<Renderer>();
        }
        if (hedefRenderer != null)
        {
            if (hitMarks == null) hitMarks = hedefRenderer.GetComponent<TargetHitMarks>();
            foreach (var material in hedefRenderer.materials)
            {
                materials.Add(material);
                originalColors.Add(material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") : material.color);
            }
        }
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
    }

    private void Update()
    {
        if (angle.sqrMagnitude < 0.0004f && velocity.sqrMagnitude < 0.0004f)
        {
            angle = velocity = Vector2.zero;
            donusPivot.localRotation = restRotation;
            return;
        }
        // Small substeps keep damping stable when an Editor/device frame stalls.
        float remaining = Mathf.Min(Time.deltaTime, 0.1f);
        while (remaining > 0f)
        {
            float step = Mathf.Min(remaining, 1f / 120f);
            float frequency = Mathf.Max(0.1f, yaylanmaFrekansi);
            velocity += (-frequency * frequency * angle - Mathf.Max(0.1f, sonumlemeKatsayisi) * velocity) * step;
            angle += velocity * step;
            for (int axis = 0; axis < 2; axis++)
            {
                if (Mathf.Abs(angle[axis]) <= maximumAngle) continue;
                angle[axis] = Mathf.Sign(angle[axis]) * maximumAngle;
                velocity[axis] = 0;
            }
            remaining -= step;
        }
        donusPivot.localRotation = restRotation * Quaternion.Euler(angle.x, 0f, angle.y);
    }

    public void ReceiveHit(Vector3 point, Vector3 normal, Vector3 direction)
    {
        if (!IsFinite(point) || !IsFinite(normal) || !IsFinite(direction) || direction.sqrMagnitude < 0.001f) return;
        if (hitMarks != null) hitMarks.AddMark(point, normal);
        var lever = donusPivot.InverseTransformPoint(point);
        var localDirection = donusPivot.InverseTransformDirection(direction.normalized);
        var torque = Vector3.Cross(lever, localDirection);
        ApplyImpulse(new Vector2(torque.x, torque.z) * darbeSiddeti);
    }

    // Compatibility entry points for callers without a raycast payload.
    public void Vuruldu()
    {
        if (hedefRenderer == null) return;
        ReceiveHit(hedefRenderer.bounds.center, -transform.forward, transform.forward);
    }

    public void OnHit(Vector3 impulse)
    {
        if (hedefRenderer == null || impulse.sqrMagnitude < 0.001f) return;
        var lever = donusPivot.InverseTransformPoint(hedefRenderer.bounds.center);
        var torque = Vector3.Cross(lever, donusPivot.InverseTransformDirection(impulse));
        ApplyImpulse(new Vector2(torque.x, torque.z));
    }

    private void ApplyImpulse(Vector2 impulse)
    {
        velocity = Vector2.ClampMagnitude(velocity + impulse, 120f);
        if (audioSource != null && vurusSesi != null) audioSource.PlayOneShot(vurusSesi);
        if (flash != null) StopCoroutine(flash);
        flash = StartCoroutine(Flash());
    }

    private static bool IsFinite(Vector3 value)
    {
        return !float.IsNaN(value.sqrMagnitude) && !float.IsInfinity(value.sqrMagnitude);
    }

    private IEnumerator Flash()
    {
        foreach (var material in materials)
            material.SetColor(material.HasProperty("_BaseColor") ? "_BaseColor" : "_Color", vurusFlashRengi);
        yield return new WaitForSeconds(flashSuresi);
        RestoreColors();
        flash = null;
    }

    private void RestoreColors()
    {
        for (int i = 0; i < materials.Count; i++)
            materials[i].SetColor(materials[i].HasProperty("_BaseColor") ? "_BaseColor" : "_Color", originalColors[i]);
    }

    private void OnDisable()
    {
        if (flash != null) StopCoroutine(flash);
        flash = null;
        angle = velocity = Vector2.zero;
        if (donusPivot != null) donusPivot.localRotation = restRotation;
        RestoreColors();
    }

    private void OnDestroy()
    {
        foreach (var material in materials) Destroy(material);
    }
}
