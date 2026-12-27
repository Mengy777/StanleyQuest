using System;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Video;

namespace OfficeQuest
{
    // Start the story only after the first video frame is visible.
    public sealed class VrOpening : IDisposable
    {
        private const float Duration = 52.5f;
        private GameObject screenRoot;
        private Transform viewer;
        private VideoPlayer player;
        private RenderTexture texture;
        private Material screenMaterial, borderMaterial;
        private VrText prompt;
        private IntroFrames frames;
        private UnityWebRequest request;
        private float elapsed, preparing;
        private bool paused;
        public bool Started { get; private set; }
        public bool Ready { get; private set; }
        public bool Finished { get; private set; }
        public bool Skipped { get; private set; }
        public bool Failed { get; private set; }

        public void Begin(Transform head)
        {
            if (Started) return;
            Started = true;
            var shader = Resources.Load<Shader>("OpeningScreen");
            if (head == null || shader == null)
            {
                Failed = true;
                Debug.LogError("[StanleyQuest] Cannot create the opening screen.");
                return;
            }
            viewer = head;
            screenRoot = new GameObject("Opening cinema");
            CenterScreen();
            borderMaterial = new Material(shader);
            borderMaterial.SetColor("_Color", new Color(.015f, .02f, .025f));
            screenMaterial = new Material(shader);
            screenMaterial.mainTexture = Texture2D.blackTexture;
            MakeQuad("Screen border", new Vector3(0, 0, .012f), 3.35f, 1.91f, borderMaterial);
            MakeQuad("Opening video", Vector3.zero, 3.2f, 1.8f, screenMaterial);
            prompt = VrText.Create(screenRoot.transform, new Vector3(0, -.985f, -.012f),
                1.8f, .09f, Color.white, false, 1);
            prompt.SetText("Загрузка вступления · триггер — пропустить");
            try { PrepareSource(); }
            catch (Exception error) { UseFrames("Source: " + error.Message); }
        }

        private void CenterScreen()
        {
            if (viewer == null || screenRoot == null) return;
            Vector3 forward = viewer.forward.normalized;
            if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
            Vector3 up = Mathf.Abs(Vector3.Dot(forward, Vector3.up)) > .98f ? viewer.up : Vector3.up;
            screenRoot.transform.SetPositionAndRotation(viewer.position + forward * 2.7f,
                Quaternion.LookRotation(forward, up));
        }

        private void MakeQuad(string name, Vector3 position, float width, float height, Material material)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            quad.transform.SetParent(screenRoot.transform, false);
            quad.transform.localPosition = position;
            quad.transform.localScale = new Vector3(width, height, 1);
            UnityEngine.Object.Destroy(quad.GetComponent<Collider>());
            quad.GetComponent<Renderer>().sharedMaterial = material;
        }

        private static string StreamingVideo => Application.streamingAssetsPath.TrimEnd('/') + "/StanleyQuest/intro.mp4";
#if UNITY_ANDROID && !UNITY_EDITOR
        private static string CachedVideo => Path.Combine(Application.persistentDataPath, "stanley-intro-v2.mp4");
#endif

        private void PrepareSource()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (File.Exists(CachedVideo) && new FileInfo(CachedVideo).Length > 1024)
            {
                StartNative(new Uri("file://" + CachedVideo).AbsoluteUri);
                return;
            }
            string temporary = CachedVideo + ".tmp";
            if (File.Exists(temporary)) File.Delete(temporary);
            request = new UnityWebRequest(StreamingVideo, UnityWebRequest.kHttpVerbGET);
            request.downloadHandler = new DownloadHandlerFile(temporary) { removeFileOnAbort = true };
            request.SendWebRequest();
#else
            if (!File.Exists(StreamingVideo)) { UseFrames("Streaming video is missing."); return; }
            StartNative(new Uri(Path.GetFullPath(StreamingVideo)).AbsoluteUri);
#endif
        }

        private void StartNative(string url)
        {
            texture = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32);
            texture.Create();
            screenMaterial.mainTexture = texture;
            player = screenRoot.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.Url;
            player.url = url;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = texture;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.waitForFirstFrame = true;
            player.sendFrameReadyEvents = true;
            player.prepareCompleted += Prepared;
            player.frameReady += FirstFrame;
            player.errorReceived += Error;
            player.loopPointReached += Ended;
            player.Prepare();
        }

        private void Prepared(VideoPlayer source) { if (!paused) source.Play(); }
        private void FirstFrame(VideoPlayer source, long frame)
        {
            if (Ready || Finished || Failed) return;
            CenterScreen();
            source.sendFrameReadyEvents = false;
            Ready = true;
            prompt?.SetText("Пропустить · триггер");
            Debug.Log("[StanleyQuest] Opening video first frame displayed.");
        }
        private void Error(VideoPlayer source, string message) => UseFrames("Video decoder: " + message);
        private void Ended(VideoPlayer source) => Finish(false);

        private void UseFrames(string reason)
        {
            if (Finished || Failed || frames != null) return;
            Debug.LogWarning("[StanleyQuest] Using opening frames. " + reason);
            StopNative();
            frames = new IntroFrames();
            if (frames.Load() && frames.Show(elapsed))
            {
                if (!Ready) CenterScreen();
                screenMaterial.mainTexture = frames.Texture;
                Ready = true;
                prompt?.SetText("Пропустить · триггер");
                return;
            }
            frames.Dispose();
            frames = null;
            Ready = false;
            Failed = true;
            if (screenMaterial != null) screenMaterial.mainTexture = Texture2D.blackTexture;
            prompt?.SetText("Ошибка вступления · триггер — пропустить");
            Debug.LogError("[StanleyQuest] Opening video and frame sequence are unavailable.");
        }

        public void Tick(float deltaTime, bool skip)
        {
            if (!Started || Finished || paused) return;
            if (skip) { Skip(); return; }
            float dt = Mathf.Max(0, deltaTime);
            if (!Ready)
            {
                if (Failed) return;
                preparing += dt;
#if UNITY_ANDROID && !UNITY_EDITOR
                if (request != null && request.isDone)
                {
                    bool success = request.result == UnityWebRequest.Result.Success;
                    string error = request.error;
                    request.Dispose(); request = null;
                    if (success)
                    {
                        try
                        {
                            string temporary = CachedVideo + ".tmp";
                            if (File.Exists(CachedVideo)) File.Delete(CachedVideo);
                            File.Move(temporary, CachedVideo);
                            StartNative(new Uri("file://" + CachedVideo).AbsoluteUri);
                        }
                        catch (Exception ex) { UseFrames("Video cache: " + ex.Message); }
                    }
                    else UseFrames("Streaming assets: " + error);
                }
#endif
                if (player != null && player.isPrepared && player.frame >= 0)
                    FirstFrame(player, player.frame);
                if (!Ready && preparing > 12f) UseFrames("First frame timed out.");
                return;
            }
            elapsed += dt;
            if (frames != null && !frames.Show(elapsed))
            {
                Failed = true; Ready = false;
                prompt?.SetText("Ошибка кадра · триггер — пропустить");
                return;
            }
            if (elapsed >= Duration) Finish(false);
        }

        public void Skip() { if (Started && !Finished) Finish(true); }

        public void SetPaused(bool value)
        {
            if (paused == value) return;
            paused = value;
            if (screenRoot != null)
                foreach (var renderer in screenRoot.GetComponentsInChildren<Renderer>(true))
                    renderer.enabled = !paused;
            if (player == null || !player.isPrepared || Finished) return;
            if (paused) player.Pause(); else player.Play();
        }

        private void Finish(bool skipped)
        {
            if (Finished) return;
            Ready = Finished = true;
            Skipped = skipped;
            Release();
        }

        private void StopNative()
        {
            if (player != null)
            {
                player.prepareCompleted -= Prepared;
                player.frameReady -= FirstFrame;
                player.errorReceived -= Error;
                player.loopPointReached -= Ended;
                player.Stop();
                player.targetTexture = null;
                UnityEngine.Object.Destroy(player);
                player = null;
            }
            if (texture != null)
            {
                texture.Release(); UnityEngine.Object.Destroy(texture); texture = null;
            }
            if (request != null) { request.Dispose(); request = null; }
        }

        private void Release()
        {
            StopNative();
            frames?.Dispose(); frames = null;
            if (screenRoot != null) UnityEngine.Object.Destroy(screenRoot);
            if (screenMaterial != null) UnityEngine.Object.Destroy(screenMaterial);
            if (borderMaterial != null) UnityEngine.Object.Destroy(borderMaterial);
            screenRoot = null; viewer = null; screenMaterial = null; borderMaterial = null; prompt = null;
        }

        public void Reset()
        {
            Release();
            Started = Ready = Finished = Skipped = Failed = paused = false;
            elapsed = preparing = 0;
        }

        public void Dispose() => Release();
    }
}
