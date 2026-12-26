using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace OfficeQuest
{
    // An original interaction test room. No commercial game data is included.
    public sealed class OfficeBootstrap : MonoBehaviour
    {
        private Transform rig, head, leftHand, rightHand;
        private Camera view;
        private CharacterController body;
        private TextMesh subtitle, hint;
        private LineRenderer pointer;
        private OfficeAction focused;
        private readonly List<SwingDoor> doors = new List<SwingDoor>();
        private readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        private readonly List<XRInputSubsystem> inputSubsystems = new List<XRInputSubsystem>();
        private Font font;
        private AudioSource audioSource;
        private AudioClip clickSound;
        private float yaw, pitch, subtitleUntil, turnCooldown;
        private bool floorOrigin, previousLeft, previousRight;
        private int choice;
        private const float EyeHeight = 1.65f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartRoom()
        {
            if (FindFirstObjectByType<OfficeBootstrap>() != null) return;
            new GameObject("Office Quest Runtime").AddComponent<OfficeBootstrap>();
        }

        private void Awake()
        {
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            rig = new GameObject("Player rig").transform;
            rig.position = new Vector3(0, 0, -4.5f);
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
            view.farClipPlane = 60f;
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = new Color(0.12f, 0.18f, 0.22f);
            head.gameObject.AddComponent<AudioListener>();
            leftHand = MakeHand("Left hand", "69C9BE");
            rightHand = MakeHand("Right hand", "F1B878");
            var lineObject = new GameObject("Interaction ray");
            pointer = lineObject.AddComponent<LineRenderer>();
            pointer.positionCount = 2;
            pointer.startWidth = 0.008f;
            pointer.endWidth = 0.004f;
            pointer.useWorldSpace = true;
            pointer.material = new Material(Shader.Find("Sprites/Default"));
            pointer.startColor = new Color(0.6f, 1f, 0.92f, 0.85f);
            pointer.endColor = new Color(0.6f, 1f, 0.92f, 0.6f);
            subtitle = Label(head, "", new Vector3(0, -0.39f, 1.45f), 0.035f, "FFF1D6");
            hint = Label(head, "", new Vector3(0, -0.48f, 1.45f), 0.024f, "80E1D2");
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            audioSource.spatialBlend = 0f;
            clickSound = MakeClick();
            BuildRoom();
            Say("Office 04. Two doors are available. Your choice is entirely yours.");
        }

        private void Start()
        {
            SubsystemManager.GetSubsystems(inputSubsystems);
            foreach (var subsystem in inputSubsystems)
                if (subsystem.running && subsystem.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor))
                    floorOrigin = true;
        }

        private void Update()
        {
            var hmd = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            bool xr = XRSettings.isDeviceActive && hmd.isValid;
            Vector2 movement = Vector2.zero;
            bool interact = false;
            Transform aim = head;

            if (xr)
            {
                ApplyPose(hmd, head);
                var left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
                var right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
                leftHand.gameObject.SetActive(left.isValid);
                rightHand.gameObject.SetActive(right.isValid);
                if (left.isValid) ApplyPose(left, leftHand);
                if (right.isValid) ApplyPose(right, rightHand);
                left.TryGetFeatureValue(CommonUsages.primary2DAxis, out movement);
                right.TryGetFeatureValue(CommonUsages.primary2DAxis, out Vector2 turn);
                turnCooldown -= Time.deltaTime;
                if (Mathf.Abs(turn.x) < 0.3f) turnCooldown = 0;
                if (Mathf.Abs(turn.x) > 0.7f && turnCooldown <= 0)
                {
                    TurnAroundHead(Mathf.Sign(turn.x) * 30f);
                    turnCooldown = 0.35f;
                }
                left.TryGetFeatureValue(CommonUsages.triggerButton, out bool lt);
                right.TryGetFeatureValue(CommonUsages.triggerButton, out bool rt);
                interact = (lt && !previousLeft) || (rt && !previousRight);
                aim = right.isValid ? rightHand : left.isValid ? leftHand : head;
                previousLeft = lt;
                previousRight = rt;
            }
            else
            {
                leftHand.gameObject.SetActive(false);
                rightHand.gameObject.SetActive(false);
                var keys = Keyboard.current;
                var mouse = Mouse.current;
                if (keys != null)
                {
                    movement.x = (keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0);
                    movement.y = (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0);
                    interact = keys.eKey.wasPressedThisFrame;
                    if (keys.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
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
            }

            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f) forward = rig.forward;
            Vector3 rightDir = Vector3.Cross(Vector3.up, forward);
            body.center = new Vector3(head.localPosition.x, 0.85f, head.localPosition.z);
            Vector3 step = (forward * movement.y + rightDir * movement.x);
            if (step.magnitude > 1) step.Normalize();
            body.Move((step * 1.65f + Vector3.down * 0.4f) * Time.deltaTime);
            Vector3 origin = aim.position;
            Vector3 end = origin + aim.forward * 4f;
            focused = null;
            if (Physics.Raycast(origin, aim.forward, out RaycastHit hit, 4f, ~0, QueryTriggerInteraction.Ignore))
            {
                end = hit.point;
                focused = hit.collider.GetComponentInParent<OfficeAction>();
            }
            pointer.enabled = xr || Cursor.lockState == CursorLockMode.Locked;
            pointer.SetPosition(0, origin);
            pointer.SetPosition(1, end);
            hint.text = focused != null ? (xr ? "Trigger  /  " : "E  /  ") + focused.Prompt : "";
            if (interact && focused != null)
            {
                audioSource.PlayOneShot(clickSound, 0.3f);
                focused.InvokeAction();
            }
            if (Time.time > subtitleUntil) subtitle.text = "";
        }

        private void ApplyPose(InputDevice device, Transform target)
        {
            if (device.TryGetFeatureValue(CommonUsages.devicePosition, out Vector3 pos))
                target.localPosition = pos + (floorOrigin ? Vector3.zero : Vector3.up * EyeHeight);
            if (device.TryGetFeatureValue(CommonUsages.deviceRotation, out Quaternion rot))
                target.localRotation = rot;
        }

        private void TurnAroundHead(float degrees)
        {
            Vector3 pivot = head.position;
            rig.RotateAround(pivot, Vector3.up, degrees);
        }

        private void Say(string line)
        {
            subtitle.text = line;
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

        private Transform MakeHand(string name, string color)
        {
            var hand = new GameObject(name).transform;
            hand.SetParent(rig, false);
            Shape(PrimitiveType.Sphere, "Controller", hand, Vector3.zero, new Vector3(0.075f, 0.065f, 0.13f), color, false);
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
            obj.GetComponent<Renderer>().sharedMaterial = MaterialFor(color);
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
