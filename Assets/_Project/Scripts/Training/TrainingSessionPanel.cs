using TMPro;
using UnityEngine;
namespace CQB.Training
{
    public sealed class TrainingSessionPanel : MonoBehaviour
    {
        public TrainingSessionController session;
        public TMP_Text statusText;
        public TMP_Text metricsText;
        public TMP_Text hintText;
        public UnityEngine.UI.Button startButton;
        public UnityEngine.UI.Button endButton;
        public UnityEngine.UI.Button resetButton;
        private void OnEnable()
        {
            if (session == null) return;
            session.Changed += Refresh;
            startButton.onClick.AddListener(session.BeginSession);
            endButton.onClick.AddListener(session.EndSession);
            resetButton.onClick.AddListener(session.ResetSession);
            Refresh();
        }
        private void OnDisable()
        {
            if (session == null) return;
            session.Changed -= Refresh;
            startButton.onClick.RemoveListener(session.BeginSession);
            endButton.onClick.RemoveListener(session.EndSession);
            resetButton.onClick.RemoveListener(session.ResetSession);
        }
        public void Refresh()
        {
            if (session == null) return;
            bool active = session.State == TrainingState.Countdown || session.State == TrainingState.Running;
            startButton.interactable = !active; endButton.interactable = active; resetButton.interactable = !active;
            statusText.text = session.State == TrainingState.Ready ? "HAZIR / ATIS EGITIMI" : session.State == TrainingState.Countdown ? $"BASLIYOR / {session.Countdown}" : session.State == TrainingState.Running ? "EGITIM DEVAM EDIYOR" : "OTURUM SONUCU";
            var d = session.Data;
            if (hintText != null) hintText.text = $"X: Baslat / Y: 1 sn basili tut, bitir / {session.durationSeconds:0} sn";
            metricsText.text = $"Kalan sure       {session.RemainingSeconds:0.0} sn\nGecen sure       {session.ElapsedSeconds:0.0} sn\n\nAtis                    {d.Shots}\nIsabet                {d.Hits}\nIsabet orani      %{d.Accuracy:0.0}\nHedef                  {d.CompletedTargets} / {d.TotalTargets}\n\n{session.FinishReason}";
            if (session.timedTargetMode)
            {
                string response = d.Hits == 0 ? "—" : $"{session.AverageResponseSeconds:0.00} sn";
                string accuracy = d.Shots == 0 ? "—" : $"%{d.Accuracy:0.0}";
                string time = session.State == TrainingState.Finished ? $"Oturum suresi   {session.ElapsedSeconds:0.0} sn" : $"Kalan sure       {session.RemainingSeconds:0.0} sn";
                metricsText.text = $"{time}\n\nAtis sayisi        {d.Shots}\nIsabet orani     {accuracy}\nVurulan hedef   {d.CompletedTargets}\nKacan hedef      {session.MissedAppearances}\n\nOrt. isabet suresi  {response}\n\n{session.FinishReason}";
            }
        }
    }
}
