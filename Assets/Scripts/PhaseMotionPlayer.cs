using System;
using System.Collections.Generic;
using UnityEngine;

namespace OfficeQuest
{
    // Plays only transform curves exported from simple authored Animator states.
    // Unsupported states remain untouched.
    public sealed class PhaseMotionPlayer
    {
        [Serializable] private sealed class Key { public float t, a, b, c, d; }
        [Serializable] private sealed class Channel { public Key[] keys; }
        [Serializable] private sealed class Track
        {
            public string path;
            public int attribute;
            public Channel[] channels;
            [NonSerialized] public Transform transform;
        }
        [Serializable] private sealed class Clip
        {
            public int target;
            public string name;
            public float seconds;
            public Track[] tracks;
        }
        [Serializable] private sealed class Catalog { public Clip[] clips; }
        private sealed class Playing { public Clip clip; public float time; }
        private readonly Dictionary<int, Dictionary<string, Clip>> clips = new Dictionary<int, Dictionary<string, Clip>>();
        private readonly Dictionary<int, Playing> playing = new Dictionary<int, Playing>();
        private readonly List<int> finished = new List<int>();

        public PhaseMotionPlayer(Transform root, int number)
        {
            var asset = Resources.Load<TextAsset>("Story/Map" + number + "Motion");
            if (asset == null) return;
            var catalog = JsonUtility.FromJson<Catalog>(asset.text);
            var paths = new Dictionary<string, Transform>();
            foreach (var clip in catalog?.clips ?? Array.Empty<Clip>())
            {
                if (!clips.TryGetValue(clip.target, out var states))
                    clips[clip.target] = states = new Dictionary<string, Clip>(StringComparer.OrdinalIgnoreCase);
                states[clip.name] = clip;
                foreach (var track in clip.tracks ?? Array.Empty<Track>())
                {
                    if (!paths.TryGetValue(track.path, out var tr))
                        paths[track.path] = tr = MapLogicData.Resolve(root, track.path);
                    track.transform = tr;
                }
            }
        }

        public void Play(int target, string name)
        {
            if (string.IsNullOrEmpty(name) || !clips.TryGetValue(target, out var states) ||
                !states.TryGetValue(name, out var clip)) return;
            playing[target] = new Playing { clip = clip };
            Apply(clip, 0);
        }

        public void Tick(float dt)
        {
            finished.Clear();
            foreach (var entry in playing)
            {
                var state = entry.Value;
                state.time = Mathf.Min(state.clip.seconds, state.time + Mathf.Max(0, dt));
                Apply(state.clip, state.time);
                if (state.time >= state.clip.seconds) finished.Add(entry.Key);
            }
            foreach (int target in finished) playing.Remove(target);
        }

        private static float Evaluate(Channel channel, float time)
        {
            var keys = channel.keys;
            if (keys == null || keys.Length == 0) return 0;
            if (time <= keys[0].t) return keys[0].d;
            if (time >= keys[keys.Length - 1].t) return keys[keys.Length - 1].d;
            int low = 0, high = keys.Length - 1;
            while (high - low > 1)
            {
                int mid = (low + high) / 2;
                if (keys[mid].t <= time) low = mid; else high = mid;
            }
            var key = keys[low];
            float x = time - key.t;
            return ((key.a * x + key.b) * x + key.c) * x + key.d;
        }

        private static void Apply(Clip clip, float time)
        {
            foreach (var track in clip.tracks)
            {
                var tr = track.transform;
                var ch = track.channels;
                if (tr == null || ch == null || ch.Length < 3) continue;
                float x = Evaluate(ch[0], time), y = Evaluate(ch[1], time), z = Evaluate(ch[2], time);
                switch (track.attribute)
                {
                    case 1: tr.localPosition = new Vector3(x, y, z); break;
                    case 2:
                        if (ch.Length == 4)
                        {
                            var q = new Quaternion(x, y, z, Evaluate(ch[3], time));
                            if (Quaternion.Dot(q, q) > .000001f) tr.localRotation = q.normalized;
                        }
                        break;
                    case 3: tr.localScale = new Vector3(x, y, z); break;
                    case 4: tr.localRotation = Quaternion.Euler(x, y, z); break;
                }
            }
        }
    }
}
