using System;
using System.Collections.Generic;
using UnityEngine;

namespace OfficeQuest
{
    // A small voice pool keeps distant authored soundscapes inexpensive.
    public sealed class MapEnvironmentAudio
    {
        [Serializable] private sealed class Emitter
        {
            public string path, clip;
            public float volume, pitch, distance;
        }
        [Serializable] private sealed class Catalog { public Emitter[] emitters; }
        private sealed class Slot { public AudioSource source; public int current = -1; }
        private readonly Emitter[] emitters;
        private readonly Transform[] anchors;
        private readonly Slot[] slots = new Slot[6];
        private readonly int[] nearest = new int[6];
        private readonly float[] distances = new float[6];
        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private float nextScan;
        public bool Available => emitters.Length != 0;

        public MapEnvironmentAudio(GameObject map, int number, Transform parent)
        {
            var asset = Resources.Load<TextAsset>("Story/Map" + number + "Environment");
            emitters = asset != null ? JsonUtility.FromJson<Catalog>(asset.text)?.emitters ?? Array.Empty<Emitter>()
                : Array.Empty<Emitter>();
            anchors = new Transform[emitters.Length];
            for (int i = 0; i < emitters.Length; i++)
                anchors[i] = MapLogicData.Resolve(map != null ? map.transform : null, emitters[i].path);
            if (!Available) return;
            for (int i = 0; i < slots.Length; i++)
            {
                var go = new GameObject("Room ambience " + i);
                go.transform.SetParent(parent, false);
                var source = go.AddComponent<AudioSource>();
                source.playOnAwake = false; source.loop = true; source.spatialBlend = 1;
                source.volume = 0; source.rolloffMode = AudioRolloffMode.Linear;
                slots[i] = new Slot { source = source };
                nearest[i] = -1;
            }
        }

        public void Tick(Vector3 position, float dt)
        {
            if (!Available) return;
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + .4f;
                for (int i = 0; i < nearest.Length; i++) { nearest[i] = -1; distances[i] = float.PositiveInfinity; }
                for (int n = 0; n < emitters.Length; n++)
                {
                    var anchor = anchors[n];
                    if (anchor == null || !anchor.gameObject.activeInHierarchy) continue;
                    float d = (anchor.position - position).sqrMagnitude;
                    if (d > emitters[n].distance * emitters[n].distance) continue;
                    for (int i = 0; i < nearest.Length; i++)
                    {
                        if (d >= distances[i]) continue;
                        for (int j = nearest.Length - 1; j > i; j--)
                        { nearest[j] = nearest[j-1]; distances[j] = distances[j-1]; }
                        nearest[i] = n; distances[i] = d; break;
                    }
                }
            }
            for (int i = 0; i < slots.Length; i++)
            {
                var slot = slots[i]; var source = slot.source; int wanted = nearest[i];
                if (slot.current != wanted)
                {
                    source.volume = Mathf.MoveTowards(source.volume, 0, dt * 2);
                    if (source.volume > .001f) continue;
                    source.Stop(); slot.current = wanted;
                    if (wanted >= 0)
                    {
                        var e = emitters[wanted];
                        if (!clips.TryGetValue(e.clip, out var clip))
                            clips[e.clip] = clip = Resources.Load<AudioClip>("EnvironmentAudio/" + e.clip);
                        source.clip = clip; source.pitch = e.pitch;
                        source.minDistance = Mathf.Max(1, e.distance * .12f);
                        source.maxDistance = e.distance;
                        if (clip != null) source.Play();
                    }
                }
                if (slot.current < 0 || anchors[slot.current] == null) continue;
                source.transform.position = anchors[slot.current].position;
                source.volume = Mathf.MoveTowards(source.volume, emitters[slot.current].volume, dt * 2);
            }
        }

        public void Stop()
        {
            foreach (var slot in slots)
                if (slot != null) { slot.source.Stop(); slot.source.volume = 0; slot.current = -1; }
            nextScan = 0;
        }
    }
}
