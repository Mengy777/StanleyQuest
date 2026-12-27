using UnityEngine;
using UnityEngine.Video;

namespace OfficeQuest
{
    // Present the original opening movie on a stable, world-anchored VR screen.
    public sealed class VrOpening : System.IDisposable
    {
        private GameObject screenRoot;
        private VideoPlayer player;
        private RenderTexture texture;
        private Material screenMaterial, borderMaterial;
        private float elapsed, preparing;
        private bool paused;
        public bool Started { get; private set; }
        public bool Ready { get; private set; }
        public bool Finished { get; private set; }
        public bool Skipped { get; private set; }

        public void Begin(Transform head)
        {
            if (Started) return;
            Started = true;
            var clip = Resources.Load<VideoClip>("StoryVideo/intro");
            var shader = Resources.Load<Shader>("OpeningScreen");
            if (clip == null || shader == null || head == null)
            {
                Debug.LogWarning("[StanleyQuest] Opening movie is unavailable.");
                Finish(false);
                return;
            }
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .1f) forward = Vector3.forward;
            screenRoot = new GameObject("Opening cinema");
            screenRoot.transform.SetPositionAndRotation(head.position + forward * 2.7f,
                Quaternion.LookRotation(forward, Vector3.up));
            borderMaterial = new Material(shader);
            borderMaterial.SetColor("_Color", new Color(.015f, .02f, .025f));
            screenMaterial = new Material(shader);
            MakeQuad("Screen border", new Vector3(0, 0, .012f), 3.35f, 1.91f, borderMaterial);
            MakeQuad("Opening video", Vector3.zero, 3.2f, 1.8f, screenMaterial);
            var prompt = VrText.Create(screenRoot.transform, new Vector3(0, -.985f, -.012f),
                1.2f, .09f, Color.white, false, 1);
            prompt.SetText("Пропустить · триггер");
            texture = new RenderTexture(1280, 720, 0, RenderTextureFormat.ARGB32);
            texture.Create();
            screenMaterial.mainTexture = texture;
            player = screenRoot.AddComponent<VideoPlayer>();
            player.playOnAwake = false;
            player.source = VideoSource.VideoClip;
            player.clip = clip;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = texture;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.waitForFirstFrame = true;
            player.prepareCompleted += Prepared;
            player.errorReceived += Error;
            player.loopPointReached += Ended;
            player.Prepare();
        }

        private void MakeQuad(string name, Vector3 position, float width, float height, Material material)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            quad.transform.SetParent(screenRoot.transform, false);
            quad.transform.localPosition = position;
            quad.transform.localScale = new Vector3(width, height, 1);
            Object.Destroy(quad.GetComponent<Collider>());
            quad.GetComponent<Renderer>().sharedMaterial = material;
        }

        private void Prepared(VideoPlayer source)
        {
            if (Finished) return;
            Ready = true;
            if (!paused) source.Play();
        }

        private void Error(VideoPlayer source, string message)
        {
            Debug.LogWarning("[StanleyQuest] Opening video: " + message);
            Finish(false);
        }

        private void Ended(VideoPlayer source) => Finish(false);

        public void Tick(float deltaTime, bool skip)
        {
            if (!Started || Finished || paused) return;
            float dt = Mathf.Max(0, deltaTime);
            if (!Ready)
            {
                preparing += dt;
                if (preparing > 15f) Finish(false);
                return;
            }
            if (skip) { Skip(); return; }
            elapsed += dt;
            // The original scene changes to the office after 52.5 seconds.
            if (elapsed >= 52.5f) Finish(false);
        }

        public void Skip() { if (Started && !Finished) Finish(true); }

        public void SetPaused(bool value)
        {
            if (paused == value) return;
            paused = value;
            if (player == null || !Ready || Finished) return;
            if (paused) player.Pause(); else player.Play();
        }

        private void Finish(bool skipped)
        {
            if (Finished) return;
            Ready = true;
            Finished = true;
            Skipped = skipped;
            Release();
        }

        private void Release()
        {
            if (player != null)
            {
                player.prepareCompleted -= Prepared;
                player.errorReceived -= Error;
                player.loopPointReached -= Ended;
                player.Stop();
                player.targetTexture = null;
                player = null;
            }
            if (screenRoot != null) Object.Destroy(screenRoot);
            if (texture != null) { texture.Release(); Object.Destroy(texture); }
            if (screenMaterial != null) Object.Destroy(screenMaterial);
            if (borderMaterial != null) Object.Destroy(borderMaterial);
            screenRoot = null; texture = null; screenMaterial = null; borderMaterial = null;
        }

        public void Reset()
        {
            Release();
            Started = Ready = Finished = Skipped = paused = false;
            elapsed = preparing = 0;
        }

        public void Dispose() => Release();
    }
}
