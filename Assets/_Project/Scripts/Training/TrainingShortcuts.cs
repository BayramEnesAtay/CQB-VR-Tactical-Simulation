using UnityEngine;
using UnityEngine.InputSystem;

namespace CQB.Training
{
    public sealed class TrainingShortcuts : MonoBehaviour
    {
        public TrainingSessionController session;
        private InputAction start;
        private InputAction end;
        private void OnEnable()
        {
            start = new InputAction("Start training", InputActionType.Button, "<XRController>{RightHand}/primary2DAxisClick");
            end = new InputAction("End training", InputActionType.Button, "<XRController>{LeftHand}/secondaryButton", "hold(duration=1)");
            start.performed += StartSession;
            end.performed += EndSession;
            start.Enable(); end.Enable();
        }
        private void StartSession(InputAction.CallbackContext context) { if (session != null) session.BeginSession(); }
        private void EndSession(InputAction.CallbackContext context) { if (session != null) session.EndSession(); }
        private void OnDisable()
        {
            if (start != null) { start.performed -= StartSession; start.Dispose(); start = null; }
            if (end != null) { end.performed -= EndSession; end.Dispose(); end = null; }
        }
    }
}
