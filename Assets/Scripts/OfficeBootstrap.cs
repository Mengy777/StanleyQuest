using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.SceneManagement;
using CommonUsages = UnityEngine.XR.CommonUsages;

namespace OfficeQuest
{
    // An original interaction test room. No commercial game data is included.
    public sealed class OfficeBootstrap : MonoBehaviour
    {
        private Transform rig, head, leftHand, rightHand;
        private Transform leftGrip, rightGrip;
        private PhysicalHand leftPhysics, rightPhysics;
        private PlayerBodyVisual playerBody;
        private Camera view;
        private CharacterController body;
        private VrHud hud;
        private VrMainMenu menu;
        private VrComfort comfort;
        private OfficeSoundscape soundscape;
        private OfficeWorldLife worldLife;
        private NarrativeDirector narrative;
        private VrOpening opening;
        private OfficePortals portals;
        private MapAreaVisibility areaVisibility;
        private MapLogicRuntime mapLogic;
        private MapSurfaceRepair surfaceRepair;
        private MapWalkGuard walkGuard;
        private bool openingNotified;
        private GameObject importedMap;
        [SerializeField] private int mapNumber = 1;
        private string pendingLevel;
        private bool pendingMainMenu;
        private bool sessionStarted;
        private Transform pendingDestination, pendingOrientation;
        private AsyncOperation loading;
        private VrEnding ending;
        private Material freedomSky, previousSky;
        private int finalSceneNode = -1, incorrectEndingNode = -1;
        private string transitionNotice;
        private float noticeUntil;
        private VrPointer pointer, otherPointer;
        private readonly ControllerAim controllerAim = new ControllerAim();
        private bool pointerLeft;
        private OfficeAction focused;
        private readonly List<SwingDoor> doors = new List<SwingDoor>();
        private readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        private readonly List<XRInputSubsystem> inputSubsystems = new List<XRInputSubsystem>();
        private readonly Queue<string> storyLines = new Queue<string>();
        private Font font;
        private AudioSource audioSource;
        private AudioClip clickSound;
        private float yaw, pitch, subtitleUntil, turnCooldown;
        private string currentSubtitle = "";
        private bool floorOrigin, previousLeft, previousRight, previousMenu, menuStarted;
        [SerializeField] private bool importedEnvironment;
        [SerializeField] private Vector3 spawnPosition = new Vector3(0, 0, -4.5f);
        [SerializeField] private float spawnYaw;
        private bool alignedToSpawn;
        private int choice;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        private bool selfTesting;
        private GameObject mapRoot;
#endif
        private const float EyeHeight = 1.65f;

        public void ConfigureImportedEnvironment(Vector3 position, float yawDegrees, int number = 1)
        {
            importedEnvironment = true;
            spawnPosition = position;
            spawnYaw = yawDegrees;
            mapNumber = number;
        }

        public void ShowStorySubtitle(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            storyLines.Enqueue(line);
        }

        // Keep the native primitive components in Android builds. CreatePrimitive
        // creates these internally, so the linker cannot infer their use.
        [SerializeField, HideInInspector] private SphereCollider primitiveSphereCollider;
        [SerializeField, HideInInspector] private BoxCollider primitiveBoxCollider;
        [SerializeField, HideInInspector] private MeshFilter primitiveMeshFilter;
        [SerializeField, HideInInspector] private MeshRenderer primitiveMeshRenderer;

        private static void Trace(string message)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var log = new AndroidJavaClass("android.util.Log"))
                    log.CallStatic<int>("i", "StanleyQuest", message);
            }
            catch (System.Exception) { }
#else
            Debug.Log("[StanleyQuest] " + message);
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InstallDiagnostics()
        {
            Trace("BeforeSceneLoad graphics=" + SystemInfo.graphicsDeviceType);
            Application.logMessageReceived += (message, stack, type) =>
            {
                if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
                    Trace(type + ": " + message + "\n" + stack);
            };
        }

        private void FirstRender(Camera camera)
        {
            if (camera != view) return;
            Camera.onPreRender -= FirstRender;
            Trace("First camera render stereo=" + view.stereoEnabled + " position=" + view.transform.position);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRoom()
        {
            if (FindFirstObjectByType<OfficeBootstrap>() != null) return;
            new GameObject("Office Quest Runtime").AddComponent<OfficeBootstrap>();
        }

        private void Awake()
        {
            bool continuation = StoryTransition.ConsumeContinuation();
            if (continuation)
            {
                menuStarted = sessionStarted = true;
                StoryProgress.SaveCheckpoint(mapNumber);
            }
            Trace("Awake begin");
            Application.onBeforeRender += BeforeRender;
            try
            {
                InitializeRoom(continuation);
                Camera.onPreRender += FirstRender;
                Trace("Awake completed");
            }
            catch (System.Exception error)
            {
                Trace("Awake failed: " + error);
                throw;
            }
        }

        private void InitializeRoom(bool continuation)
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            rig = new GameObject("Player rig").transform;
            rig.position = spawnPosition;
            yaw = spawnYaw;
            rig.rotation = Quaternion.Euler(0, yaw, 0);
            body = rig.gameObject.AddComponent<CharacterController>();
            body.height = 1.7f;
            body.radius = 0.22f;
            body.center = new Vector3(0, 0.85f, 0);
            body.stepOffset = 0.22f;
            head = new GameObject("Head").transform;
            head.SetParent(rig, false);
            head.localPosition = new Vector3(0, EyeHeight, 0);
            view = head.gameObject.AddComponent<Camera>();
            view.tag = "MainCamera";
            view.nearClipPlane = 0.08f;
            view.farClipPlane = mapNumber == 2 ? 180f : mapNumber >= 6 ? 220f : 80f;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(0.12f, 0.18f, 0.22f);
            if (mapNumber == 3)
            {
                freedomSky = FreedomSky.Create();
                if (freedomSky != null)
                {
                    previousSky = RenderSettings.skybox;
                    RenderSettings.skybox = freedomSky;
                    view.clearFlags = CameraClearFlags.Skybox;
                }
            }
            view.cullingMask &= ~((1 << MenuBackdrop.Layer) | (1 << MenuBackdrop.OverlayLayer));
            head.gameObject.AddComponent<AudioListener>();
            leftPhysics = MakeHand("Left grip target", true, out leftGrip);
            rightPhysics = MakeHand("Right grip target", false, out rightGrip);
            leftHand = leftPhysics.Wrist;
            rightHand = rightPhysics.Wrist;
            playerBody = new PlayerBodyVisual(rig);
            playerBody.ConfigureHandCollisions(leftPhysics, rightPhysics);
            leftPhysics.SetEmbodied(playerBody.UsesOriginalModel);
            rightPhysics.SetEmbodied(playerBody.UsesOriginalModel);
            pointer = new VrPointer();
            otherPointer = new VrPointer();
            hud = new VrHud(head);
            comfort = new VrComfort(head);
            if (importedEnvironment)
            {
                menu = gameObject.AddComponent<VrMainMenu>();
                var map = GameObject.Find("Map " + mapNumber + " local geometry");
                importedMap = map;
                surfaceRepair = new MapSurfaceRepair(map);
                PhysicsPickup.Install(map);
                areaVisibility = map != null ? map.GetComponent<MapAreaVisibility>() : null;
                if (mapNumber == 2) areaVisibility?.SetLongSightlines();
                menu.Initialize(map);
                var voice = gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 0f;
                voice.volume = .85f;
                narrative = new NarrativeDirector(map != null ? map.transform : null, voice, mapNumber);
                menu.VoiceLanguageChanged += narrative.SetRussianVoice;
                soundscape = new OfficeSoundscape(rig, map, mapNumber);
                worldLife = new OfficeWorldLife(map);
                if (mapNumber == 1 && !continuation) opening = new VrOpening();
                var logicData = MapLogicData.Load(mapNumber);
                portals = new OfficePortals(map != null ? map.transform : null, view, logicData);
                if (logicData != null && map != null)
                {
                    narrative.ExternalLogic = true;
                    mapLogic = new MapLogicRuntime(map.transform, logicData, narrative, portals, mapNumber);
                    mapLogic.LevelChangeRequested += QueueLevel;
                    mapLogic.SceneRestartRequested += QueueStoryRestart;
                    mapLogic.TeleportRequested += QueueTeleport;
                    walkGuard = new MapWalkGuard(map.transform);
                    if (mapNumber != 1 || continuation)
                    {
                        narrative.BeginLevel();
                        if (mapNumber == 3 || mapNumber == 8)
                        {
                            foreach (var entity in logicData.entities)
                            {
                                if (entity.kind != "scene") continue;
                                if (mapNumber == 3 && entity.name == "VO_3") finalSceneNode = entity.node;
                                if (mapNumber == 8 && entity.name == "narratorincorrectfinal2")
                                    incorrectEndingNode = entity.node;
                            }
                            narrative.SceneFinished += OnEndingScene;
                        }
                        mapLogic.Begin(continuation, mapNumber == 3);
                        openingNotified = true;
                    }
                }
                menu.RestartRequested += RestartLevel;
                menu.NewGameRequested += StartNewGame;
                menu.ContinueRequested += ContinueGame;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                mapRoot = map;
#endif
            }
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            clickSound = MakeClick();
            if (!importedEnvironment)
            {
                BuildRoom();
                Say("Office 04. Two doors are available. Your choice is entirely yours.");
            }
        }

        private void Start()
        {
            Trace("Start XR active=" + XRSettings.isDeviceActive + " stereo=" + view.stereoEnabled);
            SubsystemManager.GetSubsystems(inputSubsystems);
            foreach (var subsystem in inputSubsystems)
                if (subsystem.running && subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor))
                    floorOrigin = true;
            if (menu != null) menu.FloorTracking = floorOrigin;
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (menu != null && StanleySelfTest.Requested())
            {
                selfTesting = true;
                StartCoroutine(StanleySelfTest.Run(view, head, menu, mapRoot, () =>
                {
                    menuStarted = true;
                    selfTesting = false;
                }));
            }
#endif
        }

        private void Update()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (selfTesting) return;
#endif
            if (loading != null) { SuspendHands(); return; }
            Pose originBefore = new Pose(rig.position, rig.rotation);
            bool originTeleport = pendingDestination != null;
            if (pendingLevel != null)
            {
                string scene = pendingLevel;
                pendingLevel = null;
                SuspendHands();
                StoryTransition.Begin(!pendingMainMenu);
                pendingMainMenu = false;
                loading = SceneManager.LoadSceneAsync(scene, LoadSceneMode.Single);
                return;
            }
            if (pendingDestination != null)
            {
                comfort?.Pulse();
                Vector3 direction = Vector3.ProjectOnPlane(pendingOrientation.forward, Vector3.up);
                Quaternion rotation = direction.sqrMagnitude > .01f
                    ? Quaternion.LookRotation(direction, Vector3.up) : rig.rotation;
                bool wasEnabled = body.enabled;
                body.enabled = false;
                Vector3 offset = new Vector3(head.localPosition.x, 0, head.localPosition.z);
                rig.SetPositionAndRotation(pendingDestination.position - rotation * offset, rotation);
                body.enabled = wasEnabled;
                pendingDestination = pendingOrientation = null;
                portals?.ResetTracking();
            }
            var hmd = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            bool xr = XRSettings.isDeviceActive && hmd.isValid;
            Vector2 movement = Vector2.zero;
            bool interact = false;
            bool toggleMenu = false;
            Ray aimRay = new Ray(head.position, head.forward);
            Ray otherRay = default;
            bool hasOtherRay = false;

            if (xr)
            {
                ApplyPose(hmd, head);
                if (importedEnvironment && !alignedToSpawn)
                {
                    rig.rotation = Quaternion.Euler(0, spawnYaw - head.localEulerAngles.y, 0);
                    Vector3 horizontalPose = new Vector3(head.localPosition.x, 0, head.localPosition.z);
                    rig.position = spawnPosition - rig.rotation * horizontalPose;
                    alignedToSpawn = true;
                }
                var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
                bool leftTracked = IsGripTracked(left), rightTracked = IsGripTracked(right);
                if (leftTracked) ApplyPose(left, leftGrip);
                if (rightTracked) ApplyPose(right, rightGrip);
                left.TryGetFeatureValue(CommonUsages.primary2DAxis, out movement);
                right.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 turn);
                if (menu != null && menu.IsOpen) menu.Navigate(movement, turn, Time.unscaledDeltaTime);
                turnCooldown -= Time.deltaTime;
                if (Mathf.Abs(turn.x) < 0.3f) turnCooldown = 0;
                if ((mapLogic == null || !mapLogic.TurnLocked) && (menu == null || !menu.IsOpen) && menu != null && menu.SmoothTurn && Mathf.Abs(turn.x) > .18f)
                {
                    float magnitude = Mathf.InverseLerp(.18f, 1f, Mathf.Abs(turn.x));
                    TurnAroundHead(Mathf.Sign(turn.x) * magnitude * 90f * Time.deltaTime);
                }
                else if ((mapLogic == null || !mapLogic.TurnLocked) && (menu == null || !menu.IsOpen) && (menu == null || !menu.SmoothTurn) &&
                    Mathf.Abs(turn.x) > 0.7f && turnCooldown <= 0)
                {
                    TurnAroundHead(Mathf.Sign(turn.x) * (menu != null ? menu.TurnAngle : 30f));
                    turnCooldown = 0.35f;
                }
                left.TryGetFeatureValue(CommonUsages.triggerButton, out bool lt);
                right.TryGetFeatureValue(CommonUsages.triggerButton, out bool rt);
                lt &= leftTracked;
                rt &= rightTracked;
                left.TryGetFeatureValue(CommonUsages.secondaryButton, out bool ly);
                right.TryGetFeatureValue(CommonUsages.secondaryButton, out bool rb);
                toggleMenu = (ly || rb) && !previousMenu;
                previousMenu = ly || rb;
                interact = (lt && !previousLeft) || (rt && !previousRight);
                if (lt && !previousLeft) pointerLeft = true;
                if (rt && !previousRight) pointerLeft = false;
                if (!leftTracked) pointerLeft = false;
                if (!rightTracked && leftTracked) pointerLeft = true;
                if (pointerLeft && leftTracked)
                    aimRay = controllerAim.GetRay(true, rig, leftGrip, floorOrigin, menu != null ? menu.HeightOffset : 0);
                else if (rightTracked)
                    aimRay = controllerAim.GetRay(false, rig, rightGrip, floorOrigin, menu != null ? menu.HeightOffset : 0);
                if (leftTracked && rightTracked)
                {
                    hasOtherRay = true;
                    otherRay = pointerLeft ? controllerAim.GetRay(false, rig, rightGrip, floorOrigin, menu != null ? menu.HeightOffset : 0)
                        : controllerAim.GetRay(true, rig, leftGrip, floorOrigin, menu != null ? menu.HeightOffset : 0);
                }
                previousLeft = lt;
                previousRight = rt;
            }
            else
            {
                SuspendHands();
                var keys = Keyboard.current;
                var mouse = Mouse.current;
                if (keys != null)
                {
                    movement.x = (keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0);
                    movement.y = (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0);
                    interact = keys.eKey.wasPressedThisFrame;
                    toggleMenu = keys.escapeKey.wasPressedThisFrame;
                    if (toggleMenu) Cursor.lockState = CursorLockMode.None;
                }
                if (mouse != null)
                {
                    if (mouse.rightButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
                    if (Cursor.lockState == CursorLockMode.Locked)
                    {
                        Vector2 delta = mouse.delta.ReadValue();
                        yaw += delta.x * 0.12f;
                        pitch = Mathf.Clamp(pitch - delta.y * 0.12f, -80f, 80f);
                    }
                    interact |= mouse.leftButton.wasPressedThisFrame;
                }
                rig.rotation = Quaternion.Euler(0, yaw, 0);
                head.localPosition = new Vector3(0, EyeHeight, 0);
                head.localRotation = Quaternion.Euler(pitch, 0, 0);
                aimRay = new Ray(head.position, head.forward);
            }

            if (ending != null)
            {
                ending.Tick(Time.unscaledDeltaTime);
                hud.Hide(); pointer.Hide(); otherPointer.Hide();
                SuspendHands();
                if (interact && ending.Ready) pendingLevel = "Map1VR";
                return;
            }
            if (menu != null)
            {
                // Wait for the headset before starting the story on Android.
                if (!menuStarted && Application.isMobilePlatform && !xr) return;
                if (!menuStarted && (xr || !Application.isMobilePlatform))
                {
                    menuStarted = true;
                    menu.ShowCheckpoint = StoryProgress.Checkpoint != 0;
                    menu.SessionRunning = sessionStarted;
                    menu.Open(head);
                }
                else if (menuStarted && toggleMenu)
                {
                    if (menu.IsOpen)
                    {
                        if (!sessionStarted) StartNewGame();
                        menu.Close();
                    }
                    else
                    {
                        menu.SessionRunning = sessionStarted;
                        menu.ShowCheckpoint = StoryProgress.Checkpoint != 0;
                        menu.Open(head);
                    }
                }
                if (menu.IsOpen)
                {
                    comfort?.Hide();
                    soundscape?.Stop();
                    portals?.ResetTracking();
                    narrative?.SetPaused(true);
                    opening?.SetPaused(true);
                    hud.Hide();
                    view.clearFlags = CameraClearFlags.SolidColor;
                    view.backgroundColor = new Color(.015f, .025f, .04f);
                    SuspendHands();
                    Ray menuRay = aimRay;
                    if (!xr && Mouse.current != null)
                        menuRay = view.ScreenPointToRay(Mouse.current.position.ReadValue());
                    Vector3 menuEnd = menu.Tick(menuRay, interact, out bool onPanel);
                    if (xr && onPanel) pointer.Show(menuRay, menuEnd, true); else pointer.Hide();
                    if (hasOtherRay && menu.Project(otherRay, out Vector3 otherEnd))
                        otherPointer.Show(otherRay, otherEnd, true);
                    else otherPointer.Hide();
                    if (subtitleUntil > Time.time) subtitleUntil += Time.deltaTime;
                    return;
                }
            }

            narrative?.SetPaused(false);
            opening?.SetPaused(false);
            if (opening != null)
            {
                if (!opening.Finished && importedMap != null && importedMap.activeSelf)
                    importedMap.SetActive(false);
                if (!opening.Started)
                {
                    opening.Begin(head);
                }
                opening.Tick(Time.unscaledDeltaTime, interact);
                if (!opening.Ready) { SuspendHands(); return; }
                if (opening.Finished && importedMap != null && !importedMap.activeSelf)
                    importedMap.SetActive(true);
            }
            narrative?.Begin();
            if (opening != null && opening.Finished && !openingNotified)
            {
                narrative?.OpeningFinished(opening.Skipped);
                mapLogic?.Begin(opening.Skipped);
                openingNotified = true;
            }
            if (opening != null && !opening.Finished)
            {
                if (importedMap != null && importedMap.activeSelf) importedMap.SetActive(false);
                SuspendHands();
                portals?.ResetTracking();
                narrative?.Tick(head.position, Time.unscaledDeltaTime);
                hud.SetSubtitle(menu == null || menu.Subtitles ? narrative?.Caption : "");
                pointer.Hide(); otherPointer.Hide();
                return;
            }
            view.clearFlags = mapNumber == 3 && freedomSky != null
                ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(.12f, .18f, .22f);
            worldLife?.Tick(Time.unscaledTime);
            mapLogic?.AdvanceMovers(rig, body, Time.unscaledDeltaTime);

            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f) forward = rig.forward;
            Vector3 rightDir = Vector3.Cross(Vector3.up, forward);
            body.center = new Vector3(head.localPosition.x, 0.85f, head.localPosition.z);
            if (mapLogic != null && mapLogic.MovementLocked) movement = Vector2.zero;
            Vector3 step = (forward * movement.y + rightDir * movement.x);
            if (step.magnitude > 1) step.Normalize();
            Vector3 motion = step * (menu != null ? menu.WalkSpeed : 1.65f) * Time.deltaTime;
            if (walkGuard != null)
            {
                Vector3 nextHead = head.position + motion;
                if (!walkGuard.Allow(rig.position, head.position, nextHead, portals)) motion = Vector3.zero;
                if (walkGuard.Recover(rig, body, head)) portals?.ResetTracking();
            }
            body.Move(motion + Vector3.down * (0.4f * Time.deltaTime));
            comfort?.Tick(step.magnitude, Quaternion.Angle(originBefore.rotation, rig.rotation),
                menu != null ? menu.ComfortVignette : 0, Time.unscaledDeltaTime);
            soundscape?.Tick(rig.position, body.isGrounded, step.magnitude, Time.unscaledDeltaTime);
            portals?.Traverse(rig, head, body, Time.unscaledDeltaTime);
            if (xr)
            {
                Pose originAfter = new Pose(rig.position, rig.rotation);
                float displacement = Vector3.Distance(originBefore.position, originAfter.position);
                if (originTeleport || displacement > .5f || Quaternion.Angle(originBefore.rotation, originAfter.rotation) > 5f)
                {
                    bool teleport = originTeleport || displacement > 1.5f;
                    leftPhysics.Rebase(originBefore, originAfter, teleport);
                    rightPhysics.Rebase(originBefore, originAfter, teleport);
                }
                playerBody.Prepare(head, leftHand, rightHand, Time.unscaledDeltaTime,
                    menu != null ? menu.AvatarScale : 1f);
                UpdatePhysicalHand(InputDevices.GetDeviceAtXRNode(XRNode.LeftHand), leftGrip, leftPhysics, true);
                UpdatePhysicalHand(InputDevices.GetDeviceAtXRNode(XRNode.RightHand), rightGrip, rightPhysics, false);
                if (pointerLeft && leftPhysics.Tracked)
                    aimRay = controllerAim.GetRay(true, rig, leftGrip, floorOrigin, menu != null ? menu.HeightOffset : 0);
                else if (rightPhysics.Tracked)
                    aimRay = controllerAim.GetRay(false, rig, rightGrip, floorOrigin, menu != null ? menu.HeightOffset : 0);
                if (hasOtherRay)
                    otherRay = pointerLeft ? controllerAim.GetRay(false, rig, rightGrip, floorOrigin, menu != null ? menu.HeightOffset : 0)
                        : controllerAim.GetRay(true, rig, leftGrip, floorOrigin, menu != null ? menu.HeightOffset : 0);
            }
            areaVisibility?.UpdateVisible(head.position, portals);
            focused = null;
            Vector3 actionPoint = aimRay.origin;
            if (Physics.Raycast(aimRay, out RaycastHit hit, 5f, HandAnatomy.RayMask, QueryTriggerInteraction.Ignore))
            {
                focused = hit.collider.GetComponentInParent<OfficeAction>();
                actionPoint = hit.point;
            }
            if (xr && interact)
            {
                var activeHand = pointerLeft ? leftPhysics : rightPhysics;
                if (activeHand.Tracked)
                {
                    var nearby = activeHand.NearbyAction(out Vector3 nearPoint);
                    if (nearby != null) { focused = nearby; actionPoint = nearPoint; }
                }
            }
            if (focused != null && (xr || Cursor.lockState == CursorLockMode.Locked))
                pointer.Show(aimRay, actionPoint, xr);
            else pointer.Hide();
            if (hasOtherRay && Physics.Raycast(otherRay, out RaycastHit otherHit, 5f, HandAnatomy.RayMask, QueryTriggerInteraction.Ignore)
                && otherHit.collider.GetComponentInParent<OfficeAction>() != null)
                otherPointer.Show(otherRay, otherHit.point, true);
            else otherPointer.Hide();
            if (interact && focused != null)
            {

                if (xr) (pointerLeft ? leftPhysics : rightPhysics).InteractionFeedback();
                focused.InvokeAction();
            }
            if (narrative != null)
            {
                mapLogic?.Tick(head.position, Time.unscaledDeltaTime);
                narrative.Tick(head.position, Time.unscaledDeltaTime);
                    hud.SetSubtitle(Time.unscaledTime < noticeUntil ? transitionNotice :
                        menu == null || menu.Subtitles ? narrative.Caption : "");
                return;
            }
            if (menu != null && !menu.Subtitles)
            {
                storyLines.Clear();
                hud.SetSubtitle("");
                subtitleUntil = 0;
            }
            else if (Time.time > subtitleUntil)
            {
                if (storyLines.Count > 0) Say(storyLines.Dequeue());
                else hud.SetSubtitle("");
            }
            else hud.SetSubtitle(currentSubtitle);
        }

        private void StartNewGame()
        {
            sessionStarted = true;
            StoryProgress.SaveCheckpoint(1);
            if (mapNumber != 1) pendingLevel = StoryMapCatalog.Scene(1);
        }

        private void ContinueGame()
        {
            int checkpoint = StoryProgress.Checkpoint;
            sessionStarted = true;
            if (checkpoint > 0 && checkpoint != mapNumber) pendingLevel = StoryMapCatalog.Scene(checkpoint);
        }

        private void RestartLevel()
        {
            StoryProgress.SaveCheckpoint(1);
            if (mapNumber != 1)
            {
                pendingLevel = "Map1VR";
                return;
            }
            opening?.Reset();
            portals?.ResetTracking();
            openingNotified = false;
            narrative?.Reset();
            mapLogic?.Reset();
            if (importedMap != null)
                foreach (var pickup in importedMap.GetComponentsInChildren<PhysicsPickup>(true)) pickup.ResetPickup();
            SuspendHands();
            walkGuard?.Reset();
            if (mapLogic == null && importedMap != null)
                foreach (var door in importedMap.GetComponentsInChildren<ImportedHingedDoor>(true))
                    door.ResetDoor();
            storyLines.Clear();
            subtitleUntil = 0;
            currentSubtitle = "";
            hud.Hide();
            yaw = spawnYaw;
            pitch = 0;
            alignedToSpawn = false;
            bool wasEnabled = body.enabled;
            body.enabled = false;
            rig.SetPositionAndRotation(spawnPosition, Quaternion.Euler(0, spawnYaw, 0));
            body.enabled = wasEnabled;
        }

        private void LateUpdate()
        {
#if DEVELOPMENT_BUILD || UNITY_EDITOR
            if (selfTesting) return;
#endif
            if (playerBody != null && head != null)
                playerBody.Tick(head, leftHand, rightHand, Time.unscaledDeltaTime);
            if (menu != null && !menu.IsOpen && (opening == null || opening.Finished))
                portals?.Render();
        }

        private void QueueStoryRestart(bool mainMenu)
        {
            pendingMainMenu = mainMenu;
            pendingLevel = StoryMapCatalog.Scene(mainMenu ? 1 : mapNumber);
        }

        private void QueueLevel(string destination)
        {
            if (StoryMapCatalog.TryResolve(destination, out int number)) pendingLevel = StoryMapCatalog.Scene(number);
            else
            {
                transitionNotice = "Этот сюжетный переход пока недоступен.";
                noticeUntil = Time.unscaledTime + 4f;
                Debug.LogWarning("[Story] Unsupported destination: " + destination);
            }
        }

        private void QueueTeleport(Transform destination, Transform orientation)
        {
            pendingDestination = destination;
            pendingOrientation = orientation != null ? orientation : destination;
        }

        private void OnEndingScene(int node)
        {
            if (node == incorrectEndingNode && incorrectEndingNode >= 0) StoryProgress.MarkEnding(mapNumber);
            if (node == finalSceneNode && finalSceneNode >= 0 && ending == null)
            {
                StoryProgress.MarkEnding(mapNumber);
                ending = new VrEnding(head);
            }
        }

        private void OnDestroy()
        {
            Application.onBeforeRender -= BeforeRender;
            if (menu != null)
            {
                menu.RestartRequested -= RestartLevel;
                menu.NewGameRequested -= StartNewGame;
                menu.ContinueRequested -= ContinueGame;
                if (narrative != null) menu.VoiceLanguageChanged -= narrative.SetRussianVoice;
            }
            comfort?.Dispose();
            soundscape?.Dispose();
            opening?.Dispose();
            if (narrative != null) narrative.SceneFinished -= OnEndingScene;
            ending?.Dispose();
            if (freedomSky != null)
            {
                if (RenderSettings.skybox == freedomSky) RenderSettings.skybox = previousSky;
                Destroy(freedomSky);
            }
            mapLogic?.Dispose();
            surfaceRepair?.Dispose();
            portals?.Dispose();
            playerBody?.Dispose();
        }

        private static bool IsGripTracked(UnityEngine.XR.InputDevice device)
        {
            if (!device.isValid) return false;
            if (device.TryGetFeatureValue(CommonUsages.isTracked, out bool tracked) && !tracked) return false;
            return device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 _) &&
                device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion _);
        }

        private void ApplyPose(UnityEngine.XR.InputDevice device, Transform target)
        {
            if (device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 pos))
                target.localPosition = pos + Vector3.up * ((floorOrigin ? 0 : EyeHeight) + (menu != null ? menu.HeightOffset : 0));
            if (device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rot))
                target.localRotation = rot;
        }

        private void UpdatePhysicalHand(UnityEngine.XR.InputDevice device, Transform grip,
            PhysicalHand hand, bool left)
        {
            bool valid = IsGripTracked(device);
            if (!valid) { hand.Suspend(); return; }
            if (!device.TryGetFeatureValue(CommonUsages.grip, out float gripValue))
            {
                device.TryGetFeatureValue(CommonUsages.gripButton, out bool pressed);
                gripValue = pressed ? 1f : 0f;
            }
            if (!device.TryGetFeatureValue(CommonUsages.trigger, out float trigger))
            {
                device.TryGetFeatureValue(CommonUsages.triggerButton, out bool pressed);
                trigger = pressed ? 1f : 0f;
            }
            device.TryGetFeatureValue(CommonUsages.primaryTouch, out bool primary);
            device.TryGetFeatureValue(CommonUsages.secondaryTouch, out bool secondary);
            hand.SetTracking(true, new Pose(grip.position, grip.rotation),
                menu != null ? menu.GetCalibration(left) : default,
                gripValue, trigger, primary || secondary, playerBody.Shoulder(head, left), playerBody.Reach);
        }

        private void BeforeRender()
        {
            if (rig == null || head == null || playerBody == null) return;
            var hmd = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (!XRSettings.isDeviceActive || !hmd.isValid) return;
            ApplyPose(hmd, head);
            SampleHandBeforeRender(XRNode.LeftHand, leftPhysics, true);
            SampleHandBeforeRender(XRNode.RightHand, rightPhysics, false);
        }

        private void SampleHandBeforeRender(XRNode node, PhysicalHand hand, bool left)
        {
            if (hand == null || !hand.Tracked) return;
            var device = InputDevices.GetDeviceAtXRNode(node);
            if (!IsGripTracked(device) ||
                !device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 position) ||
                !device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rotation)) return;
            position += Vector3.up * ((floorOrigin ? 0 : EyeHeight) + (menu != null ? menu.HeightOffset : 0));
            hand.SampleBeforeRender(new Pose(rig.TransformPoint(position), rig.rotation * rotation),
                menu != null ? menu.GetCalibration(left) : default, playerBody.Shoulder(head, left), playerBody.Reach);
        }

        private void SuspendHands()
        {
            leftPhysics?.Suspend();
            rightPhysics?.Suspend();
        }

        private void TurnAroundHead(float degrees)
        {
            Vector3 pivot = head.position;
            rig.RotateAround(pivot, Vector3.up, degrees);
        }

        private void Say(string line)
        {
            currentSubtitle = line;
            hud.SetSubtitle(line);
            subtitleUntil = Time.time + Mathf.Max(4f, line.Length * 0.075f);
        }

        private AudioClip MakeClick()
        {
            const int rate = 24000, count = 1500;
            var samples = new float[count];
            for (int i = 0; i < count; i++)
                samples[i] = 0.25f * Mathf.Sin(2 * Mathf.PI * 520 * i / rate) * (1f - (float)i / count);
            var clip = AudioClip.Create("UI click", count, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private PhysicalHand MakeHand(string name, bool left, out Transform grip)
        {
            grip = new GameObject(name).transform;
            grip.SetParent(rig, false);
            var hand = grip.gameObject.AddComponent<PhysicalHand>();
            hand.Initialize(left, body);
            return hand;
        }

        private Material MaterialFor(string hex)
        {
            if (materials.TryGetValue(hex, out Material material)) return material;
            ColorUtility.TryParseHtmlString("#" + hex, out Color color);
            material = new Material(Resources.Load<Shader>("OfficeTint"));
            material.SetColor("_Color", color);
            materials.Add(hex, material);
            return material;
        }

        private GameObject Shape(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, string color, bool solid)
        {
            var obj = GameObject.CreatePrimitive(type);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = pos;
            obj.transform.localScale = scale;
            obj.GetComponent<MeshRenderer>().sharedMaterial = MaterialFor(color);
            if (!solid)
            {
                var collider = obj.GetComponent<Collider>();
                collider.enabled = false;
                Destroy(collider);
            }
            return obj;
        }

        private GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, string color, bool solid = false)
            => Shape(PrimitiveType.Cube, name, parent, pos, scale, color, solid);

        private TextMesh Label(Transform parent, string text, Vector3 pos, float size, string hex)
        {
            var obj = new GameObject("Label");
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = pos;
            var mesh = obj.AddComponent<TextMesh>();
            mesh.font = font;
            obj.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            mesh.fontSize = 64;
            mesh.characterSize = size;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            ColorUtility.TryParseHtmlString("#" + hex, out Color color);
            mesh.color = color;
            mesh.text = text;
            return mesh;
        }

        private void BuildRoom()
        {
            var room = new GameObject("Office test room").transform;
            const float width = 6.8f, height = 2.8f;
            const string wall = "C9D5CF", trim = "49656B", floor = "566D73";
            Box(room, "Floor", new Vector3(0, -0.1f, 0.5f), new Vector3(width, 0.2f, 13), floor, true);
            Box(room, "Ceiling", new Vector3(0, height + 0.08f, 0.5f), new Vector3(width, 0.16f, 13), wall, true);
            Box(room, "Left wall", new Vector3(-3.45f, height / 2, 0.5f), new Vector3(0.15f, height, 13), wall, true);
            Box(room, "Right wall", new Vector3(3.45f, height / 2, 0.5f), new Vector3(0.15f, height, 13), wall, true);
            Box(room, "Entrance wall", new Vector3(0, height / 2, -6), new Vector3(width, height, 0.15f), wall, true);
            Box(room, "End wall", new Vector3(0, height / 2, 7), new Vector3(width, height, 0.15f), wall, true);
            foreach (float x in new[] { -3.35f, 3.35f })
                Box(room, "Baseboard", new Vector3(x, 0.14f, 0.5f), new Vector3(0.06f, 0.23f, 12.8f), trim);

            // Three wall sections leave two full-height door openings.
            const float partitionZ = 0.8f, doorWidth = 1.22f, doorHeight = 2.1f;
            foreach (var span in new[] { new Vector2(-3.4f, -2.61f), new Vector2(-1.39f, 1.39f), new Vector2(2.61f, 3.4f) })
                Box(room, "Partition", new Vector3((span.x + span.y) / 2, height / 2, partitionZ),
                    new Vector3(span.y - span.x, height, 0.18f), wall, true);
            foreach (float x in new[] { -2f, 2f })
                Box(room, "Door lintel", new Vector3(x, (height + doorHeight) / 2, partitionZ),
                    new Vector3(doorWidth, height - doorHeight, 0.18f), wall, true);

            AddDoor(room, -2f, partitionZ, doorWidth, doorHeight, 1, "508E89");
            AddDoor(room, 2f, partitionZ, doorWidth, doorHeight, 2, "A67850");
            Label(room, "OFFICE 04", new Vector3(0, 1.7f, partitionZ - 0.11f), 0.09f, trim);
            Label(room, "TEST AREA", new Vector3(0, 1.4f, partitionZ - 0.11f), 0.042f, trim);

            for (int i = 0; i < 6; i++)
            {
                float z = -5.1f + i * 2.1f;
                Box(room, "Ceiling light", new Vector3(0, height - 0.025f, z), new Vector3(1.1f, 0.045f, 0.55f), "FFF0C4");
                Box(room, "Floor seam", new Vector3(0, 0.003f, z), new Vector3(6.6f, 0.004f, 0.025f), trim);
            }
            Box(room, "End panel", new Vector3(0, 1.45f, 6.9f), new Vector3(2.3f, 1.1f, 0.08f), trim);
            Label(room, "End of test area", new Vector3(0, 1.45f, 6.84f), 0.075f, "FFF0C4");
        }

        private void AddDoor(Transform parent, float centerX, float z, float width, float height, int number, string color)
        {
            var hinge = new GameObject("Door " + number).transform;
            hinge.SetParent(parent, false);
            hinge.localPosition = new Vector3(centerX - width / 2, 0, z);
            var door = hinge.gameObject.AddComponent<SwingDoor>();
            var action = hinge.gameObject.AddComponent<OfficeAction>();
            action.Configure("Open / close door " + number, () =>
            {
                bool open = !door.IsOpen;
                door.SetOpen(open);
                if (open) choice = number;
                Say(open ? "Door " + number + " opened." : "Door " + number + " closed.");
            });
            Box(hinge, "Door panel", new Vector3(width / 2, height / 2, 0),
                new Vector3(width - 0.035f, height - 0.025f, 0.07f), color, true);
            Box(hinge, "Handle", new Vector3(width - 0.16f, 1.04f, -0.07f),
                new Vector3(0.08f, 0.1f, 0.09f), "F1D6A4");
            Label(hinge, number.ToString(), new Vector3(width / 2, 1.65f, -0.045f), 0.075f, "FFF0C4");
        }
    }
}
