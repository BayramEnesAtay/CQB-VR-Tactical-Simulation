using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;

public static class ValidateVRFixes
{
    public static async Task<object> Run()
    {
        if (!UnityEditor.EditorApplication.isPlaying) throw new Exception("Run in Play Mode");
        int checks = 0;
        var origin = UnityEngine.Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
        var jump = UnityEngine.Object.FindFirstObjectByType<JumpProvider>();
        var savedInput = jump.jumpInput;
        var input = new XRInputButtonReader("ValidationJump", inputSourceMode: XRInputButtonReader.InputSourceMode.ManualValue);
        float initialY = origin.transform.position.y;
        try
        {
            foreach (var vignette in UnityEngine.Object.FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Locomotion.Comfort.TunnelingVignetteController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (vignette.gameObject.activeInHierarchy && vignette.enabled) throw new Exception("Vignette still active");
            checks++;
            if (jump.variableHeightJump || jump.inAirJumpCount != 0 || jump.unlimitedInAirJumps) throw new Exception("Jump settings incorrect");
            checks++;
            jump.jumpInput = input;
            var doorway = GameObject.Find("Wall_South_OverDoor").transform;
            var body = origin.GetComponent<CharacterController>();
            foreach (float testHeight in new[] { 1.6f, 1.8f, 1.9f })
            {
                var probe = new GameObject("DoorClearanceValidation");
                try
                {
                    probe.layer = 2;
                    probe.transform.position = new Vector3(doorway.position.x, 0, doorway.position.z - 0.8f);
                    var capsule = probe.AddComponent<CharacterController>();
                    capsule.radius = body.radius;
                    capsule.height = testHeight;
                    capsule.center = new Vector3(0, testHeight / 2 + body.skinWidth, 0);
                    capsule.skinWidth = body.skinWidth;
                    capsule.stepOffset = body.stepOffset;
                    Physics.SyncTransforms();
                    for (int i = 0; i < 20; i++) capsule.Move(Vector3.forward * 0.1f);
                    if (probe.transform.position.z < doorway.position.z + 0.9f) throw new Exception("Forward door clearance failed");
                    for (int i = 0; i < 20; i++) capsule.Move(Vector3.back * 0.1f);
                    if (probe.transform.position.z > doorway.position.z - 0.6f) throw new Exception("Reverse door clearance failed");
                    checks++;
                }
                finally { UnityEngine.Object.DestroyImmediate(probe); }
            }
            input.QueueManualState(true, 1);
            float maximumY = initialY;
            bool sawAirborne = false;
            var deadline = DateTime.UtcNow.AddSeconds(2.5);
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(25);
                maximumY = Mathf.Max(maximumY, origin.transform.position.y);
                if (origin.transform.position.y > initialY + 0.15f)
                {
                    sawAirborne = true;
                    if (jump.CanJump()) throw new Exception("Jump still allowed in air");
                }
            }
            if (!sawAirborne) throw new Exception("No jump observed");
            checks++;
            if (maximumY > initialY + 2f || Mathf.Abs(origin.transform.position.y - initialY) > 0.12f)
                throw new Exception("Held button floats or retriggers");
            checks++;
            input.QueueManualState(false, 0);
            await Task.Delay(120);
            input.QueueManualState(true, 1);
            await Task.Delay(200);
            if (origin.transform.position.y < initialY + 0.05f) throw new Exception("Jump did not reset after landing");
            checks++;
            input.QueueManualState(false, 0);
            await Task.Delay(1500);
            foreach (var sound in UnityEngine.Object.FindObjectsByType<WeaponAudio>(FindObjectsSortMode.None))
            {
                bool first = sound.PlayShot();
                bool second = sound.PlayShot();
                int playing = 0;
                foreach (var source in sound.GetComponentsInChildren<AudioSource>()) if (source.isPlaying) playing++;
                if (!first || !second || playing < 2) throw new Exception("Overlapping audio failed on " + sound.name);
                checks++;
                int sources = sound.GetComponentsInChildren<AudioSource>().Length;
                for (int i = 0; i < 100; i++) sound.PlayShot();
                if (sound.GetComponentsInChildren<AudioSource>().Length != sources || sources > 33)
                    throw new Exception("Audio pool grew without bounds");
                checks++;
                foreach (var source in sound.GetComponentsInChildren<AudioSource>()) source.Stop();
                var grab = sound.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
                for (int i = 0; i < grab.activated.GetPersistentEventCount(); i++)
                    if (grab.activated.GetPersistentMethodName(i) == "Play") throw new Exception("Legacy audio trigger still wired");
                checks++;
            }
            return new { passed = checks, jumpRise = maximumY - initialY };
        }
        finally { jump.jumpInput = savedInput; }
    }
}
