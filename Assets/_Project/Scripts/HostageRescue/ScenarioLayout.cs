using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace CQB.Rescue
{
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class ScenarioLayout : MonoBehaviour
    {
        [Serializable]
        public sealed class Route
        {
            public Transform start;
            public Transform patrol;
        }

        public readonly struct Selection
        {
            public readonly int Seed;
            public readonly string Hostage, Primary, Optional;
            public Selection(int seed, string hostage, string primary, string optional)
            {
                Seed = seed;
                Hostage = hostage;
                Primary = primary;
                Optional = optional;
            }
            public bool SamePoints(Selection other) => Hostage == other.Hostage && Primary == other.Primary && Optional == other.Optional;
        }

        public EnemyScenarioActor primary, optional;
        public Transform[] hostageStarts = Array.Empty<Transform>();
        public Route[] routes = Array.Empty<Route>();
        [SerializeField, Min(0)] int initialSeed;
        [SerializeField, Min(0.1f)] float separation = 1.2f;
        [SerializeField, Min(0.1f)] float doorClearance = 1.45f;
        [SerializeField, Min(0.01f)] float sampleTolerance = 0.2f;
        [SerializeField, Min(0.1f)] float radius = 0.28f;
        [SerializeField, Min(0.5f)] float height = 1.75f;
        public Selection Current { get; private set; }
        public bool Ready { get; private set; }
        public const int MaxSeed = 999999;
        static string reloadPath;
        static int reloadSeed;
        int requested;
        MissionController mission;
        Transform hostage;
        RescueDoor[] doors;
        readonly List<Layout> candidates = new();
        readonly Collider[] overlaps = new Collider[32];

        readonly struct Layout
        {
            public readonly Transform Hostage;
            public readonly Route First, Second;
            public Layout(Transform hostage, Route first, Route second)
            {
                Hostage = hostage;
                First = first;
                Second = second;
            }
            public Selection Describe(int seed) => new(seed, Hostage.name, First.start.name, Second?.start.name);
        }

        public static void RequestReload(string path, int seed)
        {
            reloadPath = path;
            reloadSeed = seed;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetReload() => reloadPath = null;

        void Awake()
        {
            mission = GetComponent<MissionController>();
            hostage = mission.zone.hostage.transform;
            requested = reloadPath == gameObject.scene.path ? reloadSeed : initialSeed;
            reloadPath = null;
        }

        void Start()
        {
            Rebuild();
            Apply(requested);
        }

        public void Rebuild()
        {
            candidates.Clear();
            if (!primary || !optional || primary == optional || !hostage || !primary.marker ||
                !hostage.TryGetComponent<NavMeshAgent>(out _) || !optional.TryGetComponent<NavMeshAgent>(out _) ||
                !primary.TryGetComponent<NavMeshAgent>(out _)) return;
            doors = GetComponentsInScene<RescueDoor>();
            var ids = new HashSet<string>();
            var validRoutes = new List<Route>();
            var path = new NavMeshPath();
            foreach (var route in routes)
            {
                if (route == null || !Clear(route.start) || !Clear(route.patrol) || !Separate(route.start, route.patrol) ||
                    !NavMesh.CalculatePath(route.start.position, route.patrol.position, NavMesh.AllAreas, path) ||
                    path.status != NavMeshPathStatus.PathComplete || !ids.Add(route.start.name)) continue;
                validRoutes.Add(route);
            }
            foreach (var point in hostageStarts)
            {
                if (!Clear(point) || !ids.Add(point.name)) continue;
                foreach (var first in validRoutes)
                {
                    if (!Separate(point, first.start) || !Separate(point, first.patrol)) continue;
                    candidates.Add(new Layout(point, first, null));
                    foreach (var second in validRoutes)
                    {
                        if (!Separate(point, second.start) || !Separate(point, second.patrol) ||
                            !Separate(first.start, second.start) || !Separate(first.patrol, second.patrol) ||
                            !Separate(first.start, second.patrol) || !Separate(first.patrol, second.start)) continue;
                        candidates.Add(new Layout(point, first, second));
                    }
                }
            }
        }

        T[] GetComponentsInScene<T>() where T : Component
        {
            var list = new List<T>();
            foreach (var root in gameObject.scene.GetRootGameObjects()) list.AddRange(root.GetComponentsInChildren<T>(true));
            return list.ToArray();
        }

        bool Separate(Transform a, Transform b) => (a.position - b.position).sqrMagnitude >= separation * separation;

        bool Clear(Transform point)
        {
            if (!point || point.gameObject.scene != gameObject.scene || !point.gameObject.activeInHierarchy ||
                !NavMesh.SamplePosition(point.position, out var floor, sampleTolerance, NavMesh.AllAreas)) return false;
            foreach (var door in doors)
                if (Vector3.ProjectOnPlane(point.position - door.transform.position, Vector3.up).sqrMagnitude < doorClearance * doorClearance) return false;
            var lower = floor.position + Vector3.up * (radius + 0.06f);
            var upper = floor.position + Vector3.up * (height - radius);
            int count = Physics.OverlapCapsuleNonAlloc(lower, upper, radius, overlaps, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count >= overlaps.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var t = overlaps[i].transform;
                if (!t.IsChildOf(hostage) && !t.IsChildOf(primary.transform) && !t.IsChildOf(optional.transform)) return false;
            }
            return true;
        }

        int Index(int seed)
        {
            if (seed <= 0 || seed > MaxSeed || candidates.Count == 0) return -1;
            // A local, repeatable selection independent of Unity engine random state.
            return new System.Random(seed).Next(candidates.Count);
        }

        public Selection Preview(int seed)
        {
            int index = Index(seed);
            return index < 0 ? new Selection(0, "H0", "N0", null) : candidates[index].Describe(seed);
        }

        public int NextSeed()
        {
            if (candidates.Count == 0) return Current.Seed;
            int start = (int)(DateTime.UtcNow.Ticks % MaxSeed);
            for (int i = 0; i < 128; i++)
            {
                int seed = (start + i) % MaxSeed + 1;
                if (!Preview(seed).SamePoints(Current)) return seed;
            }
            return 0;
        }

        public bool ApplySeed(int seed)
        {
            if (!mission) mission = GetComponent<MissionController>();
            if (!hostage && mission && mission.zone && mission.zone.hostage)
                hostage = mission.zone.hostage.transform;
            if (candidates.Count == 0) Rebuild();
            if (optional) optional.gameObject.SetActive(false);
            requested = seed;
            Apply(seed);
            return Ready;
        }

        void Apply(int seed)
        {
            int index = Index(seed);
            Current = Preview(seed);
            if (index >= 0)
            {
                var choice = candidates[index];
                var original = hostage.position;
                var home = primary.transform.position;
                var marker = primary.marker;
                if (!hostage.GetComponent<NavMeshAgent>().Warp(choice.Hostage.position) ||
                    !primary.PlaceAtStartPosition(choice.First.start.position, choice.First.patrol) ||
                    (choice.Second != null && !ActivateOptional(choice.Second)))
                {
                    optional.gameObject.SetActive(false);
                    hostage.GetComponent<NavMeshAgent>().Warp(original);
                    primary.PlaceAtStartPosition(home, marker);
                    Current = Preview(0);
                    Debug.LogWarning("Scenario placement failed. Restored default layout.", this);
                }
            }
            else if (seed != 0) Debug.LogWarning("No valid scenario. Using default layout.", this);
            if (mission) mission.Report.Layout = Current;
            Ready = true;
        }

        bool ActivateOptional(Route route)
        {
            optional.transform.position = route.start.position;
            optional.marker = route.patrol;
            optional.gameObject.SetActive(true);
            return optional.GetComponent<NavMeshAgent>().isOnNavMesh;
        }
    }
}
