using System;
using System.Collections;
using UnityEngine;
namespace CQB.Training
{
    public enum TrainingState { Ready, Countdown, Running, Finished }
    [DisallowMultipleComponent]
    public sealed class TrainingSessionController : MonoBehaviour
    {
        [Min(1)] public float durationSeconds = 60f;
        [Min(0)] public int countdownSeconds = 3;
        public TrainingTarget[] targets = Array.Empty<TrainingTarget>();
        public Vector3 areaCenter;
        public Vector3 areaSize;
        public bool timedTargetMode;
        [SerializeField] private TrainingSpawnArea randomSpawnArea;
        [Min(0.1f)] public float minimumDelay = 1f;
        [Min(0.1f)] public float maximumDelay = 3f;
        [Min(0.5f)] public float targetVisibleSeconds = 6f;
        public float LastResponseSeconds { get; private set; }
        public float AverageResponseSeconds => Data.Hits == 0 ? 0 : responseTotal / Data.Hits;
        public int MissedAppearances { get; private set; }
        private float responseTotal;
        private TrainingTarget visibleTarget;
        private TrainingTarget previousTarget;
        private double appearedAt;
        private double nextAppearance;
        public TrainingState State { get; private set; }
        internal uint Revision { get; private set; }
        public TrainingSessionData Data { get; } = new TrainingSessionData();
        public int Countdown { get; private set; }
        public string FinishReason { get; private set; } = "";
        public float ElapsedSeconds { get; private set; }
        public float RemainingSeconds => Mathf.Max(0, durationSeconds - ElapsedSeconds);
        public event Action Changed;
        public System.Collections.Generic.IReadOnlyList<TrainingTarget> ActiveTargets { get; private set; }
            = Array.Empty<TrainingTarget>();
        private Coroutine routine;
        private double startedAt;
        private void Awake() => ResetSession();
        private void OnDisable()
        {
            if (routine != null) StopCoroutine(routine);
            routine = null;
            if (State == TrainingState.Running) Finish("Oturum durduruldu");
            else if (State == TrainingState.Countdown) ResetSession();
        }
        public void BeginSession()
        {
            if (State == TrainingState.Running || State == TrainingState.Countdown || !isActiveAndEnabled) return;
            ResetSession();
            if (Data.TotalTargets == 0) { FinishReason = "Hedef atanmamis"; Changed?.Invoke(); return; }
            State = TrainingState.Countdown;
            Countdown = Mathf.Max(0, countdownSeconds);
            Changed?.Invoke();
            routine = StartCoroutine(RunSession());
        }
        private IEnumerator RunSession()
        {
            var second = new WaitForSeconds(1);
            while (Countdown > 0) { yield return second; Countdown--; Changed?.Invoke(); }
            startedAt = Time.timeAsDouble;
            State = TrainingState.Running;
            if (timedTargetMode) ScheduleAppearance();
            Changed?.Invoke();
            var tick = new WaitForSeconds(0.1f);
            while (State == TrainingState.Running)
            {
                UpdateElapsed();
                if (ElapsedSeconds >= durationSeconds) { Finish("Sure doldu"); break; }
                if (timedTargetMode) UpdateAppearance();
                Changed?.Invoke();
                yield return tick;
            }
            routine = null;
        }
        public void EndSession()
        {
            if (State == TrainingState.Countdown) ResetSession();
            else if (State == TrainingState.Running) Finish("Kullanici bitirdi");
        }
        public void ResetSession()
        {
            Revision++;
            if (routine != null) StopCoroutine(routine);
            routine = null;
            var ids = new System.Collections.Generic.List<int>();
            var randomTarget = randomSpawnArea != null ? randomSpawnArea.Target : null;
            if (randomTarget != null) randomTarget.CompleteTarget();
            ActiveTargets = timedTargetMode && randomTarget != null ? new[] { randomTarget } : targets;
            foreach (var target in targets)
            {
                if (target == null) continue;
                if (timedTargetMode) target.CompleteTarget();
                else target.ResetTarget();
            }
            foreach (var target in ActiveTargets)
            {
                if (target == null) continue;
                target.session = this;
                ids.Add(target.GetInstanceID());
            }
            visibleTarget = previousTarget = null;
            responseTotal = LastResponseSeconds = 0;
            MissedAppearances = 0;
            Data.Reset(ids); State = TrainingState.Ready; ElapsedSeconds = 0; Countdown = 0; FinishReason = "";
            Changed?.Invoke();
        }
        public bool RecordShot(Vector3 origin, TrainingTarget target)
        {
            if (State != TrainingState.Running || !new Bounds(areaCenter, areaSize).Contains(origin)) return false;
            UpdateElapsed();
            if (ElapsedSeconds >= durationSeconds) { Finish("Sure doldu"); return false; }
            bool eligible = target != null && target.session == this && target.gameObject.activeInHierarchy
                && (!timedTargetMode || target == visibleTarget);
            bool hit = Data.RecordShot(eligible ? (int?)target.GetInstanceID() : null);
            if (hit)
            {
                target.CompleteTarget();
                if (timedTargetMode)
                {
                    LastResponseSeconds = Mathf.Max(0, (float)(Time.timeAsDouble - appearedAt));
                    responseTotal += LastResponseSeconds;
                    visibleTarget = null;
                    ScheduleAppearance();
                }
            }
            if (!timedTargetMode && Data.TotalTargets > 0 && Data.CompletedTargets == Data.TotalTargets) Finish("Tum hedefler tamamlandi");
            else Changed?.Invoke();
            return hit;
        }
        private void UpdateElapsed() => ElapsedSeconds = Mathf.Clamp((float)(Time.timeAsDouble - startedAt), 0, durationSeconds);
        private void ScheduleAppearance()
        {
            float min = Mathf.Max(0.1f, minimumDelay);
            nextAppearance = Time.timeAsDouble + UnityEngine.Random.Range(min, Mathf.Max(min, maximumDelay));
        }
        private void UpdateAppearance()
        {
            if (visibleTarget != null)
            {
                if (Time.timeAsDouble - appearedAt < Mathf.Max(0.5f, targetVisibleSeconds)) return;
                visibleTarget.CompleteTarget();
                visibleTarget = null;
                MissedAppearances++;
                ScheduleAppearance();
                return;
            }
            if (Time.timeAsDouble < nextAppearance) return;
            if (randomSpawnArea != null && randomSpawnArea.Target != null)
            {
                if (randomSpawnArea.TryPlaceTarget()) ShowTarget(randomSpawnArea.Target);
                else ScheduleAppearance();
                return;
            }
            var candidates = new System.Collections.Generic.List<TrainingTarget>();
            foreach (var target in ActiveTargets)
                if (target != null && target != previousTarget && !candidates.Contains(target)) candidates.Add(target);
            if (candidates.Count == 0 && previousTarget != null) candidates.Add(previousTarget);
            if (candidates.Count == 0) { Finish("Kullanilabilir hedef kalmadi"); return; }
            ShowTarget(candidates[UnityEngine.Random.Range(0, candidates.Count)]);
        }
        private void ShowTarget(TrainingTarget target)
        {
            visibleTarget = target;
            previousTarget = visibleTarget;
            Data.Reactivate(visibleTarget.GetInstanceID());
            visibleTarget.ResetTarget();
            // Starts after activation. This measures activation-to-hit, not eye tracking.
            appearedAt = Time.timeAsDouble;
        }
        private void Finish(string reason)
        {
            if (State == TrainingState.Running) UpdateElapsed();
            State = TrainingState.Finished; FinishReason = reason; Changed?.Invoke();
            if (timedTargetMode && visibleTarget != null) visibleTarget.CompleteTarget();
            visibleTarget = null;
        }
    }
}
