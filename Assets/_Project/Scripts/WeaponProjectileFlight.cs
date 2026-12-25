using System;
using System.Collections.Generic;
using CQB.Rescue;
using CQB.Training;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public sealed class WeaponProjectileFlight : MonoBehaviour
{
    private const int Capacity = 96;
    private const float ImpactImpulse = 0.15f;
    private const float StreakLength = 0.3f;
    private const float MaximumLifetime = 5f;
    private static readonly Dictionary<Scene, WeaponProjectileFlight> Flights = new();
    public static Func<Scene, bool> DeferGameplayDamageToAuthority;
    public static event Action<Scene, Vector3> ShotLaunched;
    public static event Action<Scene, Vector3, Transform> ShotSourceLaunched;
    public static event Action<ShotEvent> GameplayShotLaunched;
    public static event Action<Scene, Transform, Vector3, Vector3, float, float, bool> ShotTrajectoryLaunched;
    private static ulong nextShotId;
    private static readonly ProfilerMarker FixedStepMarker = new("CQB.ProjectileFlight.FixedStep");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Flights.Clear();
        nextShotId = 0;
        DeferGameplayDamageToAuthority = null;
        ShotLaunched = null;
        ShotSourceLaunched = null;
        GameplayShotLaunched = null;
        ShotTrajectoryLaunched = null;
    }

    private struct Projectile
    {
        public Transform Weapon;
        public Transform Owner;
        public ShotEvent Shot;
        public Vector3 Origin;
        public Vector3 PreviousPosition;
        public Vector3 Position;
        public Vector3 Velocity;
        public float RemainingDistance;
        public float RemainingTime;
        public TrainingSessionController Session;
        public uint SessionRevision;
        public LineRenderer Visual;
    }

    private readonly List<Projectile> active = new(Capacity);
    private readonly Stack<LineRenderer> visuals = new(Capacity);
    private PhysicsScene physics;
    private Material visualMaterial;

    private static WeaponProjectileFlight GetOrCreateFlight(Scene scene)
    {
        if (!Flights.TryGetValue(scene, out var flight) || flight == null)
        {
            var host = new GameObject("Weapon Projectile Flight");
            SceneManager.MoveGameObjectToScene(host, scene);
            flight = host.AddComponent<WeaponProjectileFlight>();
            flight.physics = scene.GetPhysicsScene();
            Flights[scene] = flight;
        }
        return flight;
    }

    public static bool Launch(Component weapon, Transform muzzle, float range, float speed,
        TrainingShotReporter reporter)
    {
        if (weapon == null || muzzle == null || !WeaponShotResolver.IsPositiveFinite(range) ||
            !WeaponShotResolver.IsPositiveFinite(speed))
            return false;

        var scene = weapon.gameObject.scene;
        weapon.TryGetComponent<WeaponDamageSource>(out var damageSource);
        if (damageSource && (!damageSource.CanLaunch || muzzle.gameObject.scene != scene)) return false;
        var flight = GetOrCreateFlight(scene);
        if (!flight.Add(weapon.transform, muzzle, range, speed, reporter, damageSource, out var shot))
            return false;
        ShotLaunched?.Invoke(scene, muzzle.position);
        ShotSourceLaunched?.Invoke(scene, muzzle.position, weapon.transform);
        if (shot.Id != 0) GameplayShotLaunched?.Invoke(shot);
        ShotTrajectoryLaunched?.Invoke(scene, damageSource ? damageSource.Owner.transform : null,
            muzzle.position, muzzle.forward, range, speed, shot.Id != 0);
        return true;
    }

    public static bool LaunchCosmetic(Scene scene, Vector3 origin, Vector3 direction, float range, float speed)
    {
        if (!scene.IsValid() || !scene.isLoaded ||
            !float.IsFinite(origin.sqrMagnitude) || !float.IsFinite(direction.sqrMagnitude) ||
            direction.sqrMagnitude <= 0.0001f ||
            !WeaponShotResolver.IsPositiveFinite(range) || !WeaponShotResolver.IsPositiveFinite(speed))
            return false;

        var flight = GetOrCreateFlight(scene);
        return flight.AddDirect(origin, direction.normalized, range, speed, null, false, out _);
    }

    public static bool LaunchAuthoritative(Scene scene, Transform owner, Vector3 origin, Vector3 direction,
        float range, float speed)
    {
        if (!scene.IsValid() || !scene.isLoaded ||
            !float.IsFinite(origin.sqrMagnitude) || !float.IsFinite(direction.sqrMagnitude) ||
            direction.sqrMagnitude <= 0.0001f ||
            !WeaponShotResolver.IsPositiveFinite(range) || !WeaponShotResolver.IsPositiveFinite(speed))
            return false;

        var flight = GetOrCreateFlight(scene);
        if (!flight.AddDirect(origin, direction.normalized, range, speed, owner, true, out var shot))
            return false;
        ShotLaunched?.Invoke(scene, origin);
        if (shot.Id != 0) GameplayShotLaunched?.Invoke(shot);
        return true;
    }

    private bool AddDirect(Vector3 origin, Vector3 normalizedDirection, float range, float speed,
        Transform owner, bool isAuthoritative, out ShotEvent shot)
    {
        shot = default;
        if (active.Count >= Capacity)
            return false;

        if (isAuthoritative)
            shot = new ShotEvent(++nextShotId, gameObject.scene, owner, origin);
        active.Add(new Projectile
        {
            Weapon = null,
            Owner = owner,
            Shot = shot,
            Origin = origin,
            PreviousPosition = origin,
            Position = origin,
            Velocity = normalizedDirection * speed,
            RemainingDistance = range,
            RemainingTime = MaximumLifetime,
            Session = null,
            SessionRevision = 0,
            Visual = RentVisual()
        });
        enabled = true;
        return true;
    }

    private bool Add(Transform weapon, Transform muzzle, float range, float speed,
        TrainingShotReporter reporter, WeaponDamageSource damageSource, out ShotEvent shot)
    {
        shot = default;
        if (active.Count >= Capacity)
            return false;

        var session = reporter != null ? reporter.session : null;
        if (session != null && session.State != TrainingState.Running)
            session = null;
        Vector3 origin = muzzle.position;
        Transform owner = damageSource ? damageSource.Owner.transform : null;
        if (damageSource) shot = new ShotEvent(++nextShotId, gameObject.scene, owner, origin);
        active.Add(new Projectile
        {
            Weapon = weapon,
            Owner = owner,
            Shot = shot,
            Origin = origin,
            PreviousPosition = origin,
            Position = origin,
            Velocity = muzzle.forward * speed,
            RemainingDistance = range,
            RemainingTime = MaximumLifetime,
            Session = session,
            SessionRevision = session != null ? session.Revision : 0,
            Visual = RentVisual()
        });
        enabled = true;
        return true;
    }

    private void FixedUpdate()
    {
        using var sample = FixedStepMarker.Auto();
        int index = 0;
        while (index < active.Count)
        {
            var projectile = active[index];
            float step = Mathf.Min(Time.fixedDeltaTime, projectile.RemainingTime);
            Vector3 velocityChange = Physics.gravity * step;
            projectile.RemainingTime -= step;
            Vector3 travel = (projectile.Velocity + velocityChange * 0.5f) * step;
            float distance = travel.magnitude;
            Vector3 direction = distance > 0f ? travel / distance : Vector3.zero;
            float segment = Mathf.Min(distance, projectile.RemainingDistance);
            if (segment > 0f && WeaponShotResolver.FindImpact(physics, projectile.Weapon, projectile.Position, direction,
                    segment, out var impact, projectile.Owner, projectile.Shot.Id != 0 ? projectile.Shot.Scene : null))
            {
                Release(index, projectile.Visual);
                var body = impact.rigidbody;
                if (body != null && !body.isKinematic)
                    body.AddForceAtPosition(direction * ImpactImpulse, impact.point, ForceMode.Impulse);
                Report(projectile, WeaponShotResolver.ResolveTargetImpact(impact, direction));
                if (projectile.Shot.Id != 0 && impact.collider)
                {
                    bool deferDamage = DeferGameplayDamageToAuthority != null &&
                        DeferGameplayDamageToAuthority(projectile.Shot.Scene);
                    if (!deferDamage)
                    {
                        var target = impact.collider.GetComponentInParent<IDamageable>();
                        if (target is Component receiver && receiver && receiver.gameObject.scene == projectile.Shot.Scene)
                            target.ApplyDamage(new DamageInfo(projectile.Shot, receiver.transform, impact.point));
                    }
                }
            }
            else if (segment >= projectile.RemainingDistance || projectile.RemainingTime <= 0f)
            {
                Release(index, projectile.Visual);
                Report(projectile, null);
            }
            else
            {
                projectile.PreviousPosition = projectile.Position;
                projectile.Position += direction * segment;
                projectile.Velocity += velocityChange;
                projectile.RemainingDistance -= segment;
                active[index++] = projectile;
            }
        }
        enabled = active.Count > 0;
    }

    private static void Report(Projectile projectile, TrainingTarget target)
    {
        var session = projectile.Session;
        if (session != null && session.Revision == projectile.SessionRevision)
            session.RecordShot(projectile.Origin, target);
    }

    private void Release(int index, LineRenderer visual)
    {
        int last = active.Count - 1;
        active[index] = active[last];
        active.RemoveAt(last);
        if (visual != null)
        {
            visual.enabled = false;
            visuals.Push(visual);
        }
    }

    private void LateUpdate()
    {
        float interpolation = Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime);
        foreach (var projectile in active)
        {
            if (projectile.Visual == null)
                continue;

            Vector3 tip = Vector3.Lerp(projectile.PreviousPosition, projectile.Position, interpolation);
            float length = Mathf.Min(StreakLength, Vector3.Distance(projectile.Origin, tip));
            projectile.Visual.SetPosition(0, tip - projectile.Velocity.normalized * length);
            projectile.Visual.SetPosition(1, tip);
            projectile.Visual.enabled = length > 0f;
        }
    }

    private LineRenderer RentVisual()
    {
        if (visuals.Count > 0)
            return visuals.Pop();

        if (visualMaterial == null)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                return null;
            visualMaterial = new Material(shader);
            visualMaterial.SetColor("_BaseColor", new Color(0.9f, 0.72f, 0.4f));
        }

        var visual = new GameObject("Projectile Streak").AddComponent<LineRenderer>();
        visual.transform.SetParent(transform, false);
        visual.sharedMaterial = visualMaterial;
        visual.positionCount = 2;
        visual.useWorldSpace = true;
        visual.widthMultiplier = 0.003f;
        visual.shadowCastingMode = ShadowCastingMode.Off;
        visual.receiveShadows = false;
        visual.enabled = false;
        return visual;
    }

    private void OnDestroy()
    {
        if (Flights.TryGetValue(gameObject.scene, out var flight) && flight == this)
            Flights.Remove(gameObject.scene);
        if (visualMaterial != null)
            Destroy(visualMaterial);
    }
}
