using System;
using UnityEngine;

/// <summary>
/// Poligon kabinlerindeki ray hedeflerinin ray ekseni boyunca
/// 3 unit/saniye (3 m/s) hızla ve yumuşak şekilde hareket etmesini sağlar.
/// Vuruş anındaki sarkaç salınımı (RailTargetInteractable) ile çakışmaz;
/// kök pozisyonu güncellerken Swing_Pivot yerel dönüşüne müdahale etmez.
/// </summary>
[DisallowMultipleComponent]
public class RailTargetMover : MonoBehaviour
{
    [Header("Kabin ve Ray Tanımları")]
    [Tooltip("Bu hedefin ait olduğu kabin numarası (1 - 5)")]
    public int laneNumber = 1;

    [Tooltip("Rayın atış hattındaki başlangıç referans noktası (Mesafe = 0m)")]
    public Vector3 railOrigin = new Vector3(-10.92f, 2.25f, -0.96f);

    [Tooltip("Ray boyunca ilerleme yönü (TirShootingRange için +X)")]
    public Vector3 railDirection = Vector3.right;

    [Header("Hareket Parametreleri")]
    [Tooltip("Hedefin ray üzerindeki hareket hızı (3 m/s = 3 unit/s)")]
    public float moveSpeed = 3.0f;

    [Tooltip("İzin verilen minimum ray mesafesi (metre/unit)")]
    public float minDistance = 2.0f;

    [Tooltip("İzin verilen maksimum ray mesafesi (demir bar sınırı ~30 unit)")]
    public float maxDistance = 28.0f;

    [Header("Mesafe Durumu")]
    [Tooltip("Hedefin anlık ray mesafesi")]
    [SerializeField] private float currentDistance = 5.0f;

    [Tooltip("Hedefin gitmesi istenen ray mesafesi")]
    [SerializeField] private float targetDistance = 5.0f;

    [Header("İsteğe Bağlı Ses")]
    public AudioSource moveAudioSource;
    public AudioClip movingLoopClip;

    // Standart 5 mesafe seviyesi: 5m, 10m, 15m, 20m, 25m
    public static readonly float[] DistanceLevels = new float[] { 5.0f, 10.0f, 15.0f, 20.0f, 25.0f };

    public float CurrentDistance => currentDistance;
    public float TargetDistance => targetDistance;
    public bool IsMoving => Mathf.Abs(currentDistance - targetDistance) > 0.002f;

    public event Action<RailTargetMover, float> DistanceChanged;
    public event Action<RailTargetMover> TargetReached;

    private bool wasMoving = false;

    private void Awake()
    {
        if (railDirection.sqrMagnitude < 0.001f)
            railDirection = Vector3.right;
        else
            railDirection = railDirection.normalized;

        if (moveAudioSource == null)
            moveAudioSource = GetComponent<AudioSource>();
    }

    private void Start()
    {
        // Başlangıçta sahnedeki mevcut X konumuna göre mesafeyi doğrula
        Vector3 diff = transform.position - railOrigin;
        float projectedDist = Vector3.Dot(diff, railDirection);
        if (projectedDist >= minDistance && projectedDist <= maxDistance)
        {
            currentDistance = projectedDist;
            targetDistance = projectedDist;
        }
        else
        {
            ApplyPosition();
        }
    }

    private void Update()
    {
        if (IsMoving)
        {
            wasMoving = true;
            currentDistance = Mathf.MoveTowards(currentDistance, targetDistance, moveSpeed * Time.deltaTime);
            ApplyPosition();

            DistanceChanged?.Invoke(this, currentDistance);

            // Hareket sesi kontrolü
            if (moveAudioSource != null && movingLoopClip != null && !moveAudioSource.isPlaying)
            {
                moveAudioSource.clip = movingLoopClip;
                moveAudioSource.loop = true;
                moveAudioSource.Play();
            }
        }
        else if (wasMoving)
        {
            wasMoving = false;
            currentDistance = targetDistance;
            ApplyPosition();

            if (moveAudioSource != null && movingLoopClip != null && moveAudioSource.isPlaying)
            {
                moveAudioSource.Stop();
            }

            TargetReached?.Invoke(this);
            DistanceChanged?.Invoke(this, currentDistance);
        }
    }

    /// <summary>
    /// Hedefe gitmesi gereken yeni mesafeyi belirler (yumuşak hareket başlar).
    /// </summary>
    public void SetTargetDistance(float distance, bool immediate = false)
    {
        targetDistance = Mathf.Clamp(distance, minDistance, maxDistance);

        if (immediate)
        {
            currentDistance = targetDistance;
            ApplyPosition();
            wasMoving = false;
            DistanceChanged?.Invoke(this, currentDistance);
            TargetReached?.Invoke(this);
        }
    }

    /// <summary>
    /// Standart 5 seviyeden birini seçer (levelIndex: 0=5m, 1=10m, 2=15m, 3=20m, 4=25m).
    /// </summary>
    public void SetDistanceLevel(int levelIndex, bool immediate = false)
    {
        if (levelIndex >= 0 && levelIndex < DistanceLevels.Length)
        {
            SetTargetDistance(DistanceLevels[levelIndex], immediate);
        }
    }

    /// <summary>
    /// Dünya pozisyonunu ray ekseni ve güncel mesafeye göre uygular.
    /// </summary>
    public void ApplyPosition()
    {
        Vector3 dir = railDirection.sqrMagnitude > 0.001f ? railDirection.normalized : Vector3.right;
        transform.position = railOrigin + dir * currentDistance;
    }

    private void OnValidate()
    {
        minDistance = Mathf.Max(0.5f, minDistance);
        maxDistance = Mathf.Max(minDistance + 1f, maxDistance);
        targetDistance = Mathf.Clamp(targetDistance, minDistance, maxDistance);

        if (!Application.isPlaying)
        {
            currentDistance = targetDistance;
            ApplyPosition();
        }
    }
}
