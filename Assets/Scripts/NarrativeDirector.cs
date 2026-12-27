using System;
using System.Collections.Generic;
using UnityEngine;

namespace OfficeQuest
{
    // Plays scene-linked narration in order. Optional local audio lives in Resources/StoryAudio.
    public sealed class NarrativeDirector
    {
        [Serializable] public sealed class Entry
        {
            public string path, name, cue, action;
            public Vector3 center, size;
            public float delay;
            public bool once;
        }
        [Serializable] private sealed class MapEntries { public Entry[] entries; }
        [Serializable] private sealed class Segment { public float start; public string text; }
        [Serializable] private sealed class Line
        {
            public string id, text;
            public float seconds;
            public Segment[] segments;
        }
        [Serializable] private sealed class Lines { public Line[] lines; }

        private sealed class Volume
        {
            public Transform transform;
            public Entry entry;
            public bool inside, fired;
        }
        private sealed class Pending { public string cue; public float delay; public bool kill; }
        private readonly List<Volume> volumes = new List<Volume>();
        private readonly List<Pending> pending = new List<Pending>();
        private readonly Queue<string> queue = new Queue<string>();
        private readonly HashSet<string> scheduledOnce = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Line> lines = new Dictionary<string, Line>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private readonly AudioSource voice;
        private Line currentLine;
        private float remaining, elapsed;
        private bool started, paused, officeOpened;
        public string Caption { get; private set; } = "";
        public string ActiveCue { get; private set; } = "";
        public int VolumeCount => volumes.Count;
        public int TriggeredCount { get; private set; }
        public int DisabledCount => disabled.Count;

        private static readonly string[] Intro = {
            "intro_1_00", "intro_1_01", "intro_1_02", "intro_1_03", "intro_1_04", "intro_1_05", "intro_1_06"
        };
        private static readonly string[] OfficeExit = {
            "intro_2_00", "intro_2_01", "intro_2_02", "intro_2_03", "intro_2_04", "intro_2_05", "intro_2_06"
        };

        public NarrativeDirector(Transform map, AudioSource voiceSource)
        {
            voice = voiceSource;
            var localLines = Resources.Load<TextAsset>("Story/Map1Lines");
            if (localLines != null)
            {
                var data = JsonUtility.FromJson<Lines>(localLines.text);
                foreach (var line in data?.lines ?? Array.Empty<Line>())
                    if (!string.IsNullOrEmpty(line.id)) lines[line.id] = line;
            }
            var source = Resources.Load<TextAsset>("Story/Map1Story");
            if (source == null || map == null) return;
            var entries = JsonUtility.FromJson<MapEntries>(source.text);
            foreach (var entry in entries?.entries ?? Array.Empty<Entry>())
            {
                Transform target = Resolve(map, entry.path);
                if (target == null || target.name != entry.name || string.IsNullOrEmpty(entry.cue))
                {
                    Debug.LogWarning("[Narrative] Missing scene node for " + entry.cue);
                    continue;
                }
                volumes.Add(new Volume { transform = target, entry = entry });
            }
        }

        private static Transform Resolve(Transform root, string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            foreach (string part in path.Split('/'))
            {
                if (!int.TryParse(part, out int index) || index < 0 || index >= root.childCount) return null;
                root = root.GetChild(index);
            }
            return root;
        }

        public void Begin()
        {
            if (started) return;
            started = true;
            foreach (string cue in Intro) Schedule(cue, 0, true);
        }

        public void OfficeDoorOpened()
        {
            if (!started || officeOpened) return;
            officeOpened = true;
            foreach (string cue in OfficeExit) Schedule(cue, 0, true);
        }

        public void SetPaused(bool value)
        {
            if (paused == value) return;
            paused = value;
            if (voice == null || !Application.isPlaying) return;
            if (value) voice.Pause();
            else if (voice.clip != null && remaining > 0) voice.UnPause();
        }

        public void Tick(Vector3 playerPosition, float deltaTime)
        {
            if (!started || paused) return;
            float dt = Mathf.Max(0, deltaTime);
            // Test the player's torso height in each original scene volume.
            foreach (var volume in volumes)
            {
                Vector3 local = volume.transform.InverseTransformPoint(playerPosition - Vector3.up * .65f);
                Vector3 d = local - volume.entry.center, half = volume.entry.size * .5f;
                bool inside = Mathf.Abs(d.x) <= half.x && Mathf.Abs(d.y) <= half.y && Mathf.Abs(d.z) <= half.z;
                if (inside && !volume.inside && (!volume.entry.once || !volume.fired))
                {
                    volume.fired = true;
                    TriggeredCount++;
                    if (volume.entry.action == "kill")
                    {
                        if (volume.entry.delay > 0) pending.Add(new Pending
                            { cue = volume.entry.cue, delay = volume.entry.delay, kill = true });
                        else KillCue(volume.entry.cue);
                    }
                    else Schedule(volume.entry.cue, volume.entry.delay, volume.entry.once);
                }
                volume.inside = inside;
            }
            // Preserve scene event order when several delayed cues become due together.
            for (int i = 0; i < pending.Count;)
            {
                pending[i].delay -= dt;
                if (pending[i].delay > 0) { i++; continue; }
                var due = pending[i];
                pending.RemoveAt(i);
                if (due.kill) KillCue(due.cue);
                else if (!disabled.Contains(due.cue)) queue.Enqueue(due.cue);
            }
            float budget = dt;
            for (int guard = 0; guard < 64; guard++)
            {
                if (remaining > budget)
                {
                    remaining -= budget;
                    elapsed += budget;
                    break;
                }
                budget -= remaining;
                remaining = 0;
                if (queue.Count == 0)
                {
                    ActiveCue = ""; Caption = ""; currentLine = null;
                    if (voice != null && Application.isPlaying && voice.isPlaying) voice.Stop();
                    return;
                }
                StartLine(queue.Dequeue());
                if (remaining > 0 && budget == 0) break;
            }
            UpdateCaption();
        }

        private void KillCue(string cue)
        {
            disabled.Add(cue);
            pending.RemoveAll(item => string.Equals(item.cue, cue, StringComparison.OrdinalIgnoreCase));
            int count = queue.Count;
            for (int i = 0; i < count; i++)
            {
                string item = queue.Dequeue();
                if (!string.Equals(item, cue, StringComparison.OrdinalIgnoreCase)) queue.Enqueue(item);
            }
            if (!string.Equals(ActiveCue, cue, StringComparison.OrdinalIgnoreCase)) return;
            if (voice != null && Application.isPlaying) voice.Stop();
            ActiveCue = ""; Caption = ""; currentLine = null; remaining = 0;
        }

        private void Schedule(string cue, float delay, bool once)
        {
            if (disabled.Contains(cue)) return;
            if (once && !scheduledOnce.Add(cue)) return;
            if (delay > 0) pending.Add(new Pending { cue = cue, delay = delay });
            else queue.Enqueue(cue);
        }

        private void StartLine(string cue)
        {
            ActiveCue = cue;
            elapsed = 0;
            lines.TryGetValue(cue, out currentLine);
            if (!clips.TryGetValue(cue, out AudioClip clip))
            {
                clip = Resources.Load<AudioClip>("StoryAudio/" + cue);
                clips[cue] = clip;
            }
            remaining = clip != null ? clip.length : currentLine != null ? currentLine.seconds : 0;
            if (voice != null && Application.isPlaying)
            {
                voice.Stop();
                voice.clip = clip;
                if (clip != null && !paused) voice.Play();
            }
        }

        private void UpdateCaption()
        {
            Caption = currentLine?.text ?? "";
            if (currentLine?.segments == null) return;
            foreach (var segment in currentLine.segments)
                if (segment.start <= elapsed) Caption = segment.text ?? "";
        }

        public void Reset()
        {
            started = false; paused = false; officeOpened = false; remaining = 0; elapsed = 0; currentLine = null;
            Caption = ""; ActiveCue = ""; TriggeredCount = 0;
            queue.Clear(); pending.Clear(); scheduledOnce.Clear(); disabled.Clear();
            foreach (var volume in volumes) { volume.inside = false; volume.fired = false; }
            if (voice != null && Application.isPlaying) { voice.Stop(); voice.clip = null; }
        }
    }
}
