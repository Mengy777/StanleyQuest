using System;
using System.Collections.Generic;
using UnityEngine;

namespace OfficeQuest
{
    // Short synthesized effects and a small pool of moving spatial ambience sources.
    public sealed class OfficeSoundscape : IDisposable
    {
        public enum Effect { Carpet, Tile, Metal, Door, Button }
        private static readonly Dictionary<Effect, AudioClip[]> effects = new Dictionary<Effect, AudioClip[]>();
        private static AudioClip hum;
        private readonly List<Transform> emitters = new List<Transform>();
        private readonly AudioSource[] sources = new AudioSource[4];
        private readonly float[] nearest = new float[4];
        private readonly Transform[] selected = new Transform[4];
        private readonly RaycastHit[] hits = new RaycastHit[10];
        private readonly GameObject root;
        private readonly AudioSource steps;
        private readonly MapEnvironmentAudio environment;
        private Vector3 lastPosition;
        private float distance, nextScan;
        private bool initialized;
        private int variation;

        public OfficeSoundscape(Transform rig, GameObject map, int mapNumber = 1)
        {
            root = new GameObject("Office soundscape");
            environment = new MapEnvironmentAudio(map, mapNumber, root.transform);
            steps = root.AddComponent<AudioSource>();
            steps.playOnAwake = false;
            steps.spatialBlend = .8f;
            steps.minDistance = .6f;
            steps.maxDistance = 8;
            steps.volume = .55f;
            if (map != null && !environment.Available)
                foreach (var filter in map.GetComponentsInChildren<MeshFilter>(true))
                {
                    string name = filter.name.ToLowerInvariant();
                    if (name.Contains("computer_monitor") || name.Contains("fluorescent"))
                        emitters.Add(filter.transform);
                }
            for (int i = 0; i < sources.Length; i++)
            {
                var go = new GameObject("Office ambience " + i);
                go.transform.SetParent(root.transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false; s.loop = true; s.spatialBlend = 1;
                s.minDistance = .7f; s.maxDistance = 7; s.volume = 0;
                sources[i] = s;
            }
            if (hum == null && !environment.Available) hum = MakeHum();
        }

        public void Tick(Vector3 position, bool grounded, float movement, float dt)
        {
            if (!initialized || Vector3.Distance(position, lastPosition) > 1f)
            { lastPosition = position; distance = 0; initialized = true; }
            Vector3 delta = position - lastPosition; delta.y = 0;
            lastPosition = position;
            if (grounded && movement > .08f)
            {
                distance += delta.magnitude;
                if (distance >= .68f)
                {
                    distance %= .68f;
                    Effect surface = FloorAt(position);
                    steps.transform.position = position + Vector3.up * .08f;
                    steps.PlayOneShot(Clip(surface, variation++));
                }
            }
            else distance = 0;
            if (environment.Available) { environment.Tick(position, dt); return; }
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + .5f;
                for (int i = 0; i < nearest.Length; i++)
                { nearest[i] = 64; selected[i] = null; }
                foreach (var emitter in emitters)
                {
                    if (emitter == null || !emitter.gameObject.activeInHierarchy) continue;
                    float d = (emitter.position - position).sqrMagnitude;
                    for (int i = 0; i < nearest.Length; i++)
                    {
                        if (d >= nearest[i]) continue;
                        for (int j = nearest.Length - 1; j > i; j--)
                        { nearest[j] = nearest[j - 1]; selected[j] = selected[j - 1]; }
                        nearest[i] = d; selected[i] = emitter; break;
                    }
                }
            }
            for (int i = 0; i < sources.Length; i++)
            {
                var s = sources[i];
                if (selected[i] == null) { s.volume = Mathf.MoveTowards(s.volume, 0, dt); continue; }
                s.transform.position = selected[i].position;
                if (!s.isPlaying) { s.clip = hum; s.Play(); }
                float volume = .16f * Mathf.Clamp01(1 - Mathf.Sqrt(nearest[i]) / 8);
                s.volume = Mathf.MoveTowards(s.volume, volume, dt * .3f);
            }
        }

        private Effect FloorAt(Vector3 p)
        {
            int count = Physics.RaycastNonAlloc(p + Vector3.up * .25f, Vector3.down, hits, .7f,
                HandAnatomy.RayMask, QueryTriggerInteraction.Ignore);
            float nearestDistance = float.PositiveInfinity;
            string name = "";
            for (int i = 0; i < count; i++)
            {
                var h = hits[i];
                if (h.collider is CharacterController || h.collider.attachedRigidbody != null ||
                    h.normal.y < .6f || h.distance >= nearestDistance) continue;
                nearestDistance = h.distance; name = h.collider.name.ToLowerInvariant();
            }
            if (name.Contains("metal") || name.Contains("elevator") || name.Contains("train")) return Effect.Metal;
            if (name.Contains("tile") || name.Contains("concrete") || name.Contains("bath")) return Effect.Tile;
            return Effect.Carpet;
        }

        public void Stop()
        {
            initialized = false;
            environment.Stop();
            if (steps != null) steps.Stop();
            foreach (var s in sources) if (s != null) { s.Stop(); s.volume = 0; }
        }

        public static void PlayAt(Vector3 position, Effect effect, float volume = .45f)
        {
            if (Application.isPlaying) AudioSource.PlayClipAtPoint(Clip(effect, 0), position, volume);
        }

        private static AudioClip Clip(Effect effect, int variant)
        {
            if (!effects.TryGetValue(effect, out var clips))
            {
                clips = new[] { MakeEffect(effect, 17), MakeEffect(effect, 83) };
                effects.Add(effect, clips);
            }
            return clips[variant & 1];
        }

        private static AudioClip MakeEffect(Effect effect, uint seed)
        {
            const int rate = 24000;
            float duration = effect == Effect.Door ? .55f : effect == Effect.Button ? .09f : .26f;
            var samples = new float[(int)(rate * duration)];
            float low = 0, previous = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)rate, u = t / duration;
                seed = unchecked(seed * 1664525u + 1013904223u);
                float noise = (seed >> 8) / 8388607.5f - 1;
                low += .065f * (noise - low);
                float high = noise - previous; previous = noise;
                float env = Mathf.Clamp01(t / .008f) * Mathf.Exp(-u * (effect == Effect.Door ? 2.5f : 5f));
                float tone = effect == Effect.Metal ? 210 : effect == Effect.Button ? 780 : 76;
                float signal = effect == Effect.Carpet ? low * 1.3f :
                    effect == Effect.Tile ? low + high * .10f : effect == Effect.Door ?
                    low * 1.5f + Mathf.Sin(t * 2 * Mathf.PI * 95) * .08f :
                    low + Mathf.Sin(t * 2 * Mathf.PI * tone) * .23f;
                samples[i] = Mathf.Clamp(signal * env * (1 - u), -.8f, .8f);
            }
            var clip = AudioClip.Create(effect.ToString(), samples.Length, 1, rate, false);
            clip.SetData(samples, 0); return clip;
        }

        private static AudioClip MakeHum()
        {
            const int rate = 24000;
            var data = new float[rate];
            uint seed = 13; float noise = 0;
            for (int i = 0; i < rate; i++)
            {
                float t = i / (float)rate;
                seed = unchecked(seed * 1664525u + 1013904223u);
                noise += .035f * ((seed >> 8) / 8388607.5f - 1 - noise);
                data[i] = .055f * Mathf.Sin(2 * Mathf.PI * 60 * t) +
                    .018f * Mathf.Sin(2 * Mathf.PI * 120 * t) + .045f * noise;
            }
            var clip = AudioClip.Create("Office electrical hum", rate, 1, rate, false);
            clip.SetData(data, 0); return clip;
        }

        public void Dispose() { if (root != null) UnityEngine.Object.Destroy(root); }
    }
}
