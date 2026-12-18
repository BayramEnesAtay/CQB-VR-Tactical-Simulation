using System;
using System.Threading.Tasks;
using UnityEngine;
public static class ValidateRailHits
{
    public static async Task<object> Run()
    {
        if(!UnityEditor.EditorApplication.isPlaying)throw new Exception("Run in Play Mode");
        var targets=GameObject.Find("--- RAIL_TARGETS ---").GetComponentsInChildren<RailTargetInteractable>();
        var probe=new GameObject("RailHit_ValidationProbe");
        GameObject blocker=null;
        int checks=0;
        try
        {
            foreach(var target in targets)
            {
                var marks=target.hitMarks;marks.ClearMarks();
                var board=marks.GetComponent<Collider>();
                if(board==null)throw new Exception("Target board collider missing on "+target.name);
                var point=board.bounds.center+Vector3.up*0.1f;
                probe.transform.position=point+Vector3.left*0.7f;
                probe.transform.rotation=Quaternion.LookRotation(Vector3.right);
                Physics.SyncTransforms();
                var rest=target.donusPivot.localRotation;
                RaycastHit expected;
                if(!board.Raycast(new Ray(probe.transform.position,Vector3.right),out expected,2))throw new Exception("Reference ray missed board");
                var hit=WeaponShotResolver.Fire(probe.transform,probe.transform,2,null);
                if(hit!=board||marks.MarkCount!=1)throw new Exception("Shot did not produce exactly one mark on "+target.name);
                checks++;
                var surface=marks.transform.Find("HitMarks");
                var center=surface.GetComponent<MeshFilter>().sharedMesh.vertices[0];
                if(Vector3.Distance(marks.transform.TransformPoint(center),expected.point+expected.normal*0.0015f)>0.001f)throw new Exception("Mark position mismatch");
                checks++;
                await Task.Delay(150);
                if(Quaternion.Angle(rest,target.donusPivot.localRotation)<0.01f)throw new Exception("Target did not sway");
                if(surface.parent!=board.transform)throw new Exception("Mark is not attached to board");
                checks++;
                int rendererCount=marks.GetComponentsInChildren<MeshRenderer>().Length;
                for(int i=0;i<80;i++)marks.AddMark(board.bounds.center,Vector3.left);
                if(marks.MarkCount!=marks.capacity||marks.GetComponentsInChildren<MeshRenderer>().Length!=rendererCount)
                    throw new Exception("Mark capacity or renderer budget exceeded");
                checks++;
                marks.ClearMarks();
                if(marks.MarkCount!=0)throw new Exception("Clear failed");
                checks++;
                marks.AddMark(new Vector3(float.NaN,0,0),Vector3.left);
                marks.AddMark(board.bounds.center,Vector3.zero);
                if(marks.MarkCount!=0)throw new Exception("Invalid hit data accepted");
                checks++;
                int originalCapacity=marks.capacity;
                marks.capacity=0;
                marks.AddMark(board.bounds.center,Vector3.left);
                if(marks.MarkCount!=1)throw new Exception("Runtime capacity change broke mesh");
                checks++;
                marks.capacity=999;
                for(int i=0;i<100;i++)marks.AddMark(board.bounds.center,Vector3.left);
                marks.capacity=originalCapacity;
                if(marks.MarkCount!=originalCapacity)throw new Exception("Allocated buffer exceeded");
                checks++;
                marks.ClearMarks();
                target.enabled=false;target.enabled=true;

                probe.transform.position=board.bounds.center+Vector3.left*0.7f;
                Physics.SyncTransforms();
                if(!WeaponProjectileFlight.Launch(probe.transform,probe.transform,2,60,null))
                    throw new Exception("Projectile did not launch");
                await Task.Delay(130);
                if(marks.MarkCount!=1)
                    throw new Exception("Projectile did not produce exactly one rail hit on "+target.name);
                marks.ClearMarks();
                target.enabled=false;target.enabled=true;
                checks++;
            }
            var first=targets[0];var centerPoint=first.hitMarks.GetComponent<Collider>().bounds.center;
            probe.transform.position=centerPoint+Vector3.left*0.7f;probe.transform.rotation=Quaternion.LookRotation(Vector3.right);
            blocker=GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.transform.position=centerPoint+Vector3.left*0.35f;blocker.transform.localScale=Vector3.one*0.2f;
            Physics.SyncTransforms();
            var stopped=WeaponShotResolver.Fire(probe.transform,probe.transform,2,null);
            if(stopped!=blocker.GetComponent<Collider>()||first.hitMarks.MarkCount!=0)throw new Exception("Blocker did not stop shot");
            checks++;
            if(WeaponShotResolver.Fire(null,probe.transform,2,null)!=null)throw new Exception("Null weapon accepted");
            checks++;
            if(WeaponShotResolver.Fire(probe.transform,null,2,null)!=null)throw new Exception("Null muzzle accepted");
            checks++;
            if(WeaponShotResolver.Fire(probe.transform,probe.transform,float.NaN,null)!=null)throw new Exception("Invalid range accepted");
            checks++;
            return new{passed=checks,targets=targets.Length};
        }
        finally
        {
            foreach(var target in targets){target.hitMarks.ClearMarks();target.enabled=false;target.enabled=true;}
            if(blocker!=null)UnityEngine.Object.DestroyImmediate(blocker);
            UnityEngine.Object.DestroyImmediate(probe);
        }
    }
}
