using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Poligondaki 5 atış kabini ray hedefini merkezi olarak yöneten menajer sınıfı.
/// Tekil veya toplu mesafe ayarları, mesafe sorguları ve olay iletimi sağlar.
/// </summary>
[DisallowMultipleComponent]
public class BoothTargetManager : MonoBehaviour
{
    [Header("Kabin Hedefleri (1 - 5)")]
    [Tooltip("Sırasıyla Kabin 1'den Kabin 5'e kadar olan RailTargetMover referansları")]
    public List<RailTargetMover> boothTargets = new List<RailTargetMover>();

    public static readonly float[] PresetDistances = new float[] { 5.0f, 10.0f, 15.0f, 20.0f, 25.0f };

    public int BoothCount => boothTargets != null ? boothTargets.Count : 0;

    public event Action<int, float> BoothDistanceChanged;
    public event Action<int> BoothTargetReached;
    public event Action StateChanged;

    private void Awake()
    {
        RefreshTargets();
    }

    private void OnEnable()
    {
        SubscribeEvents();
    }

    private void OnDisable()
    {
        UnsubscribeEvents();
    }

    /// <summary>
    /// Sahnedeki veya alt objelerdeki RailTargetMover bileşenlerini bularak kabin sırasına göre dizer.
    /// </summary>
    public void RefreshTargets()
    {
        UnsubscribeEvents();

        if (boothTargets == null)
            boothTargets = new List<RailTargetMover>();

        // Eğer liste boşsa sahnedeki hedefleri otomatik topla
        if (boothTargets.Count == 0)
        {
            var found = FindObjectsByType<RailTargetMover>(FindObjectsSortMode.None);
            boothTargets.AddRange(found);
        }

        // null referansları temizle
        boothTargets.RemoveAll(t => t == null);

        // laneNumber'a göre sırala (1..5)
        boothTargets.Sort((a, b) => a.laneNumber.CompareTo(b.laneNumber));

        SubscribeEvents();
    }

    private void SubscribeEvents()
    {
        if (boothTargets == null) return;
        foreach (var target in boothTargets)
        {
            if (target != null)
            {
                target.DistanceChanged += OnTargetDistanceChanged;
                target.TargetReached += OnTargetReachedInternal;
            }
        }
    }

    private void UnsubscribeEvents()
    {
        if (boothTargets == null) return;
        foreach (var target in boothTargets)
        {
            if (target != null)
            {
                target.DistanceChanged -= OnTargetDistanceChanged;
                target.TargetReached -= OnTargetReachedInternal;
            }
        }
    }

    private void OnTargetDistanceChanged(RailTargetMover mover, float dist)
    {
        BoothDistanceChanged?.Invoke(mover.laneNumber, dist);
        StateChanged?.Invoke();
    }

    private void OnTargetReachedInternal(RailTargetMover mover)
    {
        BoothTargetReached?.Invoke(mover.laneNumber);
        StateChanged?.Invoke();
    }

    /// <summary>
    /// Belirli bir kabindeki hedefin mesafesini ayarlar (boothIndex: 0-tabanlı veya 1-tabanlı kabin numarası kontrolüyle).
    /// </summary>
    public void SetBoothDistance(int boothIndex, float distance, bool immediate = false)
    {
        if (boothIndex >= 0 && boothIndex < boothTargets.Count)
        {
            if (boothTargets[boothIndex] != null)
                boothTargets[boothIndex].SetTargetDistance(distance, immediate);
        }
    }

    /// <summary>
    /// Belirli bir kabindeki hedefi standart 5 seviyeden birine gönderir (levelIndex: 0=5m, 1=10m, 2=15m, 3=20m, 4=25m).
    /// </summary>
    public void SetBoothDistanceLevel(int boothIndex, int levelIndex, bool immediate = false)
    {
        if (levelIndex >= 0 && levelIndex < PresetDistances.Length)
        {
            SetBoothDistance(boothIndex, PresetDistances[levelIndex], immediate);
        }
    }

    /// <summary>
    /// Tüm kabinlerdeki hedefleri toplu olarak aynı mesafeye gönderir.
    /// </summary>
    public void SetAllBoothsDistance(float distance, bool immediate = false)
    {
        if (boothTargets == null) return;
        foreach (var t in boothTargets)
        {
            if (t != null)
                t.SetTargetDistance(distance, immediate);
        }
    }

    /// <summary>
    /// Tüm kabinlerdeki hedefleri standart bir mesafe seviyesine gönderir.
    /// </summary>
    public void SetAllBoothsDistanceLevel(int levelIndex, bool immediate = false)
    {
        if (levelIndex >= 0 && levelIndex < PresetDistances.Length)
        {
            SetAllBoothsDistance(PresetDistances[levelIndex], immediate);
        }
    }

    public RailTargetMover GetTarget(int boothIndex)
    {
        if (boothIndex >= 0 && boothIndex < boothTargets.Count)
            return boothTargets[boothIndex];
        return null;
    }

    public float GetCurrentDistance(int boothIndex)
    {
        var t = GetTarget(boothIndex);
        return t != null ? t.CurrentDistance : 0f;
    }

    public float GetTargetDistance(int boothIndex)
    {
        var t = GetTarget(boothIndex);
        return t != null ? t.TargetDistance : 0f;
    }

    public bool IsBoothMoving(int boothIndex)
    {
        var t = GetTarget(boothIndex);
        return t != null && t.IsMoving;
    }

    public bool IsAnyMoving()
    {
        if (boothTargets == null) return false;
        foreach (var t in boothTargets)
        {
            if (t != null && t.IsMoving) return true;
        }
        return false;
    }
}
