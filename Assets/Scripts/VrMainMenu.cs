using System;
using System.Collections.Generic;
using UnityEngine;

namespace OfficeQuest
{
    public sealed class VrMainMenu : MonoBehaviour
    {
        private sealed class Button
        {
            public Rect rect;
            public MeshRenderer background;
            public VrText label;
            public Action action;
        }

        private enum Page { Main, Settings, Hands, Body, Comfort, Credits }
        private readonly List<Button> buttons = new List<Button>();
        private Transform root, content;
        private Button hovered;
        private Page page;
        private MenuBackdrop backdrop;
        private GameObject environment;
        private Transform consoleBase, miniature, menuRig, menuHead;
        private Vector3 savedRigPosition;
        private Quaternion savedRigRotation;
        private float menuTurnCooldown;
        private Renderer statusLight;
        private Material statusMaterial, miniatureWall, miniatureScreen;
        public event Action RestartRequested;
        public event Action<bool> VoiceLanguageChanged;
        public bool RussianVoice { get; private set; } = true;
        public int ComfortVignette { get; private set; } = 1;
        public bool IsOpen { get; private set; }
        public bool Subtitles { get; private set; } = true;
        public float TurnAngle { get; private set; } = 30f;
        public bool SmoothTurn { get; private set; }
        public float WalkSpeed { get; private set; } = 1.65f;
        private HandCalibration leftCalibration, rightCalibration;
        private bool editLeft;
        private int calibrationAxis;
        private bool editRotation;
        public bool FloorTracking { get; set; }
        public float AvatarScale { get; private set; } = 1f;
        public float HeightOffset { get; private set; }

        public HandCalibration GetCalibration(bool left) => left ? leftCalibration : rightCalibration;

        public void Initialize(GameObject map)
        {
            environment = map;
            RussianVoice = PlayerPrefs.GetInt("StanleyQuest.RussianVoice", 1) != 0;
            ComfortVignette = Mathf.Clamp(PlayerPrefs.GetInt("StanleyQuest.Vignette", 1), 0, 2);
            Subtitles = PlayerPrefs.GetInt("StanleyQuest.Subtitles", 1) != 0;
            TurnAngle = PlayerPrefs.GetInt("StanleyQuest.Turn", 0) == 1 ? 45f : 30f;
            SmoothTurn = PlayerPrefs.GetInt("StanleyQuest.Turn", 0) == 2;
            WalkSpeed = PlayerPrefs.GetInt("StanleyQuest.SlowWalk", 0) != 0 ? 1.1f : 1.65f;
            AvatarScale = Mathf.Clamp(PlayerPrefs.GetFloat("StanleyQuest.AvatarScale", 1f), .85f, 1.15f);
            HeightOffset = Mathf.Clamp(PlayerPrefs.GetFloat("StanleyQuest.HeightOffset", 0), -.2f, .4f);
            Vector3 legacy = new Vector3(PlayerPrefs.GetFloat("StanleyQuest.HandX", 0),
                PlayerPrefs.GetFloat("StanleyQuest.HandY", 0), PlayerPrefs.GetFloat("StanleyQuest.HandZ", 0));
            leftCalibration = LoadCalibration("Left", new HandCalibration {
                position = new Vector3(-legacy.x, legacy.y, legacy.z) });
            rightCalibration = LoadCalibration("Right", new HandCalibration { position = legacy });
            root = new GameObject("StanleyQuest menu").transform;
            if (Application.isPlaying) DontDestroyOnLoad(root.gameObject);
            root.gameObject.SetActive(false);
            backdrop = MenuBackdrop.Acquire();
        }

        public void Open(Transform head)
        {
            menuHead = head;
            menuRig = head.parent;
            if (menuRig != null)
            {
                savedRigPosition = menuRig.position;
                savedRigRotation = menuRig.rotation;
            }
            menuTurnCooldown = 0;
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .5f) forward = Vector3.forward;
            Quaternion facing = Quaternion.LookRotation(forward, Vector3.up);
            root.SetParent(null, false);
            root.SetPositionAndRotation(head.position + facing * new Vector3(.50f, -.16f, 2.05f), facing);
            root.localScale = Vector3.one * .52f;
            MakeConsole(head);
            IsOpen = true;
            page = Page.Main;
            if (environment != null) environment.SetActive(false);
            if (backdrop != null) backdrop.ShowRoom(head);
            root.gameObject.SetActive(true);
            Draw();
            Cursor.lockState = CursorLockMode.None;
        }

        public void Close()
        {
            IsOpen = false;
            if (menuRig != null) SetMenuRigPose(savedRigPosition, savedRigRotation);
            hovered = null;
            root.gameObject.SetActive(false);
            root.SetParent(null, true);
            if (backdrop != null) backdrop.Hide();
            if (environment != null) environment.SetActive(true);
        }

        private void OnDestroy()
        {
            if (root != null) Destroy(root.gameObject);
            if (statusMaterial != null) Destroy(statusMaterial);
            if (miniatureWall != null) Destroy(miniatureWall);
            if (miniatureScreen != null) Destroy(miniatureScreen);
        }

        private void SetMenuRigPose(Vector3 position, Quaternion rotation)
        {
            var controller = menuRig.GetComponent<CharacterController>();
            bool enabled = controller != null && controller.enabled;
            if (enabled) controller.enabled = false;
            menuRig.SetPositionAndRotation(position, rotation);
            if (enabled) controller.enabled = true;
        }

        public void Navigate(Vector2 move, Vector2 turn, float dt)
        {
            if (!IsOpen || menuRig == null || menuHead == null) return;
            menuTurnCooldown = Mathf.Max(0, menuTurnCooldown - dt);
            // The menu allows turning in place. Stick translation is disabled.
            Vector3 position = menuRig.position;
            Quaternion rotation = menuRig.rotation;
            float angle = 0;
            if (SmoothTurn && Mathf.Abs(turn.x) > .18f)
                angle = Mathf.Sign(turn.x) * Mathf.InverseLerp(.18f, 1, Mathf.Abs(turn.x)) * 90 * dt;
            else if (!SmoothTurn && Mathf.Abs(turn.x) > .7f && menuTurnCooldown <= 0)
            { angle = Mathf.Sign(turn.x) * TurnAngle; menuTurnCooldown = .35f; }
            if (angle != 0)
            {
                Quaternion spin = Quaternion.AngleAxis(angle, Vector3.up);
                position = menuHead.position + spin * (position - menuHead.position);
                rotation = spin * rotation;
            }
            if (angle != 0) SetMenuRigPose(position, rotation);
        }

        private static VrText MenuText(Transform parent, Vector3 pos, float width, float height,
            Color color, bool left = false, int lines = 1, bool wrap = true, bool display = false)
        {
            return VrText.Create(parent, pos, width, height, color, left, lines, wrap, display, true);
        }

        private static MeshRenderer MenuSurface(Transform parent, Vector3 pos, float width, float height,
            string color, int layer = 0)
        {
            return VrSurface.Create(parent, pos, width, height, color, layer, true);
        }

        private void MakeConsole(Transform head)
        {
            if (consoleBase != null) { consoleBase.gameObject.SetActive(false); Destroy(consoleBase.gameObject); }
            consoleBase = new GameObject("Menu console stand").transform;
            consoleBase.SetParent(root, false);
            var material = Resources.Load<Shader>("HandSkin");
            if (statusMaterial == null)
            {
                statusMaterial = new Material(material);
                statusMaterial.SetColor("_Tint", new Color(.12f, .16f, .19f));
                statusMaterial.SetFloat("_Smoothness", .35f);
            }
            MakePart("Console enclosure", new Vector3(0, 0, .08f),
                new Vector3(2.76f, 1.60f, .15f), statusMaterial);
            float floor = head.parent != null ? head.parent.position.y : head.position.y - 1.65f;
            float height = Mathf.Max(.4f, (root.position.y - floor) / root.lossyScale.x);
            MakePart("Console support", new Vector3(0, -height / 2 - .25f, .12f),
                new Vector3(.22f, height - .5f, .22f), statusMaterial);
            MakePart("Console foot", new Vector3(0, -height + .045f, .12f),
                new Vector3(1.30f, .09f, .68f), statusMaterial);
            var lamp = MenuSurface(consoleBase, new Vector3(1.22f, .65f, -.012f), .075f, .075f, "F4DE23FF", 2);
            statusLight = lamp;
            CreateMiniature();
            var lightObject = new GameObject("Console light");
            lightObject.transform.SetParent(consoleBase, false);
            lightObject.transform.localPosition = new Vector3(0, 1.1f, -.9f);
            var light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(.78f, .86f, 1f);
            light.intensity = 1.1f;
            light.range = 2.5f;
            light.shadows = LightShadows.None;
            light.cullingMask = 1;
        }

        private void CreateMiniature()
        {
            var shader = Resources.Load<Shader>("HandSkin");
            if (miniatureWall == null)
            {
                miniatureWall = new Material(shader);
                miniatureWall.SetColor("_Tint", new Color(.52f, .58f, .62f));
                miniatureScreen = new Material(shader);
                miniatureScreen.SetColor("_Tint", new Color(.95f, .76f, .12f));
            }
            miniature = new GameObject("Rotating office model").transform;
            miniature.SetParent(consoleBase, false);
            miniature.localPosition = new Vector3(.78f, -.02f, -.41f);
            MiniPart("Display base", PrimitiveType.Cylinder, new Vector3(0, -.30f, 0),
                new Vector3(.70f, .025f, .70f), statusMaterial);
            MiniPart("Office floor", PrimitiveType.Cube, new Vector3(0, -.24f, 0),
                new Vector3(.50f, .035f, .50f), miniatureWall);
            MiniPart("Back wall", PrimitiveType.Cube, new Vector3(0, -.015f, .24f),
                new Vector3(.50f, .45f, .025f), miniatureWall);
            MiniPart("Side wall", PrimitiveType.Cube, new Vector3(-.24f, -.015f, 0),
                new Vector3(.025f, .45f, .50f), miniatureWall);
            MiniPart("Desk", PrimitiveType.Cube, new Vector3(.02f, -.10f, .08f),
                new Vector3(.36f, .035f, .19f), statusMaterial);
            MiniPart("Desk support", PrimitiveType.Cube, new Vector3(.02f, -.17f, .08f),
                new Vector3(.24f, .13f, .13f), statusMaterial);
            MiniPart("Monitor", PrimitiveType.Cube, new Vector3(.02f, -.015f, .12f),
                new Vector3(.16f, .12f, .06f), statusMaterial);
            MiniPart("Monitor screen", PrimitiveType.Cube, new Vector3(.02f, -.01f, .086f),
                new Vector3(.13f, .085f, .009f), miniatureScreen);
            MiniPart("Keyboard", PrimitiveType.Cube, new Vector3(.02f, -.073f, -.007f),
                new Vector3(.19f, .014f, .055f), miniatureWall);
            MiniPart("Telephone", PrimitiveType.Cube, new Vector3(-.13f, -.07f, .035f),
                new Vector3(.065f, .025f, .080f), statusMaterial);
            MiniPart("Coffee mug", PrimitiveType.Cylinder, new Vector3(.17f, -.063f, .04f),
                new Vector3(.042f, .033f, .042f), miniatureWall);
            MiniPart("Paper", PrimitiveType.Cube, new Vector3(-.08f, -.079f, -.01f),
                new Vector3(.055f, .003f, .065f), miniatureScreen);
        }

        private void MiniPart(string name, PrimitiveType type, Vector3 pos, Vector3 size, Material material)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(miniature, false);
            part.transform.localPosition = pos;
            part.transform.localScale = size;
            Destroy(part.GetComponent<Collider>());
            part.GetComponent<Renderer>().sharedMaterial = material;
        }

        private void MakePart(string name, Vector3 position, Vector3 size, Material material)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(consoleBase, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            Destroy(part.GetComponent<Collider>());
            part.GetComponent<Renderer>().sharedMaterial = material;
        }

        private void Update()
        {
            if (!IsOpen || statusLight == null) return;
            // Animate the indicator without moving the interaction plane.
            float pulse = .88f + .12f * Mathf.Sin(Time.unscaledTime * 2.2f);
            statusLight.transform.localScale = new Vector3(.075f * pulse, .075f * pulse, 1);
            if (miniature != null)
                miniature.localRotation = Quaternion.Euler(18, 0, 0) *
                    Quaternion.Euler(0, Time.unscaledTime * 12f, 0);
        }

        private void Draw()
        {
            if (content != null) { content.gameObject.SetActive(false); Destroy(content.gameObject); }
            content = new GameObject("Menu content").transform;
            content.SetParent(root, false);
            buttons.Clear(); hovered = null;
            if (miniature != null) miniature.gameObject.SetActive(page == Page.Main);
            MenuSurface(content, Vector3.zero, 2.6f, 1.4625f, "182735FF");
            MenuSurface(content, new Vector3(-.57f, .685f, -.004f), 1.30f, .018f, "F4DE23FF", 1);
            var intro = MenuText(content, new Vector3(-.57f, .575f, -.012f), 1.30f, .11f,
                Color.white, true, 1, false, true);
            intro.SetText("You are playing");
            var title = MenuText(content, new Vector3(-.57f, .335f, -.012f), 1.30f, .32f,
                Color.white, true, 2, false, true);
            title.SetText("THE STANLEY PARABLE:\nULTRA DELUXE");
            if (page == Page.Main)
            {
                AddButton(-.36f, "Begin the game", Close);
                AddButton(-.49f, "Settings", () => { page = Page.Settings; Draw(); });
                AddButton(-.61f, "Credits", () => { page = Page.Credits; Draw(); });
            }
            else if (page == Page.Settings)
            {
                AddButton(.13f, "Субтитры  ·  " + (Subtitles ? "Вкл" : "Выкл"), () =>
                { Subtitles = !Subtitles; SaveSettings(); Draw(); });
                AddButton(.01f, "Поворот  ·  " + (SmoothTurn ? "Плавный" : TurnAngle.ToString("0") + "°"), () =>
                {
                    if (SmoothTurn) { SmoothTurn = false; TurnAngle = 30; }
                    else if (TurnAngle == 30) TurnAngle = 45;
                    else SmoothTurn = true;
                    SaveSettings(); Draw();
                });
                AddButton(-.11f, "Ходьба  ·  " + (WalkSpeed > 1.5f ? "Обычная" : "Медленная"),
                    () => { WalkSpeed = WalkSpeed > 1.5f ? 1.1f : 1.65f; SaveSettings(); Draw(); });
                AddButton(-.23f, "Озвучка  ·  " + (RussianVoice ? "Русская" : "English"), () =>
                { RussianVoice = !RussianVoice; SaveSettings(); VoiceLanguageChanged?.Invoke(RussianVoice); Draw(); });
                AddButton(-.35f, "Комфорт VR", () => { page = Page.Comfort; Draw(); });
                AddButton(-.47f, "Положение рук", () => { page = Page.Hands; Draw(); });
                AddButton(-.59f, "Назад", () => { page = Page.Main; Draw(); });

            }
            else if (page == Page.Comfort)
            {
                AddButton(.10f, "Затемнение  ·  " + new[] { "Выкл", "Мягкое", "Сильное" }[ComfortVignette], () =>
                { ComfortVignette = (ComfortVignette + 1) % 3; SaveSettings(); Draw(); });
                AddButton(-.04f, "Поворот  ·  " + (SmoothTurn ? "Плавный" : TurnAngle.ToString("0") + "°"), () =>
                {
                    if (SmoothTurn) { SmoothTurn = false; TurnAngle = 30; }
                    else if (TurnAngle == 30) TurnAngle = 45;
                    else SmoothTurn = true;
                    SaveSettings(); Draw();
                });
                AddButton(-.18f, "Выход", Quit);
                AddButton(-.32f, "Начать заново", () => { RestartRequested?.Invoke(); Close(); });
                AddButton(-.46f, "Назад", () => { page = Page.Settings; Draw(); });
            }
            else if (page == Page.Hands)
            {
                AddButton(.080f, "Кисть  ·  " + (editLeft ? "Левая" : "Правая"), () =>
                { editLeft = !editLeft; Draw(); });
                AddButton(-.018f, "Режим  ·  " + (editRotation ? "Поворот" : "Позиция"), () =>
                { editRotation = !editRotation; Draw(); });
                AddButton(-.116f, "Ось  ·  " + "XYZ"[calibrationAxis], () =>
                { calibrationAxis = (calibrationAxis + 1) % 3; Draw(); });
                AddButton(-.214f, "+", () => AdjustHand(1));
                AddButton(-.312f, "−", () => AdjustHand(-1));
                AddButton(-.410f, "Сбросить кисть", () =>
                { if (editLeft) leftCalibration = default; else rightCalibration = default; SaveSettings(); Draw(); });
                AddButton(-.508f, "Пропорции тела", () => { page = Page.Body; Draw(); });
                AddButton(-.606f, "Назад", () => { page = Page.Settings; Draw(); });
                var values = MenuText(content, new Vector3(.43f, -.22f, -.014f), 1.1f, .24f, Color.white, true, 3);
                HandCalibration c = GetCalibration(editLeft);
                values.SetText("Позиция, мм\n" + FormatVector(c.position * 1000f) +
                    "\nПоворот, °\n" + FormatVector(c.euler));
            }
            else if (page == Page.Body)
            {
                AddButton(.13f, FloorTracking ? "Измерить рост" : "Нет трекинга пола", () =>
                {
                    if (FloorTracking && menuHead != null)
                    {
                        AvatarScale = Mathf.Clamp(menuHead.localPosition.y / 1.65f, .85f, 1.15f);
                        SaveSettings(); Draw();
                    }
                });
                AddButton(.01f, "Выше", () => { HeightOffset = Mathf.Min(.4f, HeightOffset + .05f); SaveSettings(); Draw(); });
                AddButton(-.11f, "Ниже", () => { HeightOffset = Mathf.Max(-.2f, HeightOffset - .05f); SaveSettings(); Draw(); });
                AddButton(-.23f, "Крупнее тело", () => { AvatarScale = Mathf.Min(1.15f, AvatarScale + .02f); SaveSettings(); Draw(); });
                AddButton(-.35f, "Мельче тело", () => { AvatarScale = Mathf.Max(.85f, AvatarScale - .02f); SaveSettings(); Draw(); });
                AddButton(-.47f, "Сбросить", () => { AvatarScale = 1f; HeightOffset = 0; SaveSettings(); Draw(); });
                AddButton(-.59f, "Назад", () => { page = Page.Hands; Draw(); });
                var value = MenuText(content, new Vector3(.43f, -.22f, -.014f), 1.1f, .24f, Color.white, true, 2);
                value.SetText("Тело  " + Mathf.RoundToInt(AvatarScale * 100) + "%\nВысота  " + Mathf.RoundToInt(HeightOffset * 100) + " см");
            }
            else
            {
                var credit = MenuText(content, new Vector3(-.48f, -.12f, -.012f), 1.54f, .12f, Color.white, true, 2);
                credit.SetText("StanleyQuest · Неофициальный VR-порт");
                var creator = MenuText(content, new Vector3(-.48f, -.28f, -.012f), 1.54f, .075f, Color.white, true);
                creator.SetText("@BudanovPrime");
                AddButton(-.55f, "Back", () => { page = Page.Main; Draw(); });
            }
            Highlight(buttons.Count > 0 ? buttons[0] : null);
        }

        private void AddButton(float y, string label, Action action)
        {
            float x = page == Page.Main ? -.98f : -.91f;
            float width = page == Page.Main ? .64f : .78f;
            float height = page == Page.Main ? .12f : (page == Page.Hands || page == Page.Body) ? .084f : .10f;
            var button = new Button { rect = new Rect(x - width / 2, y - height / 2, width, height), action = action };
            button.background = MenuSurface(content, new Vector3(x, y, -.005f), width, height, "F4DE23FF", 2);
            button.background.gameObject.SetActive(false);
            button.label = MenuText(content, new Vector3(x + .025f, y, -.014f), width - .10f, (page == Page.Hands || page == Page.Body) ? .053f : .072f,
                Color.white, true, 1, false, page == Page.Main);
            button.label.SetText(label);
            buttons.Add(button);
        }

        private void SaveSettings()
        {
            PlayerPrefs.SetInt("StanleyQuest.Subtitles", Subtitles ? 1 : 0);
            PlayerPrefs.SetInt("StanleyQuest.RussianVoice", RussianVoice ? 1 : 0);
            PlayerPrefs.SetInt("StanleyQuest.Vignette", ComfortVignette);
            PlayerPrefs.SetInt("StanleyQuest.Turn", SmoothTurn ? 2 : TurnAngle == 45 ? 1 : 0);
            PlayerPrefs.SetInt("StanleyQuest.SlowWalk", WalkSpeed < 1.5f ? 1 : 0);
            PlayerPrefs.SetFloat("StanleyQuest.AvatarScale", AvatarScale);
            PlayerPrefs.SetFloat("StanleyQuest.HeightOffset", HeightOffset);
            SaveCalibration("Left", leftCalibration);
            SaveCalibration("Right", rightCalibration);
            PlayerPrefs.Save();
        }

        private static string FormatVector(Vector3 v) =>
            Mathf.RoundToInt(v.x) + " / " + Mathf.RoundToInt(v.y) + " / " + Mathf.RoundToInt(v.z);

        private static HandCalibration LoadCalibration(string side, HandCalibration fallback)
        {
            string key = "StanleyQuest.Calibration." + side;
            if (!PlayerPrefs.HasKey(key + ".PX")) return fallback;
            return new HandCalibration {
                position = new Vector3(PlayerPrefs.GetFloat(key + ".PX"), PlayerPrefs.GetFloat(key + ".PY"), PlayerPrefs.GetFloat(key + ".PZ")),
                euler = new Vector3(PlayerPrefs.GetFloat(key + ".RX"), PlayerPrefs.GetFloat(key + ".RY"), PlayerPrefs.GetFloat(key + ".RZ"))
            };
        }

        private static void SaveCalibration(string side, HandCalibration c)
        {
            string key = "StanleyQuest.Calibration." + side;
            PlayerPrefs.SetFloat(key + ".PX", c.position.x);
            PlayerPrefs.SetFloat(key + ".PY", c.position.y);
            PlayerPrefs.SetFloat(key + ".PZ", c.position.z);
            PlayerPrefs.SetFloat(key + ".RX", c.euler.x);
            PlayerPrefs.SetFloat(key + ".RY", c.euler.y);
            PlayerPrefs.SetFloat(key + ".RZ", c.euler.z);
        }

        private void AdjustHand(int direction)
        {
            HandCalibration c = GetCalibration(editLeft);
            if (editRotation)
                c.euler[calibrationAxis] = Mathf.Clamp(c.euler[calibrationAxis] + direction * 2f, -45f, 45f);
            else
                c.position[calibrationAxis] = Mathf.Clamp(c.position[calibrationAxis] + direction * .002f, -.08f, .08f);
            if (editLeft) leftCalibration = c; else rightCalibration = c;
            SaveSettings();
            Draw();
        }

        private void Highlight(Button next)
        {
            hovered = next;
            foreach (var b in buttons)
            {
                bool selected = b == next;
                b.background.gameObject.SetActive(selected);
                b.label.SetColor(selected ? Color.black : Color.white);
            }
        }

        public bool Project(Ray ray, out Vector3 point)
        {
            point = ray.GetPoint(3.5f);
            var plane = new Plane(root.forward, root.position);
            if (!plane.Raycast(ray, out float distance) || distance >= 5f) return false;
            point = ray.GetPoint(distance);
            Vector3 p = root.InverseTransformPoint(point);
            return Mathf.Abs(p.x) <= 1.3f && Mathf.Abs(p.y) <= .73125f;
        }

        public Vector3 Tick(Ray ray, bool click, out bool onPanel)
        {
            Button next = null;
            onPanel = Project(ray, out Vector3 end);
            if (onPanel)
            {
                Vector3 p = root.InverseTransformPoint(end);
                foreach (Button b in buttons) if (b.rect.Contains(new Vector2(p.x, p.y))) { next = b; break; }
            }
            if (next != hovered) Highlight(next);
            if (click && next != null) next.action();
            return end;
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
