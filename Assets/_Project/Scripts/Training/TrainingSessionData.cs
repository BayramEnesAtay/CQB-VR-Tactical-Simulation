using System.Collections.Generic;
namespace CQB.Training
{
    public sealed class TrainingSessionData
    {
        private readonly HashSet<int> targets = new HashSet<int>();
        private readonly HashSet<int> completed = new HashSet<int>();
        public int Shots { get; private set; }
        public int Hits { get; private set; }
        public int CompletedTargets { get; private set; }
        public int TotalTargets => targets.Count;
        public float Accuracy => Shots == 0 ? 0f : 100f * Hits / Shots;
        public void Reset(IEnumerable<int> ids)
        {
            targets.Clear(); completed.Clear();
            foreach (int id in ids) targets.Add(id);
            Shots = Hits = 0;
            CompletedTargets = 0;
        }
        public bool RecordShot(int? id)
        {
            Shots++;
            if (!id.HasValue || !targets.Contains(id.Value) || !completed.Add(id.Value)) return false;
            Hits++; CompletedTargets++; return true;
        }
        public void Reactivate(int id) => completed.Remove(id);
    }
}
