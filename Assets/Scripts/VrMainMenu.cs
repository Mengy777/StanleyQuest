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
            public Action action;
        }

        private readonly List<Button> buttons = new List<Button>();
        private Transform root, content;
        private Button hovered;
        private bool settings;
        public bool IsOpen { get; private set; }
        public bool Subtitles { get; private set; } = true;
        public float TurnAngle { get; private set; } = 30f;
        public float WalkSpeed { get; private set; } = 1.65f;

        public void Initialize()
        {
            root = new GameObject("StanleyQuest menu").transform;
            DontDestroyOnLoad(root.gameObject);
            root.gameObject.SetActive(false);
        }

        public void Open(Transform head)
        {
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
            root.position = head.position + forward * 2.1f;
            root.rotation = Quaternion.LookRotation(forward, Vector3.up);
            IsOpen = true;
            settings = false;
            root.gameObject.SetActive(true);
            Draw();
            Cursor.lockState = CursorLockMode.None;
        }

        public void Close()
        {
            IsOpen = false;
            hovered = null;
            root.gameObject.SetActive(false);
        }

        private void OnDestroy() { if (root != null) Destroy(root.gameObject); }

        private void Draw()
        {
            if (content != null) { content.gameObject.SetActive(false); Destroy(content.gameObject); }
            content = new GameObject("Menu content").transform;
            content.SetParent(root, false);
            buttons.Clear(); hovered = null;
            VrSurface.Create(content, Vector3.zero, 1.66f, 1.17f, "16252AF5");
            VrSurface.Create(content, new Vector3(-.80f, 0, -.002f), .018f, 1.12f, "72D4C1FF", 1);
            VrSurface.Create(content, new Vector3(0, .29f, -.003f), 1.44f, .006f, "49636AFF", 1);
            var title = VrText.Create(content, new Vector3(-.02f, .44f, -.012f), 1.42f, .095f,
                VrSurface.ColorOf("FFF1D8"), true);
            title.SetText(settings ? "Настройки" : "THE STANLEY PARABLE");
            var subtitle = VrText.Create(content, new Vector3(-.02f, .335f, -.012f), 1.42f, .043f,
                VrSurface.ColorOf("8ADACB"), true);
            subtitle.SetText("ULTRA DELUXE   /   VR");
            if (!settings)
            {
                AddButton(.12f, "Играть", Close);
                AddButton(-.075f, "Настройки", () => { settings = true; Draw(); });
                AddButton(-.27f, "Выход", Quit);
            }
            else
            {
                AddButton(.15f, "Субтитры   /   " + (Subtitles ? "Вкл" : "Выкл"), () => { Subtitles = !Subtitles; Draw(); });
                AddButton(-.005f, "Поворот   /   " + TurnAngle.ToString("0") + "°", () => { TurnAngle = TurnAngle == 30 ? 45 : 30; Draw(); });
                AddButton(-.16f, "Скорость   /   " + (WalkSpeed > 1.5f ? "Обычная" : "Медленная"),
                    () => { WalkSpeed = WalkSpeed > 1.5f ? 1.1f : 1.65f; Draw(); });
                AddButton(-.315f, "Назад", () => { settings = false; Draw(); });
            }
            var footer = VrText.Create(content, new Vector3(-.02f, -.505f, -.012f), 1.42f, .038f,
                VrSurface.ColorOf("A9C1C3"), true);
            footer.SetText("StanleyQuest   /   Y или B — меню");
        }

        private void AddButton(float y, string label, Action action)
        {
            const float x = -.02f, width = 1.42f, height = .135f;
            var button = new Button { rect = new Rect(x - width / 2, y - height / 2, width, height), action = action };
            button.background = VrSurface.Create(content, new Vector3(x, y, -.005f), width, height, "263D44FF", 2);
            var text = VrText.Create(content, new Vector3(x + .04f, y, -.014f), width - .12f, .061f,
                VrSurface.ColorOf("E9F1EC"), true);
            text.SetText(label);
            buttons.Add(button);
        }

        public void Tick(Ray ray, bool click)
        {
            Button next = null;
            var plane = new Plane(root.forward, root.position);
            if (plane.Raycast(ray, out float distance) && distance < 5f)
            {
                Vector3 p = root.InverseTransformPoint(ray.GetPoint(distance));
                foreach (Button b in buttons) if (b.rect.Contains(new Vector2(p.x, p.y))) { next = b; break; }
            }
            if (next != hovered)
            {
                if (hovered != null) hovered.background.sharedMaterial = VrSurface.MaterialFor("263D44FF", 2);
                hovered = next;
                if (hovered != null) hovered.background.sharedMaterial = VrSurface.MaterialFor("397367FF", 2);
            }
            if (click && hovered != null) hovered.action();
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
