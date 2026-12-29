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

        private enum Page { Main, Settings, Hands, Body, Credits }
        private readonly List<Button> buttons = new List<Button>();
        private Transform root, content;
        private Button hovered;
        private Page page;
        private MenuBackdrop backdrop;
        private GameObject environment;
        private Material backgroundMaterial;
        public event Action RestartRequested;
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

        public HandCalibration GetCalibration(bool left) => left ? leftCalibration : rightCalibration;

        public void Initialize(GameObject map)
        {
            environment = map;
            Subtitles = PlayerPrefs.GetInt("StanleyQuest.Subtitles", 1) != 0;
            TurnAngle = PlayerPrefs.GetInt("StanleyQuest.Turn", 0) == 1 ? 45f : 30f;
            SmoothTurn = PlayerPrefs.GetInt("StanleyQuest.Turn", 0) == 2;
            WalkSpeed = PlayerPrefs.GetInt("StanleyQuest.SlowWalk", 0) != 0 ? 1.1f : 1.65f;
            AvatarScale = Mathf.Clamp(PlayerPrefs.GetFloat("StanleyQuest.AvatarScale", 1f), .85f, 1.15f);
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
            root.SetParent(head, false);
            root.localPosition = Vector3.forward * 2.7f;
            root.localRotation = Quaternion.identity;
            root.localScale = Vector3.one * 1.4f;
            IsOpen = true;
            page = Page.Main;
            if (environment != null) environment.SetActive(false);
            if (backdrop != null) backdrop.Show();
            root.gameObject.SetActive(true);
            Draw();
            Cursor.lockState = CursorLockMode.None;
        }

        public void Close()
        {
            IsOpen = false;
            hovered = null;
            root.gameObject.SetActive(false);
            root.SetParent(null, true);
            if (backdrop != null) backdrop.Hide();
            if (environment != null) environment.SetActive(true);
        }

        private void OnDestroy()
        {
            if (root != null) Destroy(root.gameObject);
            if (backgroundMaterial != null) Destroy(backgroundMaterial);
        }

        private void Draw()
        {
            if (content != null) { content.gameObject.SetActive(false); Destroy(content.gameObject); }
            content = new GameObject("Menu content").transform;
            content.SetParent(root, false);
            buttons.Clear(); hovered = null;
            var background = VrSurface.Create(content, Vector3.zero, 2.6f, 1.4625f, "263441FF");
            if (backdrop != null && backdrop.DisplayTexture != null)
            {
                if (backgroundMaterial == null) backgroundMaterial = new Material(Resources.Load<Shader>("VrPanel"));
                backgroundMaterial.SetColor("_Color", Color.white);
                backgroundMaterial.mainTexture = backdrop.DisplayTexture;
                backgroundMaterial.renderQueue = 4000;
                background.sharedMaterial = backgroundMaterial;
            }
            var intro = VrText.Create(content, new Vector3(-.57f, .575f, -.012f), 1.30f, .11f,
                Color.white, true, 1, false, true);
            intro.SetText("You are playing");
            var title = VrText.Create(content, new Vector3(-.57f, .335f, -.012f), 1.30f, .32f,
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
                AddButton(.07f, "Субтитры  ·  " + (Subtitles ? "Вкл" : "Выкл"), () =>
                { Subtitles = !Subtitles; SaveSettings(); Draw(); });
                AddButton(-.045f, "Поворот  ·  " + (SmoothTurn ? "Плавный" : TurnAngle.ToString("0") + "°"), () =>
                {
                    if (SmoothTurn) { SmoothTurn = false; TurnAngle = 30; }
                    else if (TurnAngle == 30) TurnAngle = 45;
                    else SmoothTurn = true;
                    SaveSettings(); Draw();
                });
                AddButton(-.16f, "Ходьба  ·  " + (WalkSpeed > 1.5f ? "Обычная" : "Медленная"),
                    () => { WalkSpeed = WalkSpeed > 1.5f ? 1.1f : 1.65f; SaveSettings(); Draw(); });
                AddButton(-.275f, "Положение рук", () => { page = Page.Hands; Draw(); });
                AddButton(-.39f, "Начать заново", () => { RestartRequested?.Invoke(); Close(); });
                AddButton(-.505f, "Выход", Quit);
                AddButton(-.62f, "Назад", () => { page = Page.Main; Draw(); });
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
                var values = VrText.Create(content, new Vector3(.43f, -.22f, -.014f), 1.1f, .24f, Color.white, true, 3);
                HandCalibration c = GetCalibration(editLeft);
                values.SetText("Позиция, мм\n" + FormatVector(c.position * 1000f) +
                    "\nПоворот, °\n" + FormatVector(c.euler));
            }
            else if (page == Page.Body)
            {
                AddButton(.07f, FloorTracking ? "Измерить стоя" : "Нет трекинга пола", () =>
                {
                    if (FloorTracking && root.parent != null)
                    {
                        AvatarScale = Mathf.Clamp(root.parent.localPosition.y / 1.65f, .85f, 1.15f);
                        SaveSettings(); Draw();
                    }
                });
                AddButton(-.06f, "Крупнее", () => { AvatarScale = Mathf.Min(1.15f, AvatarScale + .02f); SaveSettings(); Draw(); });
                AddButton(-.19f, "Мельче", () => { AvatarScale = Mathf.Max(.85f, AvatarScale - .02f); SaveSettings(); Draw(); });
                AddButton(-.32f, "Сбросить", () => { AvatarScale = 1f; SaveSettings(); Draw(); });
                AddButton(-.45f, "Назад", () => { page = Page.Hands; Draw(); });
                var value = VrText.Create(content, new Vector3(.43f, -.22f, -.014f), 1.1f, .24f, Color.white, true, 2);
                value.SetText("Масштаб тела\n" + Mathf.RoundToInt(AvatarScale * 100) + "%");
            }
            else
            {
                var credit = VrText.Create(content, new Vector3(-.48f, -.12f, -.012f), 1.54f, .12f, Color.white, true, 2);
                credit.SetText("StanleyQuest · Неофициальный VR-порт");
                var creator = VrText.Create(content, new Vector3(-.48f, -.28f, -.012f), 1.54f, .075f, Color.white, true);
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
            button.background = VrSurface.Create(content, new Vector3(x, y, -.005f), width, height, "F4DE23FF", 2);
            button.background.gameObject.SetActive(false);
            button.label = VrText.Create(content, new Vector3(x + .025f, y, -.014f), width - .10f, (page == Page.Hands || page == Page.Body) ? .053f : .072f,
                Color.white, true, 1, false, page == Page.Main);
            button.label.SetText(label);
            buttons.Add(button);
        }

        private void SaveSettings()
        {
            PlayerPrefs.SetInt("StanleyQuest.Subtitles", Subtitles ? 1 : 0);
            PlayerPrefs.SetInt("StanleyQuest.Turn", SmoothTurn ? 2 : TurnAngle == 45 ? 1 : 0);
            PlayerPrefs.SetInt("StanleyQuest.SlowWalk", WalkSpeed < 1.5f ? 1 : 0);
            PlayerPrefs.SetFloat("StanleyQuest.AvatarScale", AvatarScale);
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
