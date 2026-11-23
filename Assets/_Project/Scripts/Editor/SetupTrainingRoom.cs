using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using TMPro;
using CQB.Training;

public static class SetupTrainingRoom
{
    const string MeshFolder = "Assets/_Project/Meshes/CQB_MatchedSurfaces";
    static Transform room;
    static Material wallMaterial;
    static TMP_FontAsset font;
    static float cx = -13.835f;
    static float front;

    public static object Apply()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/_Project/Scenes/TirShootingRange_Scene.unity" || EditorApplication.isPlaying)
            throw new System.Exception("Open the shooting range in Edit Mode.");
        if (GameObject.Find("CQB_TrainingSession") != null) throw new System.Exception("Training room is already installed.");
        room = GameObject.Find("--- TACTICAL_CQB_ROOM ---").transform;
        front = room.Find("Wall_South_OverDoor").position.z;
        wallMaterial = room.Find("Wall_North").GetComponent<Renderer>().sharedMaterial;
        font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        if (font == null) throw new System.Exception("TMP font missing.");
        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Configure CQB training room");

        Set("CQB_Floor", new Vector3(cx,-0.1f,front+12.5f),new Vector3(20.25f,0.2f,25.25f));
        Set("CQB_Ceiling",new Vector3(cx,3.35f,front+12.5f),new Vector3(20.25f,0.2f,25.25f));
        Set("Wall_North",new Vector3(cx,1.625f,front+25),new Vector3(20,3.25f,0.25f));
        Set("Wall_West",new Vector3(cx-10,1.625f,front+12.5f),new Vector3(0.25f,3.25f,25));
        Set("Wall_East",new Vector3(cx+10,1.625f,front+12.5f),new Vector3(0.25f,3.25f,25));
        Set("Wall_South_Left",new Vector3(cx-5.45f,1.625f,front),new Vector3(9.1f,3.25f,0.25f));
        Set("Wall_South_Right",new Vector3(cx+5.45f,1.625f,front),new Vector3(9.1f,3.25f,0.25f));
        Set("Wall_South_OverDoor",new Vector3(cx,2.825f,front),new Vector3(1.8f,0.85f,0.25f));
        Set("Door_Frame_Post",new Vector3(cx-0.9f,1.2f,front),new Vector3(0.08f,2.4f,0.35f));
        Set("Door_Leaf_Open",new Vector3(cx-0.9f,1.2f,front+0.5f),new Vector3(0.06f,2.3f,0.9f));
        Set("Player_Cover_Barricade",new Vector3(cx,0.55f,front+5),new Vector3(2.4f,1.1f,0.4f));
        Set("Tactical_Partition_Wall",new Vector3(cx-5,0.5f,front+10),new Vector3(5,1,0.25f));
        Set("Partition_Top_Cap",new Vector3(cx-5,1.02f,front+10),new Vector3(5.1f,0.04f,0.29f));
        Set("CQB_Ceiling_Light_PlayerArea",new Vector3(cx,2.95f,front+7),Vector3.one);
        Set("CQB_Ceiling_Light_TargetArea",new Vector3(cx,2.95f,front+19),Vector3.one);
        foreach(var light in room.GetComponentsInChildren<Light>())
        {
            Undo.RecordObject(light,"Adjust existing room lighting");
            light.range=18; light.shadows=LightShadows.None; EditorUtility.SetDirty(light);
        }
        var covers = new GameObject("Training_Covers");
        Undo.RegisterCreatedObjectUndo(covers,"Create training covers");
        covers.transform.SetParent(room,false);
        Cover(covers.transform,"Mid_Right_Low",5,11,5,1.05f,0.5f);
        Cover(covers.transform,"Mid_Left_Return",-7.4f,12,0.3f,1.5f,3);
        Cover(covers.transform,"Far_Left_Low",-5,17,4,1.05f,0.5f);
        Cover(covers.transform,"Far_Right_Low",5,19,3,0.9f,0.35f);
        Cover(covers.transform,"Far_Right_Return",7.4f,20,0.3f,1.5f,2);
        Cover(covers.transform,"Rear_Center_Low",0,22,3,0.95f,0.5f);

        var targetRoot=room.Find("--- DUSMANLAR_VE_HEDEFLER ---");
        string[] names={"Tactical_Dummy_1","Tactical_Dummy_2","Tactical_Dummy_3","CQB_Tactical_Target_Board"};
        var positions=new[]{new Vector3(cx-5,1,front+12),new Vector3(cx+5,1,front+15),new Vector3(cx-4,1,front+21),new Vector3(cx,1.5f,front+23.5f)};
        var targets=new TrainingTarget[4];
        for(int i=0;i<names.Length;i++)
        {
            var target=targetRoot.Find(names[i]);
            Undo.RecordObject(target,"Place temporary training target"); target.position=positions[i];
            targets[i]=Undo.AddComponent<TrainingTarget>(target.gameObject);
        }
        var sessionGo=new GameObject("CQB_TrainingSession");
        Undo.RegisterCreatedObjectUndo(sessionGo,"Create session controller");
        sessionGo.transform.SetParent(room,false);
        var session=Undo.AddComponent<TrainingSessionController>(sessionGo);
        session.targets=targets; session.durationSeconds=60; session.countdownSeconds=3;
        session.areaCenter=new Vector3(cx,1.75f,front+12.5f);
        session.areaSize=new Vector3(19.75f,4,24.75f);
        foreach(var target in targets) { target.session=session; EditorUtility.SetDirty(target); }
        foreach(var weapon in Object.FindObjectsByType<AutomaticFire>(FindObjectsSortMode.None)) Connect(weapon.gameObject,session);
        foreach(var weapon in Object.FindObjectsByType<SilahScript>(FindObjectsSortMode.None)) Connect(weapon.gameObject,session);
        CreatePanel(session);
        // Refresh all architectural UVs after resizing; shared materials remain shared.
        foreach(var filter in room.GetComponentsInChildren<MeshFilter>())
        {
            if(AssetDatabase.GetAssetPath(filter.sharedMesh).StartsWith(MeshFolder+"/")) UpdateUV(filter);
        }
        EditorUtility.SetDirty(session);
        Physics.SyncTransforms();
        Undo.CollapseUndoOperations(group);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        return new { width=20,depth=25,targets=targets.Length,covers=6,saved=EditorSceneManager.SaveScene(scene) };
    }

    static void Set(string name,Vector3 position,Vector3 scale)
    {
        var t=room.Find(name); if(t==null) throw new System.Exception("Missing "+name);
        Undo.RecordObject(t,"Resize training room"); t.position=position; t.localScale=scale; EditorUtility.SetDirty(t);
    }
    static void Connect(GameObject weapon,TrainingSessionController session)
    {
        var reporter=weapon.GetComponent<TrainingShotReporter>();
        if(reporter==null) reporter=Undo.AddComponent<TrainingShotReporter>(weapon);
        reporter.session=session; EditorUtility.SetDirty(reporter);
    }
    static void Cover(Transform parent,string name,float x,float z,float width,float height,float depth)
    {
        var go=GameObject.CreatePrimitive(PrimitiveType.Cube); go.name="Cover_"+name;
        Undo.RegisterCreatedObjectUndo(go,"Add static cover");
        go.transform.SetParent(parent,false); go.transform.position=new Vector3(cx+x,height/2,front+z);
        go.transform.localScale=new Vector3(width,height,depth); go.isStatic=true;
        go.GetComponent<Renderer>().sharedMaterial=wallMaterial;
        var f=go.GetComponent<MeshFilter>();
        var mesh=Object.Instantiate(f.sharedMesh); mesh.name=go.name+"_MatchedUV";
        AssetDatabase.CreateAsset(mesh,MeshFolder+"/"+mesh.name+".asset"); f.sharedMesh=mesh;
    }
    static void UpdateUV(MeshFilter f)
    {
        var mesh=f.sharedMesh; Undo.RecordObject(mesh,"Keep surface texture scale");
        var vertices=mesh.vertices;var normals=mesh.normals;var uv=new Vector2[vertices.Length];
        bool ceiling=f.name=="CQB_Ceiling";
        bool wood=f.name=="CQB_Floor"||f.name=="Player_Cover_Barricade";
        for(int i=0;i<vertices.Length;i++)
        {
            var p=f.transform.TransformPoint(vertices[i]);var n=f.transform.TransformDirection(normals[i]);
            float ax=Mathf.Abs(n.x),ay=Mathf.Abs(n.y),az=Mathf.Abs(n.z);float density=wood?0.375f:0.35f;
            if(ceiling)uv[i]=new Vector2(p.x*0.56f,-p.z*0.6875f);
            else if(ay>=ax&&ay>=az)uv[i]=new Vector2(-p.x,-p.z)*density;
            else if(ax>=az)uv[i]=new Vector2(p.z,p.y)*density;
            else uv[i]=new Vector2(p.x,p.y)*density;
        }
        mesh.uv=uv;mesh.RecalculateTangents();EditorUtility.SetDirty(mesh);
    }
    static RectTransform Rect(string name,Transform parent,Vector2 size)
    {
        var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);
        var rect=go.GetComponent<RectTransform>();rect.sizeDelta=size;return rect;
    }
    static TMP_Text Text(string name,Transform parent,string content,float size,Color color)
    {
        var rect=Rect(name,parent,new Vector2(1080,60));
        var text=rect.gameObject.AddComponent<TextMeshProUGUI>();text.font=font;text.text=content;text.fontSize=size;
        text.color=color;text.raycastTarget=false;
        return text;
    }
    static UnityEngine.UI.Button Button(string name,Transform parent,string label,Color color)
    {
        var rect=Rect(name,parent,new Vector2(340,90));
        var image=rect.gameObject.AddComponent<UnityEngine.UI.Image>();image.color=color;
        var button=rect.gameObject.AddComponent<UnityEngine.UI.Button>();button.targetGraphic=image;
        var colors=button.colors;colors.disabledColor=new Color(0.28f,0.31f,0.35f);button.colors=colors;
        var text=Text("Label",rect,label,30,Color.white);text.alignment=TextAlignmentOptions.Center;
        var tr=text.rectTransform;tr.anchorMin=Vector2.zero;tr.anchorMax=Vector2.one;tr.sizeDelta=Vector2.zero;
        return button;
    }
    static void CreatePanel(TrainingSessionController session)
    {
        var rect=Rect("CQB_TrainingPanel",room,new Vector2(1200,900));
        Undo.RegisterCreatedObjectUndo(rect.gameObject,"Create VR session panel");
        rect.gameObject.SetActive(false);
        rect.position=new Vector3(cx+3.4f,1.65f,front+3.2f);rect.localScale=Vector3.one*0.0017f;
        var canvas=rect.gameObject.AddComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;canvas.worldCamera=Camera.main;
        rect.gameObject.AddComponent<UnityEngine.UI.CanvasScaler>();
        rect.gameObject.AddComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>();
        var background=rect.gameObject.AddComponent<UnityEngine.UI.Image>();background.color=new Color(0.035f,0.055f,0.08f,1);background.raycastTarget=false;
        var content=Rect("Content",rect,new Vector2(1080,800));
        var layout=content.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
        layout.spacing=18;layout.childControlHeight=false;layout.childControlWidth=true;layout.childForceExpandHeight=false;layout.childForceExpandWidth=true;
        Text("Title",content,"CQB / EGITIM KONTROLU",40,new Color(0.3f,0.85f,0.95f));
        var status=Text("Status",content,"HAZIR",32,Color.white);
        var metrics=Text("Metrics",content,"",30,new Color(0.85f,0.9f,0.95f));metrics.rectTransform.sizeDelta=new Vector2(1080,430);
        var row=Rect("Actions",content,new Vector2(1080,90));
        var buttons=row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();buttons.spacing=20;buttons.childControlHeight=true;buttons.childControlWidth=true;buttons.childForceExpandWidth=true;
        var start=Button("Start",row,"BASLAT",new Color(0.05f,0.4f,0.45f));
        var end=Button("End",row,"BITIR",new Color(0.55f,0.2f,0.18f));
        var reset=Button("Reset",row,"SIFIRLA",new Color(0.17f,0.25f,0.35f));
        var hint=Text("Hint",content,"",23,new Color(0.6f,0.72f,0.8f));
        var panel=rect.gameObject.AddComponent<TrainingSessionPanel>();panel.session=session;panel.statusText=status;panel.metricsText=metrics;panel.startButton=start;panel.endButton=end;panel.resetButton=reset;
        panel.hintText=hint;session.ResetSession();panel.Refresh();rect.gameObject.SetActive(true);
        Canvas.ForceUpdateCanvases();
    }
}
