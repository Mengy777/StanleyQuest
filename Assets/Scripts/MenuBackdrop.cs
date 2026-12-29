using UnityEngine;

namespace OfficeQuest
{
    // Captures the original menu office from its original camera position.
    public sealed class MenuBackdrop : MonoBehaviour
    {
        public const int Layer = 8;
        public const int OverlayLayer = 9;
        [SerializeField] private Camera capture;
        [SerializeField] private Renderer recursiveScreen;
        private RenderTexture first, second, raw;
        private Material screenMaterial, gradeMaterial;
        private Camera overlay;
        private Vector3 originalPosition;
        private Quaternion originalRotation = Quaternion.identity;
        private Camera roomViewer;
        private Vector3 roomScale;
        private bool roomPlaced;
        public Texture DisplayTexture { get; private set; }
        private static MenuBackdrop shared;

        public static MenuBackdrop Acquire()
        {
            var candidates = FindObjectsByType<MenuBackdrop>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (shared == null && candidates.Length > 0)
            {
                shared = candidates[0];
                if (Application.isPlaying) DontDestroyOnLoad(shared.gameObject);
            }
            if (Application.isPlaying && shared != null)
                foreach (var candidate in candidates)
                    if (candidate != shared) Destroy(candidate.gameObject);
            return shared;
        }

        public void Configure()
        {
            originalPosition = transform.position;
            originalRotation = transform.rotation;
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (r.name == "recursive screen") recursiveScreen = r;
            var cameraObject = new GameObject("Original PC menu camera");
            cameraObject.transform.SetParent(transform, false);
            cameraObject.layer = Layer;
            cameraObject.transform.localPosition = new Vector3(-17.256f, .506f, -22.348f);
            cameraObject.transform.localRotation = new Quaternion(.0018512f, -.7071043f, -.0018512f, -.7071043f);
            capture = cameraObject.AddComponent<Camera>();
            capture.enabled = false;
            capture.stereoTargetEye = StereoTargetEyeMask.None;
            capture.cullingMask = 1 << Layer;
            capture.fieldOfView = 31;
            capture.clearFlags = CameraClearFlags.SolidColor;
            capture.backgroundColor = new Color(.04f, .07f, .10f);
            capture.allowHDR = false;
        }

        public void Show(bool includeLabels = false)
        {
            gameObject.SetActive(true);
            capture.transform.localRotation = new Quaternion(.0018512f, -.7071043f, -.0018512f, -.7071043f)
                * Quaternion.Euler(3.2f, 0, 0);
            if (first == null)
            {
                first = new RenderTexture(1024, 576, 24, RenderTextureFormat.ARGB32);
                second = new RenderTexture(1024, 576, 24, RenderTextureFormat.ARGB32);
                raw = new RenderTexture(1024, 576, 24, RenderTextureFormat.ARGB32);
                first.Create(); second.Create(); raw.Create();
                gradeMaterial = new Material(Resources.Load<Shader>("MenuGrade"));
                if (recursiveScreen != null)
                {
                    screenMaterial = new Material(Resources.Load<Shader>("MenuScreen"));
                    recursiveScreen.sharedMaterial = screenMaterial;
                }
                CreateScreenOverlay();
            }
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = second;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = previous;
            for (int i = 0; i < 4; i++)
            {
                RenderTexture target = i % 2 == 0 ? first : second;
                if (screenMaterial != null) screenMaterial.mainTexture = i % 2 == 0 ? second : first;
                capture.targetTexture = raw;
                capture.aspect = 16f / 9f;
                capture.Render();
                Graphics.Blit(raw, target, gradeMaterial);
                if (overlay != null && (i < 3 || includeLabels))
                {
                    overlay.targetTexture = target;
                    overlay.Render();
                }
                DisplayTexture = target;
            }
            capture.targetTexture = null;
            if (overlay != null) overlay.targetTexture = null;
        }

        private void CreateScreenOverlay()
        {
            var cameraObject = new GameObject("Menu screen overlay");
            cameraObject.layer = OverlayLayer;
            cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.localPosition = new Vector3(0, 500, 0);
            overlay = cameraObject.AddComponent<Camera>();
            overlay.enabled = false;
            overlay.stereoTargetEye = StereoTargetEyeMask.None;
            overlay.orthographic = true;
            overlay.orthographicSize = .73125f;
            overlay.aspect = 16f / 9f;
            overlay.clearFlags = CameraClearFlags.Depth;
            overlay.cullingMask = 1 << OverlayLayer;
            var canvas = new GameObject("Screen labels").transform;
            canvas.SetParent(cameraObject.transform, false);
            canvas.localPosition = Vector3.forward;
            canvas.localScale = Vector3.one * .5f;
            canvas.gameObject.layer = OverlayLayer;
            var selected = VrSurface.Create(canvas, new Vector3(-.98f, -.36f, 0), .64f, .12f, "F4DE23FF", 2);
            selected.gameObject.layer = OverlayLayer;
            AddScreenText(canvas, new Vector3(-.57f, .575f, -.012f), 1.30f, .11f, "You are playing", Color.white);
            AddScreenText(canvas, new Vector3(-.57f, .335f, -.012f), 1.30f, .32f,
                "THE STANLEY PARABLE:\nULTRA DELUXE", Color.white);
            AddScreenText(canvas, new Vector3(-.955f, -.36f, -.014f), .54f, .072f, "Begin the game", Color.black);
            AddScreenText(canvas, new Vector3(-.955f, -.49f, -.014f), .54f, .072f, "Settings", Color.white);
            AddScreenText(canvas, new Vector3(-.955f, -.61f, -.014f), .54f, .072f, "Credits", Color.white);
        }

        private static void AddScreenText(Transform parent, Vector3 position, float width, float height, string value, Color color)
        {
            var text = VrText.Create(parent, position, width, height, color, true, 2, false, true);
            text.gameObject.layer = OverlayLayer;
            text.SetText(value);
            text.BuildNow();
        }

        // Place the actual stereo office around the player. The camera stays free to move.
        public void ShowRoom(Transform head)
        {
            if (head == null || capture == null) return;
            gameObject.SetActive(true);
            // Capture the monitor once, then keep the room and screen in stereo.
            if (DisplayTexture == null) Show(true);
            if (!roomPlaced)
            {
                roomScale = transform.localScale;
                roomPlaced = true;
            }
            transform.localScale = roomScale * 1.65f;
            Vector3 sourcePosition = capture.transform.localPosition;
            Vector3 sourceForward = Vector3.ProjectOnPlane(
                transform.InverseTransformDirection(capture.transform.forward), Vector3.up).normalized;
            Vector3 look = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (look.sqrMagnitude < .5f) look = Vector3.forward;
            if (sourceForward.sqrMagnitude < .5f) sourceForward = Vector3.forward;
            Quaternion yaw = Quaternion.LookRotation(look, Vector3.up) *
                Quaternion.Inverse(Quaternion.LookRotation(sourceForward, Vector3.up));
            transform.rotation = yaw;
            Vector3 offset = yaw * Vector3.Scale(sourcePosition, transform.localScale);
            float floor = head.parent != null ? head.parent.position.y : head.position.y - 1.65f;
            transform.position = new Vector3(head.position.x - offset.x, floor, head.position.z - offset.z);
            roomViewer = head.GetComponent<Camera>();
            if (roomViewer != null) roomViewer.cullingMask |= 1 << Layer;
        }

        public void Hide()
        {
            if (roomViewer != null) roomViewer.cullingMask &= ~(1 << Layer);
            roomViewer = null;
            gameObject.SetActive(false);
            transform.SetPositionAndRotation(originalPosition, originalRotation);
            if (roomPlaced) transform.localScale = roomScale;
            roomPlaced = false;
        }

        private void OnDestroy()
        {
            if (shared == this) shared = null;
            if (first != null) { first.Release(); Destroy(first); }
            if (second != null) { second.Release(); Destroy(second); }
            if (raw != null) { raw.Release(); Destroy(raw); }
            if (screenMaterial != null) Destroy(screenMaterial);
            if (gradeMaterial != null) Destroy(gradeMaterial);
        }
    }
}
