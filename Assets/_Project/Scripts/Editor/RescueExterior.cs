using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using System.IO;

// Editor-only, authored for the dimensions of RescueGarden.json.
public static class RescueExterior
{
    const string Base = "Assets/_Project/";
    const string Target = Base+"Scenes/RescueGarden.unity";
    const string PalettePath = Base+"Materials/RescuePalette.mat";
    static readonly List<Vector3> vertices = new();
    static readonly List<Vector2> uv = new();
    static readonly List<int> indices = new();
    static readonly List<string> palette = new();
    static Material paint;
    static Transform Node(string name, Transform parent, float x=0,float y=0,float z=0)
    {
        var t=new GameObject(name).transform;
        t.SetParent(parent,false);
        t.localPosition=new Vector3(x,y,z);
        return t;
    }

    static void Shape(PrimitiveType kind,string hex, Vector3 pos, Vector3 size,Quaternion rotation)
    {
        var src=Resources.GetBuiltinResource<Mesh>(kind+".fbx");
        int slot=palette.IndexOf(hex);
        if(slot<0){slot=palette.Count; palette.Add(hex);}
        var matrix=Matrix4x4.TRS(pos,rotation,size);
        int offset=vertices.Count;
        foreach(var v in src.vertices)
        {
            vertices.Add(matrix.MultiplyPoint3x4(v));
            uv.Add(new Vector2((slot+.5f)/128,.5f));
        }
        foreach(int i in src.triangles) indices.Add(offset+i);
    }

    public static void Box(Transform root,string hex,float x,float y,float z,float w,float h,float d,float pitch=0,float yaw=0,float roll=0)
    {
        Shape(PrimitiveType.Cube,hex,new Vector3(x,y,z),new Vector3(w,h,d),Quaternion.Euler(pitch,yaw,roll));
    }
    public static void Wheel(Transform root,float x,float y,float z)
    {
        var rot=Quaternion.Euler(0,0,90);
        Shape(PrimitiveType.Cylinder,"1C2125",new Vector3(x,y,z),new Vector3(.74f,.13f,.74f),rot);
        Shape(PrimitiveType.Cylinder,"879298",new Vector3(x,y,z),new Vector3(.46f,.14f,.46f),rot);
    }
    static void Solid(Transform t,float x,float y,float z,float w,float h,float d)
    {
        var c=t.gameObject.AddComponent<BoxCollider>();
        c.center=new Vector3(x,y,z);c.size=new Vector3(w,h,d);
    }
    static void Finish(Transform t)
    {
        var m=new Mesh{name=t.name};
        m.SetVertices(vertices);m.SetTriangles(indices,0);m.SetUVs(0,uv);
        m.RecalculateNormals();m.RecalculateTangents();
        t.gameObject.AddComponent<MeshFilter>().sharedMesh=m;
        var r=t.gameObject.AddComponent<MeshRenderer>();
        r.sharedMaterial=paint;
        r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        vertices.Clear();uv.Clear();indices.Clear();
    }
    static void Garden(Transform root)
    {
        var t=Node("Garden",root);
        // Flush collision plane extends the existing slab without overlapping its top.
        Box(t,"72804B",0,-.108f,0,32,.2f,30);
        Solid(t,0,-.1f,-11.525f,32,.2f,6.95f);
        Solid(t,0,-.1f,11.525f,32,.2f,6.95f);
        foreach(int side in new[]{-1,1})
        {
            Solid(t,13.245f*side,-.1f,0,5.51f,.2f,16.1f);
            Box(t,"657948",side*5.83f,.006f,-10.7f,9.45f,.012f,7.6f);
            Box(t,"D1C5AD",side*8,.52f,-14,13.6f,1.04f,.24f);
            Solid(t,side*8,.52f,-14,13.6f,1.04f,.24f);
            Box(t,"786B5B",side*8,1.07f,-14,13.7f,.08f,.31f);
            Box(t,"D1C5AD",side*15,.8f,0,.25f,1.6f,28.4f);
            Solid(t,side*15,.8f,0,.25f,1.6f,28.4f);
            Box(t,"B7A890",side*1.36f,.8f,-14,.4f,1.6f,.4f);
            Solid(t,side*1.36f,.8f,-14,.4f,1.6f,.4f);
            Box(t,"FFE3A3",side*1.36f,1.68f,-14,.29f,.16f,.29f);
        }
        Box(t,"D1C5AD",0,.8f,14,30,1.6f,.25f);
        Solid(t,0,.8f,14,30,1.6f,.25f);
        for(int i=0;i<11;i++) Box(t,"B7AC98",0,.008f,-7.27f-.735f*i,2.13f,.016f,.707f);
        Finish(t);

        t=Node("Street",root);
        Box(t,"41464B",0,-.105f,-20,58,.2f,10);
        Solid(t,0,-.1f,-20,58,.2f,10);
        Box(t,"A9A69C",0,0,-15.65f,58,.02f,1.3f);
        Box(t,"A9A69C",0,0,-24,58,.02f,2);
        for(int i=-9;i<=9;i++)Box(t,"D6D4C0",3*i,0,-20,1.55f,.01f,.11f);
        Finish(t);
        t=Node("Neighbourhood",root);
        for(int i=-2;i<=2;i++)
        {
            float x=11*i, h=i%2==0?5.9f:3.5f;
            Box(t,i%2==0?"C6B79F":"AE9583",x,h/2,-29,10,h,8);
            Box(t,"554646",x,h,-29,10.5f,.32f,8.6f);
            for(int row=0;row<h-2;row+=3)
                for(int col=-3;col<=3;col+=3)
                    Box(t,col==0?"F6CD91":"374958",x+col,row+1.65f,-24.95f,1.65f,1.35f,.12f);
        }
        Solid(t,0,2,-25,58,4,.2f);
        foreach(int side in new[]{-1,1}) Solid(t,side*15,1,-19.5f,.2f,2,11);
        Finish(t);
        t=Node("Canopy",root);
        foreach(int side in new[]{-1,1})
        foreach(int z in new[]{-10,1,10})
        {
            float x=side*(z==-10?8:12);
            Box(t,"614C3D",x,1.6f,z,.34f,3.2f,.34f);
            Solid(t,x,1.6f,z,.36f,3.2f,.36f);
            for(int k=-1;k<=1;k++)
                Shape(PrimitiveType.Sphere,k==0?"526F39":"405D37",new Vector3(x+k,4-Mathf.Abs(k)*.8f,z+k*.45f),new Vector3(2.7f,3,2.5f),Quaternion.identity);
        }
        Finish(t);
        t=Node("House trim",root);
        Box(t,"544E49",0,2.94f,0,17.45f,.28f,14.3f);
        Box(t,"95715C",0,3.13f,0,17.15f,.12f,14);
        foreach(int side in new[]{-1,1})Box(t,"483C34",side*.60f,1.15f,-6.86f,.1f,2.3f,.12f);
        Box(t,"483C34",0,2.35f,-6.86f,1.3f,.1f,.12f);
        Box(t,"544E49",0,2.56f,-7.35f,2.55f,.12f,1.35f);
        Finish(t);
    }

    public static void Build()
    {
        if(!Application.isBatchMode || File.Exists(Target) || File.Exists(PalettePath))
            throw new InvalidOperationException("Batch only. Output paths must be unused.");
        var scene=EditorSceneManager.OpenScene(Base+"Scenes/HostageRescue_Scene.unity");
        var gen=GameObject.Find("FloorPlan_Root").GetComponent<FloorPlanGenerator>();
        gen.sceneJson=AssetDatabase.LoadAssetAtPath<TextAsset>(Base+"FloorPlans/RescueGarden.json");
        gen.BuildScene();
        var xr=UnityEngine.Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
        xr.transform.position=new Vector3(-3,.04f,-15.6f);
        PrefabUtility.RecordPrefabInstancePropertyModifications(xr.transform);
        var root=Node("Environment_Root",null);
        Node("PlayerSpawn",root,-3,.04f,-15.6f);
        Node("RescueZoneAnchor",root,3,.04f,-15.6f);
        paint=new Material(Shader.Find("Universal Render Pipeline/Lit"));
        paint.SetFloat("_Smoothness",.18f);
        Garden(root);
        foreach(bool medical in new[]{false,true})
        {
            var car=Node(medical?"Ambulance_Blockout":"Police_Blockout",root,medical?6:-6,0,-17.6f);
            car.localRotation=Quaternion.Euler(0,90,0);
            RescueVehicles.Build(car,medical);
            Solid(car,0,1,0,medical?2.1f:1.95f,2,medical?5.6f:4.8f);
            Finish(car);
        }
        var atlas=new Texture2D(128,1,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,name="Exterior swatches"};
        for(int i=0;i<palette.Count;i++)
        {
            if(!ColorUtility.TryParseHtmlString("#"+palette[i],out var c))throw new Exception(palette[i]);
            atlas.SetPixel(i,0,c);
        }
        atlas.Apply();
        AssetDatabase.CreateAsset(paint,PalettePath);
        AssetDatabase.AddObjectToAsset(atlas,paint);
        paint.SetTexture("_BaseMap",atlas);
        paint.SetTexture("_MainTex",atlas);
        EditorUtility.SetDirty(paint);
        AssetDatabase.SaveAssetIfDirty(paint);
        Physics.SyncTransforms();
        if(!EditorSceneManager.SaveScene(scene,Target,true))throw new IOException(Target);
        Debug.Log("RESCUE SAVED "+Target);
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        Validate();
    }

    public static void Validate()
    {
        if(!Application.isBatchMode) throw new InvalidOperationException("Batch only");
        EditorSceneManager.OpenScene(Target);
        var root=GameObject.Find("Environment_Root").transform;
        var xr=UnityEngine.Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>();
        if(Vector3.Distance(xr.transform.position,root.Find("PlayerSpawn").position)>.01f)
            throw new Exception("Incorrect XR spawn");
        xr.gameObject.SetActive(false);
        Physics.SyncTransforms();
        var route=new[]{new Vector3(-3,0,-15.6f),new Vector3(3,0,-15.6f),
            new Vector3(0,0,-15.6f),new Vector3(0,0,-4),new Vector3(-4,0,-4)};
        for(int i=1;i<route.Length;i++)
        {
            var delta=route[i]-route[i-1];
            if(Physics.CapsuleCast(route[i-1]+Vector3.up*.4f,route[i-1]+Vector3.up*1.45f,
                .35f,delta.normalized,out var hit,delta.magnitude,~0,QueryTriggerInteraction.Ignore))
                throw new Exception("Obstruction: "+hit.collider.name);
        }
        var meshes=root.GetComponentsInChildren<MeshFilter>();
        int triangles=0;
        foreach(var mf in meshes)
        {
            var mat=mf.GetComponent<Renderer>().sharedMaterial;
            if(!mat || !mat.GetTexture("_BaseMap") || !mf.sharedMesh) throw new Exception(mf.name);
            triangles+=mf.sharedMesh.triangles.Length/3;
        }
        if(meshes.Length!=7) throw new Exception("Incomplete environment");
        Debug.Log($"RESCUE PASS: XR, route, materials, {meshes.Length} meshes, {triangles} exterior triangles");
    }
}
