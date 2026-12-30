using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using CQB.Rescue;
using CQB.Rescue.Coop;
using CQB.Training;

[DefaultExecutionOrder(-500)]
public sealed class TrainingMenu : MonoBehaviour
{
    const string Opening = "TrainingMenu";
    const string Range = "TirShootingRange_Scene";
    const string Rescue = "RescueEquipment";
    const float ResultSeconds = 3f;
    const float CountdownSeconds = 3f;
    const float FadeSeconds = 0.45f;
    enum Phase { Playing, Pause, Select, Confirm, Countdown, Result, Loading }
    Phase phase;
    Camera eye;
    MissionController mission;
    MissionReportPanel report;
    RectTransform panel;
    Text counter;
    Font font;
    bool opening, rescue, frozen, leaving, wasConnected;
    float deadline, previousScale;
    float resultEnd;
    bool previousAudio;
    // Preserve held equipment while blocking new world selections. UI rays stay active.
    readonly List<XRInteractionManager> managers = new();
    readonly XRSelectFilterDelegate retainGrip = new((hand, target) => hand.interactablesSelected.Contains(target));
    readonly List<Behaviour> suspended = new();
    readonly InputAction menu = new("Pause", InputActionType.Button, "<XRController>{LeftHand}/menuButton");
    public static bool Paused { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register()
    {
        SceneManager.sceneLoaded -= Attach;
        SceneManager.sceneLoaded += Attach;
        Paused = false;
    }

    static void Attach(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != Opening && scene.name != Range && scene.name != Rescue) return;
        var root = new GameObject("Training navigation");
        SceneManager.MoveGameObjectToScene(root,scene);
        root.AddComponent<TrainingMenu>();
        root.AddComponent<ControllerUse>();
    }

    IEnumerator Start()
    {
        while (!eye)
        {
            eye = Camera.main;
            if (!eye) yield return null;
        }
        Debug.Log($"Training navigation ready in {gameObject.scene.name}");
        opening = gameObject.scene.name == Opening;
        rescue = gameObject.scene.name == Rescue;
        mission = FindFirstObjectByType<MissionController>();
        if (mission) report = mission.GetComponent<MissionReportPanel>();
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        menu.AddBinding("<Keyboard>/escape");
        menu.performed += OnMenuPressed;
        menu.Enable();
        if (!opening && eye.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>() is { } origin)
            origin.gameObject.AddComponent<QuestHeightSetup>();
        if (opening)
        {
            var body = FindFirstObjectByType<VRAvatarController>(FindObjectsInactive.Include);
            if (body) body.gameObject.SetActive(false);
            CreateRoom();
            Draw(Phase.Select);
        }
    }

    void OnDestroy()
    {
        menu.performed -= OnMenuPressed;
        menu.Dispose();
        if (frozen) Freeze(false);
    }

    RescueWorldSync World => RescueWorldSync.Instance && RescueWorldSync.Instance.IsSpawned ? RescueWorldSync.Instance : null;
    float Clock => World ? World.NetworkManager.ServerTime.TimeAsFloat : Time.unscaledTime;
    bool Guest => World && !World.IsServer;

    bool requested;
    void OnMenuPressed(InputAction.CallbackContext context) => requested = true;

    void Update()
    {
        bool pressed = requested;
        requested = false;
        if (!eye || leaving || opening) return;
        var world = World;
        if (world)
        {
            wasConnected = true;
            Vector2 state = world.MenuState.Value;
            if (Guest && (int)phase != (int)state.x)
            {
                deadline = state.y;
                Draw((Phase)(int)state.x);
            }
        }
        else if (wasConnected && frozen && phase != Phase.Result)
        {
            wasConnected = false;
            Draw(Phase.Playing);
        }

        if (phase == Phase.Result && report) report.SetCovered(false);
        if (phase == Phase.Countdown || phase == Phase.Result)
        {
            float remaining = phase == Phase.Result ? resultEnd - Time.unscaledTime : deadline - Clock;
            if (counter) counter.text = Mathf.Clamp(Mathf.CeilToInt(remaining),1,3).ToString();
            if (remaining <= 0f)
            {
                if (phase == Phase.Result) Load(Range);
                else if (!Guest) SetPhase(Phase.Playing);
            }
            return;
        }

        if (!pressed) return;
        ToggleMenu();
    }

    public void ToggleMenu()
    {
        if (!eye || opening || leaving || Guest || phase == Phase.Result || phase == Phase.Countdown) return;
        var session = RescueSessionManager.Instance;
        if (session && (session.IsBusy || (session.IsConnected && !World))) return;
        if (phase == Phase.Playing) SetPhase(Phase.Pause);
        else if (phase == Phase.Pause) Resume();
        else SetPhase(Phase.Pause);
    }

    void SetPhase(Phase next, float seconds = 0f)
    {
        if (Guest || leaving) return;
        deadline = Clock + seconds;
        if (World) World.MenuState.Value = new Vector2((int)next, deadline);
        Draw(next);
    }

    void Resume() => SetPhase(Phase.Countdown, CountdownSeconds);

    void Confirm()
    {
        if (Guest || leaving) return;
        if (mission && mission.State == MissionState.Running)
        {
            mission.Abandon();
            SetPhase(Phase.Result, ResultSeconds);
        }
        else SetPhase(Phase.Loading);
    }

    void Freeze(bool value)
    {
        if (frozen == value) return;
        frozen = Paused = value;
        if (value)
        {
            previousScale = Time.timeScale;
            previousAudio = AudioListener.pause;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            foreach (var manager in FindObjectsByType<XRInteractionManager>(FindObjectsSortMode.None))
            {
                managers.Add(manager);
                manager.selectFilters.Add(retainGrip);
            }
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (!behaviour.isActiveAndEnabled) continue;
                if (behaviour is LocomotionProvider || behaviour is TrainingShortcuts || behaviour is TrainingSessionPanel || behaviour is RescueCoopLobbyPanel)
                {
                    suspended.Add(behaviour);
                    behaviour.enabled = false;
                }
            }
        }
        else
        {
            Time.timeScale = previousScale;
            AudioListener.pause = previousAudio;
            foreach (var item in suspended) if (item) item.enabled = true;
            suspended.Clear();
            foreach (var manager in managers) if (manager) manager.selectFilters.Remove(retainGrip);
            managers.Clear();
        }
    }

    void Load(string scene)
    {
        if (leaving) return;
        leaving = true;
        StartCoroutine(Transition(scene));
    }

    IEnumerator Transition(string scene)
    {
        if (panel) panel.gameObject.SetActive(false);
        if (report) report.SetCovered(true);
        var overlay = CanvasRoot("Loading",4000,4000);
        overlay.SetParent(eye.transform,false);
        float distance = Mathf.Max(eye.nearClipPlane + 0.1f,0.5f);
        overlay.localPosition = Vector3.forward * distance;
        overlay.localScale = Vector3.one * (distance / 500f);
        var black = overlay.gameObject.AddComponent<Image>();
        float start = Time.unscaledTime;
        while (Time.unscaledTime - start < FadeSeconds)
        {
            black.color = new Color(0,0,0,(Time.unscaledTime-start)/FadeSeconds);
            yield return null;
        }
        black.color = Color.black;
        Label(overlay,"Yükleniyor...",0,0,470,110,36);
        yield return null;
        var session = RescueSessionManager.Instance;
        if (session && (session.IsConnected || wasConnected))
        {
            var leave = session.LeaveAsync();
            float timeout = Time.realtimeSinceStartup + 10f;
            while (!leave.IsCompleted && Time.realtimeSinceStartup < timeout) yield return null;
            if (!leave.IsCompleted && session && session.networkManager && session.networkManager.IsListening)
                session.networkManager.Shutdown();
            if (leave.IsFaulted) Debug.LogException(leave.Exception);
        }
        yield return SceneManager.LoadSceneAsync(scene);
    }
    void Draw(Phase next)
    {
        phase = next;
        if (next == Phase.Result)
        {
            resultEnd = Time.unscaledTime + Mathf.Clamp(deadline - Clock, 0f, ResultSeconds);
            if (mission && mission.State == MissionState.Running)
                mission.ApplyNetworkMissionState(MissionState.Abandoned, mission.Elapsed);
        }
        if (panel) { panel.gameObject.SetActive(false); Destroy(panel.gameObject); }
        if (!opening) Freeze(next != Phase.Playing);
        if (report) report.SetCovered(frozen && next != Phase.Result);
        if (next == Phase.Playing || next == Phase.Result) return;
        if (next == Phase.Loading) { Load(rescue ? Range : Rescue); return; }
        panel = CanvasRoot("Training", 1120, 600);
        Vector3 forward = Vector3.ProjectOnPlane(eye.transform.forward,Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.1f) forward = Vector3.forward;
        panel.SetPositionAndRotation(eye.transform.position + forward * (opening ? 2f : 1.35f)
            - Vector3.up * (opening ? 0.12f : 0f), Quaternion.LookRotation(forward));
        panel.localScale = Vector3.one * (opening ? 0.00175f : 0.0011f);
        if (next == Phase.Countdown)
        {
            counter = Label(panel,"3",0,0,360,300,180);
            return;
        }
        panel.gameObject.AddComponent<Image>().color = new Color32(11,23,34,253);
        if (opening)
        {
            Label(panel,"EĞİTİM SEÇ",0,239,970,70,42);
            Card("POLİGON","Range",-266,Range);
            Card("REHİNE KURTARMA","Rescue",266,Rescue);
            return;
        }
        if (Guest)
        {
            Label(panel,"Oda sahibi eğitimi duraklattı",0,0,990,145,43);
            return;
        }
        if (next == Phase.Pause)
        {
            Label(panel,"EĞİTİM DURAKLATILDI",0,185,980,96,43);
            Choice("Devam Et",0,38,790,108,Resume);
            Choice("Senaryo Değiştir",0,-101,790,108,()=>SetPhase(Phase.Select));

        }
        else if (next == Phase.Select)
        {
            Label(panel,"SENARYO DEĞİŞTİR",0,185,980,96,42);
            Choice(rescue ? "Poligona Geç" : "Rehine Kurtarmaya Geç",0,38,790,108,()=>SetPhase(Phase.Confirm));
            Choice("Geri",0,-101,790,108,()=>SetPhase(Phase.Pause));
        }
        else
        {
            bool running = mission && mission.State == MissionState.Running;
            Label(panel,"Senaryoyu değiştirmek istediğinizden emin misiniz?",0,164,980,154,40);
            string warning = running ? "Rehine kurtarma görevi başarısız sayılacak ve puanınız 0 olacak." : "";
            if (World) warning += " Oda kapanacak ve tüm ekip poligona geçecek.";
            Label(panel,warning,0,8,940,140,31);
            Choice("Kal",-244,-164,450,110,Resume);
            Choice(rescue ? "Poligona Geç" : "Rehine Kurtarmaya Geç",244,-164,450,110,Confirm);
        }
    }

    static RectTransform Box(Transform parent,string name,float x,float y,float w,float h)
    {
        var rect = new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent,false);
        rect.sizeDelta = new Vector2(w,h);
        rect.anchoredPosition = new Vector2(x,y);
        return rect;
    }

    RectTransform CanvasRoot(string title,float width,float height)
    {
        var rect = Box(transform,title,0,0,width,height);
        var canvas = rect.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = eye;
        canvas.sortingOrder = 500;
        rect.gameObject.AddComponent<TrainingMenuOverlay>();
        var ray = rect.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
        ray.checkFor3DOcclusion = false;
        ray.checkFor2DOcclusion = false;
        rect.gameObject.AddComponent<GraphicRaycaster>();
        return rect;
    }

    Text Label(Transform parent,string title,float x,float y,float w,float h,int size)
    {
        var label = Box(parent,title,x,y,w,h).gameObject.AddComponent<Text>();
        label.font = font;
        label.fontSize = size;
        label.text = title;
        label.alignment = TextAnchor.MiddleCenter;
        label.raycastTarget = false;
        return label;
    }

    RectTransform Choice(string title,float x,float y,float w,float h,UnityEngine.Events.UnityAction action)
    {
        var rect = Box(panel,title,x,y,w,h);
        var image = rect.gameObject.AddComponent<Image>();
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.normalColor = new Color32(27,64,78,255);
        colors.highlightedColor = colors.selectedColor = new Color32(21,125,134,255);
        colors.pressedColor = new Color32(20,88,95,255);
        button.colors = colors;
        button.onClick.AddListener(action);
        Label(rect,title,0,0,w-12,h,32);
        return rect;
    }

    void Card(string title,string preview,float x,string scene)
    {
        var card = Choice(title,x,-25,506,434,()=>Load(scene));
        var caption = card.GetComponentInChildren<Text>().rectTransform;
        caption.anchoredPosition = Vector2.down * 166;
        caption.sizeDelta = new Vector2(490,94);
        var picture = Box(card,preview,0,47,486,320).gameObject.AddComponent<RawImage>();
        picture.texture = Resources.Load<Texture2D>("TrainingMenu/"+preview);
        picture.raycastTarget = false;
    }

    void CreateRoom()
    {
        eye.clearFlags = CameraClearFlags.SolidColor;
        eye.backgroundColor = new Color32(12,23,36,255);
        var floor = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = new Color32(28,44,55,255) };
        var strip = new Material(floor) { color = new Color32(66,151,158,255) };
        void Block(Vector3 position, Vector3 size, float angle, Material material)
        {
            var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.transform.SetParent(transform,false);
            block.transform.localScale = size;
            block.transform.SetPositionAndRotation(position,Quaternion.Euler(0,angle,0));
            block.GetComponent<Renderer>().sharedMaterial = material;
            Destroy(block.GetComponent<Collider>());
        }
        Block(Vector3.down * 0.06f,new Vector3(16,0.1f,16),0,floor);
        for (int i=0;i<24;i++)
        {
            float angle = i * 15f;
            Vector3 radial = Quaternion.Euler(0,angle,0)*Vector3.forward;
            Block(radial*6f+Vector3.up*1.6f,new Vector3(1.56f,3.2f,0.1f),angle,floor);
            Block(radial*5.93f+Vector3.up*0.88f,new Vector3(1.54f,0.025f,0.02f),angle,strip);
        }
    }
}
