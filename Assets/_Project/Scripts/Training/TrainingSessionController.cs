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
        public TrainingState State { get; private set; }
        public TrainingSessionData Data { get; } = new TrainingSessionData();
        public int Countdown { get; private set; }
        public string FinishReason { get; private set; } = "";
        public float ElapsedSeconds { get; private set; }
        public float RemainingSeconds => Mathf.Max(0, durationSeconds - ElapsedSeconds);
        public event Action Changed;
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
            Changed?.Invoke();
            var tick = new WaitForSeconds(0.1f);
            while (State == TrainingState.Running)
            {
                UpdateElapsed();
                if (ElapsedSeconds >= durationSeconds) { Finish("Sure doldu"); break; }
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
            if (routine != null) StopCoroutine(routine);
            routine = null;
            var ids = new System.Collections.Generic.List<int>();
            foreach (var target in targets)
            {
                if (target == null) continue;
                target.session = this; ids.Add(target.GetInstanceID()); target.ResetTarget();
            }
            Data.Reset(ids); State = TrainingState.Ready; ElapsedSeconds = 0; Countdown = 0; FinishReason = "";
            Changed?.Invoke();
        }
        public bool RecordShot(Vector3 origin, TrainingTarget target)
        {
            if (State != TrainingState.Running || !new Bounds(areaCenter, areaSize).Contains(origin)) return false;
            UpdateElapsed();
            if (ElapsedSeconds >= durationSeconds) { Finish("Sure doldu"); return false; }
            bool hit = Data.RecordShot(target != null && target.session == this ? (int?)target.GetInstanceID() : null);
            if (hit) target.CompleteTarget();
            if (Data.TotalTargets > 0 && Data.CompletedTargets == Data.TotalTargets) Finish("Tum hedefler tamamlandi");
            else Changed?.Invoke();
            return hit;
        }
        private void UpdateElapsed() => ElapsedSeconds = Mathf.Clamp((float)(Time.timeAsDouble - startedAt), 0, durationSeconds);
        private void Finish(string reason)
        {
            if (State == TrainingState.Running) UpdateElapsed();
            State = TrainingState.Finished; FinishReason = reason; Changed?.Invoke();
        }
    }
}
