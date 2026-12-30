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
        private sealed class QueuedLine { public string cue; public int owner = -1; }
        private readonly Queue<QueuedLine> queue = new Queue<QueuedLine>();
        private readonly Dictionary<int, int> sceneCounts = new Dictionary<int, int>();
        private int currentOwner = -1;
        public bool ExternalLogic { get; set; }
        public event Action<int> SceneFinished;
        private readonly HashSet<string> scheduledOnce = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> disabled = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Line> lines = new Dictionary<string, Line>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
        private readonly AudioSource voice;
        private readonly Transform map;
        private Vector3 leftPassage, rightPassage;
        private bool hasLeftPassage, hasRightPassage;
        private int selectedPassage;
        private Line currentLine;
        private float remaining, elapsed, captionScale = 1f;
        private bool russianVoice;
        private bool started, paused, openingFinished, suppressCurrentVolumes;
        public string Caption { get; private set; } = "";
        public string ActiveCue { get; private set; } = "";
        public int VolumeCount => volumes.Count;
        public int TriggeredCount { get; private set; }
        public int DisabledCount => disabled.Count;
        public int SelectedPassage => selectedPassage;
        public bool HasBothPassages => hasLeftPassage && hasRightPassage;

        private static readonly string[] Intro = {
            "intro_1_00", "intro_1_01", "intro_1_02", "intro_1_03", "intro_1_04", "intro_1_05", "intro_1_06"
        };
        private static readonly string[] OfficeExit = {
            "intro_2_00", "intro_2_01", "intro_2_02", "intro_2_03", "intro_2_04", "intro_2_05", "intro_2_06"
        };

        public NarrativeDirector(Transform map, AudioSource voiceSource, int mapNumber = 1)
        {
            this.map = map;
            voice = voiceSource;
            russianVoice = PlayerPrefs.GetInt("StanleyQuest.RussianVoice", 1) != 0;
            if (map != null)
            {
                foreach (var child in map.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == "env_soundscape : stanley.twodoors_hallway_left")
                    {
                        leftPassage = map.InverseTransformPoint(child.position);
                        hasLeftPassage = true;
                    }
                    else if (child.name == "rightdoor1_EasyPortal")
                    {
                        rightPassage = map.InverseTransformPoint(child.position) + Vector3.up * .56f;
                        hasRightPassage = true;
                    }
                }
            }
            foreach (string resource in new[] { "Story/Map1Lines", "Story/Map2Lines", "Story/Map3Lines", "Story/Map4Lines", "Story/Map5Lines" })
            {
                var localLines = Resources.Load<TextAsset>(resource);
                if (localLines == null) continue;
                var data = JsonUtility.FromJson<Lines>(localLines.text);
                foreach (var line in data?.lines ?? Array.Empty<Line>())
                    if (!string.IsNullOrEmpty(line.id)) lines[line.id] = line;
            }
            if (mapNumber != 1) return;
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

        public void SetRussianVoice(bool value) => russianVoice = value;

        public void Begin()
        {
            if (started) return;
            started = true;
            remaining = 1.5f;
            foreach (string cue in Intro) Schedule(cue, 0, true);
        }

        // Scene transitions start the destination's own events without replaying the office intro.
        public void BeginLevel()
        {
            started = true;
            openingFinished = true;
        }

        public void OpeningFinished(bool skipped)
        {
            if (!started || openingFinished) return;
            openingFinished = true;
            if (skipped)
            {
                queue.Clear();
                sceneCounts.Clear(); currentOwner = -1;
                pending.Clear();
                suppressCurrentVolumes = true;
                remaining = elapsed = 0;
                currentLine = null;
                ActiveCue = Caption = "";
                if (voice != null && Application.isPlaying)
                {
                    voice.Stop();
                    voice.clip = null;
                }
                // Skipping the opening also skips its follow-up narration.
                // Scene triggers resume when the player enters the office.
                return;
            }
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
            if (openingFinished && map != null && selectedPassage == 0)
            {
                Vector3 local = map.InverseTransformPoint(playerPosition - Vector3.up * .65f);
                if (hasLeftPassage && NearPassage(local, leftPassage)) selectedPassage = 1;
                else if (hasRightPassage && NearPassage(local, rightPassage)) selectedPassage = 2;
            }
            // Test the player's torso height in each original scene volume.
            foreach (var volume in volumes)
            {
                if (!openingFinished || ExternalLogic) break;
                if (!volume.transform.gameObject.activeInHierarchy)
                {
                    volume.inside = false;
                    continue;
                }
                Vector3 local = volume.transform.InverseTransformPoint(playerPosition - Vector3.up * .65f);
                Vector3 d = local - volume.entry.center, half = volume.entry.size * .5f;
                bool inside = Mathf.Abs(d.x) <= half.x && Mathf.Abs(d.y) <= half.y && Mathf.Abs(d.z) <= half.z;
                if (suppressCurrentVolumes)
                {
                    volume.inside = inside;
                    continue;
                }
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
            if (openingFinished) suppressCurrentVolumes = false;
            // Preserve scene event order when several delayed cues become due together.
            for (int i = 0; i < pending.Count;)
            {
                pending[i].delay -= dt;
                if (pending[i].delay > 0) { i++; continue; }
                var due = pending[i];
                pending.RemoveAt(i);
                if (due.kill) KillCue(due.cue);
                else if (!disabled.Contains(due.cue)) queue.Enqueue(new QueuedLine { cue = due.cue });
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
                if (currentOwner >= 0)
                {
                    int owner = currentOwner;
                    currentOwner = -1;
                    if (sceneCounts.TryGetValue(owner, out int count) && --count <= 0)
                    {
                        sceneCounts.Remove(owner);
                        SceneFinished?.Invoke(owner);
                    }
                    else if (sceneCounts.ContainsKey(owner)) sceneCounts[owner] = count;
                }
                if (queue.Count == 0)
                {
                    ActiveCue = ""; Caption = ""; currentLine = null;
                    if (voice != null && Application.isPlaying && voice.isPlaying) voice.Stop();
                    return;
                }
                var next = queue.Dequeue();
                currentOwner = next.owner;
                StartLine(next.cue);
                if (remaining > 0 && budget == 0) break;
            }
            UpdateCaption();
        }

        private static bool NearPassage(Vector3 point, Vector3 center)
        {
            float dx = point.x - center.x, dz = point.z - center.z;
            return Mathf.Abs(point.y - center.y) < 1f && dx * dx + dz * dz < .72f * .72f;
        }

        private void KillCue(string cue)
        {
            disabled.Add(cue);
            pending.RemoveAll(item => string.Equals(item.cue, cue, StringComparison.OrdinalIgnoreCase));
            int count = queue.Count;
            for (int i = 0; i < count; i++)
            {
                var item = queue.Dequeue();
                if (!string.Equals(item.cue, cue, StringComparison.OrdinalIgnoreCase)) queue.Enqueue(item);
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
            else queue.Enqueue(new QueuedLine { cue = cue });
        }

        // A story beat takes over the voice channel immediately. Interrupted
        // scenes are cancelled without firing their completion outputs.
        public void PlayPriorityScene(int owner, string[] cues)
        {
            queue.Clear(); sceneCounts.Clear(); pending.Clear();
            currentOwner = -1; remaining = elapsed = 0; currentLine = null;
            ActiveCue = Caption = "";
            if (voice != null && Application.isPlaying) { voice.Stop(); voice.clip = null; }
            PlayScene(owner, cues);
        }

        public void PlayScene(int owner, string[] cues)
        {
            StopScene(owner);
            if (cues == null || cues.Length == 0) { SceneFinished?.Invoke(owner); return; }
            sceneCounts[owner] = cues.Length;
            foreach (string cue in cues)
                queue.Enqueue(new QueuedLine { cue = cue.ToLowerInvariant(), owner = owner });
        }

        public void StopScene(int owner)
        {
            sceneCounts.Remove(owner);
            int count = queue.Count;
            for (int i = 0; i < count; i++)
            {
                var item = queue.Dequeue();
                if (item.owner != owner) queue.Enqueue(item);
            }
            if (currentOwner != owner) return;
            currentOwner = -1;
            remaining = elapsed = 0;
            currentLine = null;
            ActiveCue = Caption = "";
            if (voice != null && Application.isPlaying) { voice.Stop(); voice.clip = null; }
        }

        private void StartLine(string cue)
        {
            ActiveCue = cue;
            elapsed = 0;
            lines.TryGetValue(cue, out currentLine);
            AudioClip clip = null;
            bool localized = false;
            if (russianVoice)
            {
                clip = StoryVoiceBank.Get(cue, true);
                if (clip == null)
                {
                    string key = "ru:" + cue;
                    if (!clips.TryGetValue(key, out clip))
                        clips[key] = clip = Resources.Load<AudioClip>("StoryVoiceRu/" + cue);
                }
                localized = clip != null;
            }
            if (clip == null)
            {
                clip = StoryVoiceBank.Get(cue, false);
                if (clip == null)
                {
                    string key = "en:" + cue;
                    if (!clips.TryGetValue(key, out clip))
                        clips[key] = clip = Resources.Load<AudioClip>("StoryAudio/" + cue);
                }
            }
            captionScale = localized && currentLine != null && clip.length > 0
                ? currentLine.seconds / clip.length : 1f;
            remaining = clip != null ? clip.length : currentLine != null ? currentLine.seconds : 0;
            // The opening film has fixed visual timing. Keep its authored slots.
            if (localized && cue.StartsWith("intro_1_", StringComparison.Ordinal) && currentLine != null)
                remaining = Mathf.Max(remaining, currentLine.seconds);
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
            float playback = voice != null && Application.isPlaying && voice.isPlaying
                ? voice.time : elapsed;
            foreach (var segment in currentLine.segments)
                if (segment.start <= playback * captionScale) Caption = segment.text ?? "";
        }

        public void Reset()
        {
            started = false; paused = false; openingFinished = false; suppressCurrentVolumes = false;
            remaining = 0; elapsed = 0; currentLine = null;
            selectedPassage = 0;
            Caption = ""; ActiveCue = ""; TriggeredCount = 0;
            queue.Clear(); pending.Clear(); scheduledOnce.Clear(); disabled.Clear();
            sceneCounts.Clear(); currentOwner = -1;
            foreach (var volume in volumes) { volume.inside = false; volume.fired = false; }
            if (voice != null && Application.isPlaying) { voice.Stop(); voice.clip = null; }
        }
    }
}
