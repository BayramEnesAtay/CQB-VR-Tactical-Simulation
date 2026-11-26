using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using CQB.Training;

public static class ValidateTrainingRoom
{
    public static async Task<object> Run()
    {
        if (!UnityEditor.EditorApplication.isPlaying) throw new Exception("Run in Play Mode.");
        var checks = new List<string>();
        Action<bool,string> check = (ok,name) => { if(!ok) throw new Exception("FAIL: "+name); checks.Add(name); };
        var data = new TrainingSessionData();
        data.Reset(new[]{1,2,2});
        check(data.TotalTargets==2 && data.Accuracy==0,"Unique target registration and zero-shot accuracy");
        check(!data.RecordShot(null) && !data.RecordShot(99),"Miss and foreign target do not score");
        check(data.RecordShot(1) && !data.RecordShot(1),"Repeated hit cannot complete a target twice");
        check(data.Shots==4 && data.Hits==1 && Mathf.Approximately(data.Accuracy,25),"Shot accuracy accounting");
        data.Reset(new[]{3});check(data.Shots==0 && data.CompletedTargets==0,"Ledger reset");
        var session=UnityEngine.Object.FindFirstObjectByType<TrainingSessionController>();
        var panel=UnityEngine.Object.FindFirstObjectByType<TrainingSessionPanel>();
        var room=GameObject.Find("--- TACTICAL_CQB_ROOM ---").transform;
        float oldDuration=session.durationSeconds;int oldCountdown=session.countdownSeconds;
        bool oldTimedMode = session.timedTargetMode;
        session.timedTargetMode = false;
        var probe=new GameObject("Training_Validation_Probe");
        GameObject blocker=null;
        try
        {
            check(Mathf.Abs(room.Find("Wall_East").position.x-room.Find("Wall_West").position.x-20)<0.01f,"20 metre room width");
            check(Mathf.Abs(room.Find("Wall_North").position.z-room.Find("Wall_South_OverDoor").position.z-25)<0.01f,"25 metre room depth");
            check(Mathf.Abs((room.Find("Wall_East").position.x+room.Find("Wall_West").position.x)/2-room.Find("Wall_South_OverDoor").position.x)<0.01f,"Door centered on room");
            var floor=room.Find("CQB_Floor").GetComponent<BoxCollider>();int supported=0;
            for(int x=0;x<5;x++)for(int z=0;z<5;z++)
            { RaycastHit h;var p=new Vector3(session.areaCenter.x-9+x*4.5f,2,session.areaCenter.z-11+z*5.5f);if(floor.Raycast(new Ray(p,Vector3.down),out h,4))supported++; }
            check(supported==25,"Floor support on 25 samples");
            float entry=room.Find("Wall_South_OverDoor").position.z;
            var a=new Vector3(session.areaCenter.x,0.45f,entry-0.8f);var b=a+Vector3.up;
            check(Physics.CapsuleCastAll(a,b,0.4f,Vector3.forward,1.8f,~0,QueryTriggerInteraction.Ignore).Length==0,"80 cm capsule door clearance");
            session.ResetSession();session.countdownSeconds=0;
            panel.startButton.onClick.Invoke();
            check(session.State==TrainingState.Running,"UI Start starts session");
            session.RecordShot(Vector3.zero,session.targets[0]);
            check(session.Data.Shots==0,"Shots outside room excluded");
            var reporter=probe.AddComponent<TrainingShotReporter>();reporter.session=session;
            probe.transform.position=new Vector3(session.areaCenter.x-5,1.6f,entry+4);
            var aim=session.targets[0].GetComponent<Collider>().bounds.center+Vector3.up*0.3f;
            probe.transform.rotation=Quaternion.LookRotation(aim-probe.transform.position);
            blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);blocker.name="Validation_Blocker";
            blocker.transform.position=Vector3.Lerp(probe.transform.position,aim,0.3f);blocker.transform.localScale=Vector3.one;
            Physics.SyncTransforms();
            var hit=WeaponShotResolver.Fire(reporter,probe.transform,100,reporter);
            check(hit==blocker.GetComponent<Collider>() && session.Data.Shots==1 && session.Data.Hits==0,"Solid cover blocks hitscan and records miss");
            UnityEngine.Object.DestroyImmediate(blocker);blocker=null;Physics.SyncTransforms();
            hit=WeaponShotResolver.Fire(reporter,probe.transform,100,reporter);
            check(hit!=null && session.Data.Hits==1 && !session.targets[0].gameObject.activeSelf,"Visible target hit completes once");
            foreach(var target in session.targets) if(target.gameObject.activeSelf) session.RecordShot(probe.transform.position,target);
            check(session.State==TrainingState.Finished && session.Data.CompletedTargets==4,"All targets complete session");
            int shots=session.Data.Shots;session.RecordShot(probe.transform.position,null);
            check(session.Data.Shots==shots,"Finished result is frozen");
            panel.resetButton.onClick.Invoke();
            check(session.State==TrainingState.Ready && session.Data.Shots==0 && Array.TrueForAll(session.targets,t=>t.gameObject.activeSelf),"UI reset restores all targets and stats");
            session.countdownSeconds=1;session.BeginSession();session.EndSession();
            check(session.State==TrainingState.Ready,"Countdown can be cancelled");
            session.countdownSeconds=0;session.durationSeconds=0.15f;session.BeginSession();
            int frame=Time.frameCount;
            var deadline=DateTime.UtcNow.AddSeconds(10);
            while(session.State==TrainingState.Running && DateTime.UtcNow<deadline)
                await Task.Delay(100);
            check(Time.frameCount>frame,"Play Mode is advancing");
            check(session.State==TrainingState.Finished && session.FinishReason=="Sure doldu","Timer expiry ends session");
            session.ResetSession();session.durationSeconds=60;panel.startButton.onClick.Invoke();panel.endButton.onClick.Invoke();
            check(session.State==TrainingState.Finished,"UI End finishes session");
            var grab=probe.AddComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
            using(var trigger=new HeldWeaponTrigger(grab)) check(!trigger.Pressed,"Unheld weapon cannot fire");
            check(panel.metricsText.text.Contains("Atis"),"Result panel receives state events");
            return new {passed=checks.Count,checks};
        }
        finally
        {
            session.durationSeconds=oldDuration;session.countdownSeconds=oldCountdown;session.timedTargetMode=oldTimedMode;session.ResetSession();
            if(blocker!=null) UnityEngine.Object.DestroyImmediate(blocker);
            UnityEngine.Object.DestroyImmediate(probe);
        }
    }
}
