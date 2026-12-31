using UnityEngine;
using UnityEngine.SceneManagement;

namespace OfficeQuest
{
    // Carries the continuation across a single scene load, with a head-locked
    // cover so the player never sees a partially initialized scene.
    public sealed class StoryTransition : MonoBehaviour
    {
        private static bool continuation;
        private static StoryTransition instance;
        private Material cover;
        private VrText label;
        private Camera viewer;
        private bool loaded;
        private float elapsed;

        public static void Begin(bool resume = true)
        {
            continuation = resume;
            if (instance != null) return;
            var root = new GameObject("Story transition");
            DontDestroyOnLoad(root);
            instance = root.AddComponent<StoryTransition>();
        }

        public static bool ConsumeContinuation()
        {
            bool result = continuation;
            continuation = false;
            return result;
        }

        private void Awake()
        {
            var panel = VrSurface.Create(transform, Vector3.forward * .6f, 30, 30, "000000FF", 100);
            cover = new Material(panel.sharedMaterial);
            panel.sharedMaterial = cover;
            label = VrText.Create(transform, Vector3.forward * 2, 2, .18f, Color.white);
            label.SetText("Загрузка…");
            SceneManager.sceneLoaded += Loaded;
        }

        private void Loaded(Scene scene, LoadSceneMode mode)
        {
            loaded = true;
            elapsed = 0;
            viewer = null;
        }

        private void LateUpdate()
        {
            if (viewer == null) viewer = Camera.main;
            if (viewer != null) transform.SetPositionAndRotation(viewer.transform.position, viewer.transform.rotation);
            if (!loaded) return;
            elapsed += Time.unscaledDeltaTime;
            if (elapsed < .35f) return;
            label.gameObject.SetActive(false);
            cover.SetColor("_Color", new Color(0, 0, 0, 1 - Mathf.Clamp01((elapsed - .35f) / .45f)));
            if (elapsed >= .8f) Destroy(gameObject);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= Loaded;
            if (instance == this) instance = null;
            if (cover != null) Destroy(cover);
        }
    }
}
