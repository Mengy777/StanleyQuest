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

        private enum Page { Main, Settings, Credits }
        private readonly List<Button> buttons = new List<Button>();
        private Transform root, content;
        private Button hovered;
        private Page page;
        private MenuBackdrop backdrop;
        private GameObject environment;
        private Material backgroundMaterial;
        public bool IsOpen { get; private set; }
        public bool Subtitles { get; private set; } = true;
        public float TurnAngle { get; private set; } = 30f;
        public float WalkSpeed { get; private set; } = 1.65f;

        public void Initialize(GameObject map)
        {
            environment = map;
            root = new GameObject("StanleyQuest menu").transform;
            DontDestroyOnLoad(root.gameObject);
            root.gameObject.SetActive(false);
            backdrop = FindFirstObjectByType<MenuBackdrop>(FindObjectsInactive.Include);
        }

        public void Open(Transform head)
        {
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
            root.position = head.position + forward * 2.7f;
            root.rotation = Quaternion.LookRotation(forward, Vector3.up);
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
                AddButton(.015f, "Субтитры  ·  " + (Subtitles ? "Вкл" : "Выкл"), () => { Subtitles = !Subtitles; Draw(); });
                AddButton(-.15f, "Поворот  ·  " + TurnAngle.ToString("0") + "°", () => { TurnAngle = TurnAngle == 30 ? 45 : 30; Draw(); });
                AddButton(-.315f, "Ходьба  ·  " + (WalkSpeed > 1.5f ? "Обычная" : "Медленная"),
                    () => { WalkSpeed = WalkSpeed > 1.5f ? 1.1f : 1.65f; Draw(); });
                AddButton(-.48f, "Выход", Quit);
                AddButton(-.645f, "Назад", () => { page = Page.Main; Draw(); });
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
            float height = page == Page.Main ? .12f : .145f;
            var button = new Button { rect = new Rect(x - width / 2, y - height / 2, width, height), action = action };
            button.background = VrSurface.Create(content, new Vector3(x, y, -.005f), width, height, "F4DE23FF", 2);
            button.background.gameObject.SetActive(false);
            button.label = VrText.Create(content, new Vector3(x + .025f, y, -.014f), width - .10f, .072f,
                Color.white, true, 1, false, page == Page.Main);
            button.label.SetText(label);
            buttons.Add(button);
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

        public Vector3 Tick(Ray ray, bool click)
        {
            Button next = null;
            Vector3 end = ray.GetPoint(3.5f);
            var plane = new Plane(root.forward, root.position);
            if (plane.Raycast(ray, out float distance) && distance < 5f)
            {
                end = ray.GetPoint(distance);
                Vector3 p = root.InverseTransformPoint(ray.GetPoint(distance));
                foreach (Button b in buttons) if (b.rect.Contains(new Vector2(p.x, p.y))) { next = b; break; }
            }
            if (next != null && next != hovered) Highlight(next);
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
