using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace OfficeQuest
{
    // Runs the exported Map 1 inputs and outputs. Unsupported entities are
    // omitted by the exporter, so a link can never invoke arbitrary code.
    public sealed class MapLogicRuntime : IDisposable
    {
        private sealed class State
        {
            public MapLogicData.Entity spec;
            public Transform transform;
            public Transform[] shapeTransforms;
            public Bounds triggerBounds;
            public bool hasBounds, movingBounds;
            public ImportedHingedDoor door;
            public ImportedLinearMover mover;
            public ImportedTrackTrain train;
            public ControlPanelButton button;
            public bool enabled, locked, inside, fired, killed;
            public float value, resetAt;
            public int shuffleIndex;
            public readonly List<int> shuffle = new List<int>();
        }
        private sealed class Delivery
        {
            public State target;
            public int input;
            public float due;
            public string parameter;
            public float? value;
        }

        private readonly Dictionary<int, State> states = new Dictionary<int, State>();
        private readonly List<State> triggers = new List<State>();
        private readonly List<State> movers = new List<State>();
        private readonly List<State> resetting = new List<State>();
        private readonly List<Delivery> deliveries = new List<Delivery>();
        private readonly HashSet<MapLogicData.Link> firedLinks = new HashSet<MapLogicData.Link>();
        private readonly List<Action> unsubscribe = new List<Action>();
        private readonly NarrativeDirector narrative;
        private readonly OfficePortals portals;
        private readonly MapPhaseRuntime phases;
        private readonly System.Random random = new System.Random(427);
        private float time;
        private bool begun, suppressFirst, draining;
        private BossKeypad bossKeypad;
        private State bossCorrect, bossWrong;
        private AudioSource fireplaceAudio;
        private float fireplaceSoundAt = -1;
        private static Material monitorMaterial;
        private static readonly MaterialPropertyBlock monitorProperties = new MaterialPropertyBlock();
        private bool controlRoom;
        private float controlLight, controlLightTarget;
        private Vector4 controlLightPosition;
        public bool FireplaceSoundPlayed { get; private set; }
        public int EntityCount => states.Count;
        public int FiredTriggers { get; private set; }
        public bool MovementLocked { get; private set; }
        public bool TurnLocked { get; private set; }
        public event Action<string> LevelChangeRequested;
        public event Action<bool> SceneRestartRequested;
        public event Action<Transform, Transform> TeleportRequested;

        // Translate only known narrative commands. Never execute the source's
        // console command strings or scripts.
        public void ApplyStoryCommand(string command)
        {
            string verb = (command ?? "").Trim().Split(' ')[0].ToLowerInvariant();
            switch (verb)
            {
                case "tsp_freezemovement": MovementLocked = true; break;
                case "tsp_freezeview": TurnLocked = true; break;
                case "tsp_unfreezestanley": MovementLocked = TurnLocked = false; break;
                case "tsp_reload": SceneRestartRequested?.Invoke(false); break;
                case "tsp_mainmenu": SceneRestartRequested?.Invoke(true); break;
            }
        }

        public MapLogicRuntime(Transform root, MapLogicData data, NarrativeDirector narrative, OfficePortals portals, int mapNumber = 1)
        {
            this.narrative = narrative;
            this.portals = portals;
            if (root == null || data?.entities == null) return;
            controlRoom = root.name == "Map 2 local geometry";
            foreach (var spec in data.entities)
            {
                var transform = MapLogicData.Resolve(root, spec.path);
                if (transform == null || transform.name != spec.name)
                {
                    Debug.LogWarning("[MapLogic] Missing " + spec.name);
                    continue;
                }
                var state = new State { spec = spec, transform = transform,
                    door = transform.GetComponent<ImportedHingedDoor>() };
                if (spec.kind == "trigger" || spec.kind == "level" || spec.kind == "teleport")
                    state.shapeTransforms = (spec.shapes ?? Array.Empty<MapLogicData.Shape>())
                        .Select(shape => string.IsNullOrEmpty(shape.path) ? transform : MapLogicData.Resolve(transform, shape.path)).ToArray();
                if (spec.kind == "linear")
                {
                    var mover = transform.gameObject.AddComponent<ImportedLinearMover>();
                    mover.Configure(spec, root.lossyScale.x);
                    state.mover = mover;
                    int node = spec.node;
                    Action<int> handler = output => Emit(node, output);
                    mover.Output += handler;
                    unsubscribe.Add(() => mover.Output -= handler);
                }
                states[spec.node] = state;
                if (spec.kind == "trigger" || spec.kind == "level" || spec.kind == "teleport") triggers.Add(state);
                if (spec.kind == "linear" || spec.kind == "train") movers.Add(state);
                if (state.door != null)
                {
                    int node = spec.node;
                    var door = state.door;
                    Action<int> handler = output => Emit(node, output);
                    door.Output += handler;
                    unsubscribe.Add(() => door.Output -= handler);
                }
                if (spec.kind == "train")
                {
                    state.train = transform.gameObject.AddComponent<ImportedTrackTrain>();
                    Action<int> handler = node => Emit(node, 48);
                    state.train.Passed += handler;
                    unsubscribe.Add(() => state.train.Passed -= handler);
                }
                if (spec.kind == "button")
                {
                    if (mapNumber >= 6 || root.name == "Map 2 local geometry" &&
                        (spec.name == "controls_enable" || spec.name == "countdown_voltbutton" ||
                         (spec.name == "func_button" && (spec.links?.Length ?? 0) > 0)))
                        state.button = ControlPanelButton.Create(transform);
                    var action = transform.GetComponent<OfficeAction>();
                    if (action != null)
                    {
                        int node = spec.node;
                        action.Configure("Use button", () => Press(node));
                    }
                }
            }
            foreach (var state in states.Values)
            {
                if (state.shapeTransforms != null)
                {
                    var shapes = state.spec.shapes ?? Array.Empty<MapLogicData.Shape>();
                    for (int i = 0; i < shapes.Length; i++)
                    {
                        var tr = state.shapeTransforms[i];
                        if (tr == null) continue;
                        Vector3 half = shapes[i].size * .5f;
                        Vector3 x = tr.TransformVector(new Vector3(half.x, 0, 0));
                        Vector3 y = tr.TransformVector(new Vector3(0, half.y, 0));
                        Vector3 z = tr.TransformVector(new Vector3(0, 0, half.z));
                        Vector3 ext = new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                            Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
                            Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
                        var bounds = new Bounds(tr.TransformPoint(shapes[i].center), ext * 2);
                        if (!state.hasBounds) { state.triggerBounds = bounds; state.hasBounds = true; }
                        else state.triggerBounds.Encapsulate(bounds);
                        if (tr.GetComponentInParent<ImportedHingedDoor>() != null ||
                            tr.GetComponentInParent<ImportedLinearMover>() != null ||
                            tr.GetComponentInParent<ImportedTrackTrain>() != null) state.movingBounds = true;
                    }
                }
                if (state.train == null) continue;
                state.train.Configure(state.spec, root.lossyScale.x,
                    node => states.TryGetValue(node, out var s) ? s.transform : null,
                    node => states.TryGetValue(node, out var s) && s.spec.kind == "path" ? s.spec : null,
                    name => states.Values.FirstOrDefault(s => s.spec.kind == "path" && s.spec.name == name)?.spec.node ?? -1);
            }
            if (controlRoom && states.TryGetValue(2109, out var screen))
            {
                var renderer = screen.transform.GetComponent<Renderer>();
                Vector3 center = renderer != null ? renderer.bounds.center : screen.transform.position;
                center += Vector3.up * 2f;
                controlLightPosition = new Vector4(center.x, center.y, center.z, 32f);
            }
            ConfigureFireplace();
            // This frosted window occupies the same opening as the two moving
            // panels. Its independent collider otherwise blocks the passage.
            if (states.TryGetValue(5914, out var bossPanel) && bossPanel.spec.name == "bossofficedoor")
            {
                var window = MapLogicData.Resolve(root, "17/0/0/37");
                if (window != null && window.name == "static world geo-window")
                    bossPanel.mover.AttachCompanion(window);
                else Debug.LogWarning("[MapLogic] Boss passage window was not found.");
            }
            var key = states.Values.FirstOrDefault(s => s.spec.kind == "button" &&
                s.transform.parent != null && s.transform.parent.name == "keypad" &&
                s.spec.name.Length == 3 && s.spec.name.StartsWith("kb", StringComparison.Ordinal));
            if (key != null)
            {
                bossKeypad = new BossKeypad(key.transform.parent);
                bossCorrect = states.Values.FirstOrDefault(s => s.spec.name == "bossofficekeypadcorrect");
                bossWrong = states.Values.FirstOrDefault(s => s.spec.name == "narratorbosswrong");
            }
            if (narrative != null) narrative.SceneFinished += OnSceneFinished;
            if (mapNumber >= 6) phases = new MapPhaseRuntime(root, mapNumber, this);
            Reset();
        }

        private void ConfigureFireplace()
        {
            var relay = states.Values.FirstOrDefault(s => s.spec.name == "bossofficerelayfireplace");
            if (relay == null) return;
            // The source uses named recipients for these inputs. Retain the
            // delays and directions from the original relay.
            var sequence = new (string name, int input, float delay)[]
            {
                ("bossofficefireside", 6, 6f), ("bossdoorprime2", 6, 6f),
                ("bossdoorprime1", 6, 6f), ("bossofficefirebottomdown", 6, 0f),
                ("bossofficefirebottom", 6, .5f), ("bossofficefireup", 6, 2f),
                ("bossofficefiredown", 6, 2f), ("bossofficefirebottomdown", 7, 9.2f),
                ("bossofficefirebottom", 7, 6.7f)
            };
            var links = new List<MapLogicData.Link>();
            foreach (var item in sequence)
            {
                var recipient = states.Values.FirstOrDefault(s => s.spec.name == item.name);
                if (recipient == null) continue;
                links.Add(new MapLogicData.Link { output = 0, input = item.input,
                    target = recipient.spec.node, delay = item.delay, parameter = "" });
            }
            relay.spec.links = links.ToArray();
            var anchor = states.Values.FirstOrDefault(s => s.spec.name == "bossofficefireside");
            if (anchor != null) fireplaceAudio = FireplaceSound.CreateSource(anchor.transform);
        }

        public void Reset()
        {
            begun = false; suppressFirst = false; time = 0; FiredTriggers = 0;
            MovementLocked = TurnLocked = false;
            controlLight = controlLightTarget = 0;
            if (controlRoom)
            {
                Shader.SetGlobalVector("_ControlRoomLight", controlLightPosition);
                Shader.SetGlobalFloat("_ControlRoomPower", 0);
            }
            bossKeypad?.Reset();
            fireplaceSoundAt = -1;
            FireplaceSoundPlayed = false;
            if (fireplaceAudio != null) fireplaceAudio.Stop();
            deliveries.Clear(); firedLinks.Clear(); resetting.Clear();
            phases?.Reset();
            foreach (var state in states.Values)
            {
                // FuncButton.Use checks its lock, not HammerEntity.isEnabled.
                state.enabled = state.spec.kind == "button" || state.spec.enabled;
                state.locked = state.spec.locked;
                state.inside = state.fired = state.killed = false;
                state.value = state.spec.value;
                state.resetAt = -1;
                state.shuffle.Clear(); state.shuffleIndex = 0;
                state.door?.ResetDoor();
                state.mover?.ResetMover();
                state.train?.ResetTrain();
                if (state.spec.kind == "brush") SetBrush(state);
                if (state.spec.kind == "portal") portals?.SetEnabled(state.spec.node, state.enabled);
            }
        }

        public void Begin(bool skipped, bool freedomEnding = false)
        {
            if (begun) return;
            begun = true; suppressFirst = skipped;
            phases?.Begin();
            foreach (var state in states.Values)
                if (state.spec.kind == "relay" && state.spec.auto && state.enabled)
                    Emit(state.spec.node, 4); // LogicRelay.Start uses OnSpawn.
            if (freedomEnding)
            {
                // The ending's opening relay is started by the original GameMaster.
                foreach (var state in states.Values)
                {
                    if (state.spec.kind != "relay" || !state.enabled || state.spec.auto) continue;
                    var links = state.spec.links ?? Array.Empty<MapLogicData.Link>();
                    bool first = links.Any(l => states.TryGetValue(l.target, out var s) && s.spec.name == "VO_1");
                    bool second = links.Any(l => states.TryGetValue(l.target, out var s) && s.spec.name == "VO_2");
                    if (first && second) Emit(state.spec.node, 0);
                }
            }
            Drain();
        }

        public void Tick(Vector3 headPosition, float dt)
        {
            if (!begun) return;
            time += Mathf.Max(0, dt);
            phases?.Tick(dt);
            if (controlRoom && controlLight != controlLightTarget)
            {
                controlLight = Mathf.MoveTowards(controlLight, controlLightTarget, Mathf.Max(0, dt) * .8f);
                Shader.SetGlobalFloat("_ControlRoomPower", controlLight);
            }
            bossKeypad?.Tick(time);
            if (fireplaceSoundAt >= 0 && time >= fireplaceSoundAt)
            {
                fireplaceSoundAt = -1;
                FireplaceSoundPlayed = true;
                if (Application.isPlaying && fireplaceAudio != null)
                    fireplaceAudio.PlayOneShot(FireplaceSound.Clip);
            }
            Vector3 point = headPosition - Vector3.up * .65f;
            foreach (var state in triggers)
            {
                if (!state.enabled) { state.inside = false; continue; }
                bool inside = false;
                var shapes = state.spec.shapes ?? Array.Empty<MapLogicData.Shape>();
                for (int i = 0; i < shapes.Length && (state.movingBounds || !state.hasBounds ||
                    state.triggerBounds.Contains(point)); i++)
                {
                    var shape = shapes[i];
                    var shapeTransform = state.shapeTransforms[i];
                    if (shapeTransform == null) continue;
                    Vector3 local = shapeTransform.InverseTransformPoint(point);
                    Vector3 d = local - shape.center, half = shape.size * .5f;
                    if (Mathf.Abs(d.x) <= half.x && Mathf.Abs(d.y) <= half.y && Mathf.Abs(d.z) <= half.z)
                    { inside = true; break; }
                }
                if (!suppressFirst && inside && !state.inside && !state.fired)
                {
                    FiredTriggers++;
                    if (state.spec.kind == "trigger")
                    {
                        // The source enables one of four mutually exclusive boss
                        // introductions through its game manager. Select the first
                        // visit here; the other variants remain disabled.
                        var bossIntro = (state.spec.links ?? Array.Empty<MapLogicData.Link>())
                            .Select(link => states.TryGetValue(link.target, out var target) ? target : null)
                            .FirstOrDefault(target => target != null && target.spec.name == "bossenter1");
                        if (bossIntro != null && (bossKeypad == null || !bossKeypad.Solved))
                            bossIntro.enabled = true;
                        Emit(state.spec.node, 1); // OnStartTouch
                        Emit(state.spec.node, 0); // OnTrigger
                    }
                    else ActivateTransition(state);
                    if (state.spec.once) state.fired = true;
                }
                if (state.spec.kind == "trigger" && !suppressFirst && !inside && state.inside && !state.fired)
                    Emit(state.spec.node, 2);
                state.inside = inside;
            }
            suppressFirst = false;
            for (int i = resetting.Count - 1; i >= 0; i--)
            {
                var state = resetting[i];
                if (state.resetAt >= 0 && time >= state.resetAt)
                { state.resetAt = -1; state.fired = false; resetting.RemoveAt(i); }
            }
            Drain();
        }

        private static void SetBrush(State state)
        {
            var renderer = state.transform.GetComponent<MeshRenderer>();
            var collider = state.transform.GetComponent<MeshCollider>();
            string name = state.spec.name;
            if (state.transform.parent != null && state.transform.parent.name == "monitorelevator" &&
                (name == "monitorelevatordoor" || name == "func_brush"))
            {
                // The cabin supplies moving door colliders in place of these
                // stationary source clip brushes.
                if (renderer != null) renderer.enabled = false;
                if (collider != null) collider.enabled = false;
                return;
            }
            bool screen = name == "screenmoniters" ||
                (name.StartsWith("screen", StringComparison.Ordinal) &&
                 int.TryParse(name.Substring(6), out _));
            if (screen && renderer != null)
            {
                if (monitorMaterial == null)
                    monitorMaterial = new Material(Resources.Load<Shader>("MonitorDisplay"));
                renderer.sharedMaterial = monitorMaterial;
                renderer.GetPropertyBlock(monitorProperties);
                monitorProperties.SetFloat("_Phase", state.spec.node * .13f);
                renderer.SetPropertyBlock(monitorProperties);
                monitorProperties.Clear();
            }
            if (renderer != null) renderer.enabled = state.enabled;
            if (collider != null) collider.enabled = state.enabled;
        }

        public void AdvanceMovers(Transform rig, CharacterController body, float dt)
        {
            if (!begun) return;
            Transform rider = null;
            Vector3 feet = body != null ? rig.TransformPoint(new Vector3(body.center.x, 0, body.center.z)) : rig.position;
            if (Physics.Raycast(feet + Vector3.up * .35f, Vector3.down, out var hit, .7f, ~0, QueryTriggerInteraction.Ignore))
            {
                var train = hit.collider.GetComponentInParent<ImportedTrackTrain>();
                var mover = hit.collider.GetComponentInParent<ImportedLinearMover>();
                rider = train != null ? train.transform : mover != null ? mover.transform : null;
            }
            Vector3 before = rider != null ? rider.position : Vector3.zero;
            foreach (var state in movers)
            {
                if (!state.transform.gameObject.activeInHierarchy) continue;
                state.mover?.Advance(dt);
                state.train?.CheckBoarding(feet);
                state.train?.Advance(dt);
            }
            if (rider != null)
            {
                Vector3 delta = rider.position - before;
                if (delta.sqrMagnitude > .0000001f && body != null) body.Move(delta);
            }
        }

        public void Press(int node)
        {
            if (!begun || !states.TryGetValue(node, out var state) || state.spec.kind != "button" ||
                !state.enabled || state.locked || state.fired) return;
            state.button?.Press();
            if (controlRoom && (node == 5323 || node == 5324))
                controlLightTarget = Mathf.Max(controlLightTarget, node == 5323 ? .48f : .8f);
            if (bossKeypad != null && state.transform.parent != null &&
                state.transform.parent.name == "keypad" && state.spec.name.Length == 3 &&
                state.spec.name.StartsWith("kb", StringComparison.Ordinal) &&
                int.TryParse(state.spec.name.Substring(2), out int digit))
            {
                int result = bossKeypad.Press(digit, time);
                if (result < 0 && bossWrong != null)
                    narrative?.PlayPriorityScene(bossWrong.spec.node, bossWrong.spec.cues);
                if (result > 0 && bossCorrect != null)
                {
                    // The source relay is initially disabled until the introduction
                    // finishes. A valid code must also work when entered early.
                    deliveries.RemoveAll(d => d.target.spec.name.StartsWith("boss", StringComparison.OrdinalIgnoreCase)
                        || d.target.spec.name.StartsWith("narratorboss", StringComparison.OrdinalIgnoreCase));
                    SendInput(bossCorrect.spec.node, 12);
                    SendInput(bossCorrect.spec.node, 0);
                }
                return;
            }
            Emit(node, 3);
            if (state.spec.resetDelay != 0)
            {
                state.fired = true;
                state.resetAt = state.spec.resetDelay > 0 ? time + state.spec.resetDelay : -1;
                if (state.resetAt >= 0) resetting.Add(state);
            }
            Drain();
        }

        public void SendInput(int node, int input, string parameter = null)
        {
            if (!states.TryGetValue(node, out var target)) return;
            deliveries.Add(new Delivery { target = target, input = input, due = time, parameter = parameter });
            Drain();
        }

        private void ActivateTransition(State state)
        {
            if (!state.enabled || state.killed || state.fired) return;
            if (state.spec.kind == "level")
            {
                if (state.spec.once) state.fired = true;
                LevelChangeRequested?.Invoke(state.spec.destination);
            }
            else if (state.spec.kind == "teleport" && states.TryGetValue(state.spec.target, out var target))
            {
                Transform orientation = state.spec.useOrientation &&
                    states.TryGetValue(state.spec.orientationTarget, out var orient) ? orient.transform : target.transform;
                if (state.spec.once) state.fired = true;
                TeleportRequested?.Invoke(target.transform, orientation);
            }
        }

        private void OnSceneFinished(int node) => Emit(node, 35);

        private void Emit(int node, int output, float? value = null)
        {
            if (!states.TryGetValue(node, out var source)) return;
            phases?.Output(node, output);
            var links = source.spec.links ?? Array.Empty<MapLogicData.Link>();
            // When a map output unlocks and opens the same door, unlock first.
            foreach (var link in links.Where(l => l.output == output)
                .OrderBy(l => l.input == 9 ? 0 : l.input == 8 ? 2 : 1))
            {
                if (!states.TryGetValue(link.target, out var target)) continue;
                if (link.once && !firedLinks.Add(link)) continue;
                deliveries.Add(new Delivery { target = target, input = link.input,
                    due = time + Mathf.Max(0, link.delay), parameter = link.parameter, value = value });
            }
        }

        private void Drain()
        {
            if (draining) return;
            draining = true;
            try
            {
            // Bound feedback loops while allowing immediate relay chains.
            for (int budget = 0; budget < 512; budget++)
            {
                int index = deliveries.FindIndex(d => d.due <= time);
                if (index < 0) return;
                var delivery = deliveries[index];
                deliveries.RemoveAt(index);
                Apply(delivery);
            }
            Debug.LogWarning("[MapLogic] Event budget reached.");
            }
            finally { draining = false; }
        }

        public void Dispose()
        {
            if (controlRoom) Shader.SetGlobalFloat("_ControlRoomPower", 0);
            if (narrative != null) narrative.SceneFinished -= OnSceneFinished;
            foreach (var remove in unsubscribe) remove();
            unsubscribe.Clear();
            deliveries.Clear();
            if (fireplaceAudio != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(fireplaceAudio);
                else UnityEngine.Object.DestroyImmediate(fireplaceAudio);
                fireplaceAudio = null;
            }
        }

        private void Apply(Delivery d)
        {
            var s = d.target;
            int input = d.input;
            // These panels uncover the passage by moving away from it.
            if (input == 7 && (s.spec.name == "bossofficedoor" || s.spec.name == "bossofficedoor2"))
                input = 6;
            s.train?.Input(input, d.parameter);
            if (s.mover != null)
            {
                if (input == 14) s.killed = true;
                if (input == 12 && s.killed) return;
                s.mover.Input(input, d.parameter);
            }
            if (input == 12)
            {
                if (s.killed) return;
                s.enabled = true; s.fired = false;
                if (s.spec.kind == "brush") SetBrush(s);
                s.door?.ApplyInput(input);
                if (s.spec.kind == "portal") portals?.SetEnabled(s.spec.node, true);
                return;
            }
            if (input == 13 || input == 14)
            {
                if (input == 14) s.killed = true;
                s.enabled = false; s.inside = false;
                if (s.spec.kind == "brush") SetBrush(s);
                if (s.spec.kind == "scene") narrative?.StopScene(s.spec.node);
                s.door?.ApplyInput(input);
                if (s.spec.kind == "portal") portals?.SetEnabled(s.spec.node, false);
                return;
            }
            if (input == 8 || input == 9) { s.locked = input == 8; s.door?.ApplyInput(input); return; }
            if (input == 21 && s.button != null) { s.button.Press(); return; }
            // Some changelevel entities are activated by the source's visibility
            // input before receiving ChangeLevel (26).
            if (s.spec.kind == "level" && input == 10) { s.enabled = true; return; }
            if (s.mover != null || s.train != null) return;
            if (s.spec.kind == "door") { s.door?.ApplyInput(input); return; }
            if (!s.enabled) return;
            switch (s.spec.kind)
            {
                case "level":
                case "teleport":
                    if (input == 0 || input == 1 || input == 26 || input == 33) ActivateTransition(s);
                    break;
                case "relay":
                    if (input == 0)
                    {
                        if (s.spec.name == "bossofficerelayfireplace") fireplaceSoundAt = time + 1.8f;
                        Emit(s.spec.node, 0, d.value);
                    }
                    break;
                case "scene":
                    if (input == 0 || input == 1)
                    {
                        Emit(s.spec.node, 33);
                        if (s.spec.name.StartsWith("narratorboss", StringComparison.OrdinalIgnoreCase) ||
                            IsLocationNarration(s.spec.name))
                            narrative?.PlayPriorityScene(s.spec.node, s.spec.cues);
                        else narrative?.PlayScene(s.spec.node, s.spec.cues);
                    }
                    break;
                case "button":
                    if (input == 0) Press(s.spec.node);
                    break;
                case "counter":
                    CounterInput(s, input, d);
                    break;
                case "case":
                    if (input == 34 || input == 35) PickCase(s, input == 35);
                    else if (input == 36 && int.TryParse(d.parameter, out int index))
                        Emit(s.spec.node, index >= 1 && index <= 16 ? 11 + index : 28);
                    break;
            }
        }

        private static bool IsLocationNarration(string name)
        {
            // These scenes are fired by the office and doorway volumes. A
            // previous queued narration must not play over the current location.
            switch (name)
            {
                case "narratoroffice1": case "narratoroffice2": case "narratoroffice3":
                case "narratortheroom1": case "narratortheroom3": case "narratormeetingroom":
                    return true;
                default: return false;
            }
        }

        private static float Number(Delivery d)
        {
            if (float.TryParse(d.parameter, NumberStyles.Float, CultureInfo.InvariantCulture, out float n)) return n;
            return d.value ?? 0;
        }

        private void CounterInput(State s, int input, Delivery d)
        {
            float n = Number(d), next = s.value;
            switch (input)
            {
                case 23: case 24: case 36: next = n; break;
                case 37: next += n; break;
                case 38: next -= n; break;
                case 39: if (Mathf.Approximately(n, 0)) return; next /= n; break;
                case 40: next *= n; break;
                case 41: Emit(s.spec.node, 32, s.value); return;
                case 42: s.value = Mathf.Clamp(n, s.spec.minimum, s.spec.maximum); return;
                default: return;
            }
            float previous = s.value;
            s.value = Mathf.Clamp(next, s.spec.minimum, s.spec.maximum);
            Emit(s.spec.node, 31, s.value);
            if (Mathf.Approximately(previous, s.value)) return;
            if (Mathf.Approximately(s.value, s.spec.maximum)) Emit(s.spec.node, 30, s.value);
            if (Mathf.Approximately(s.value, s.spec.minimum)) Emit(s.spec.node, 29, s.value);
        }

        private void PickCase(State s, bool shuffle)
        {
            var choices = (s.spec.links ?? Array.Empty<MapLogicData.Link>())
                .Select(l => l.output).Where(o => o >= 12 && o <= 27).Distinct().OrderBy(o => o).ToList();
            if (choices.Count == 0) return;
            int output;
            if (!shuffle) output = choices[random.Next(choices.Count)];
            else
            {
                if (s.shuffleIndex >= s.shuffle.Count)
                {
                    s.shuffle.Clear(); s.shuffle.AddRange(choices);
                    for (int i = s.shuffle.Count - 1; i > 0; i--)
                    { int j = random.Next(i + 1); int v = s.shuffle[i]; s.shuffle[i] = s.shuffle[j]; s.shuffle[j] = v; }
                    s.shuffleIndex = 0;
                }
                output = s.shuffle[s.shuffleIndex++];
            }
            Emit(s.spec.node, output);
        }
    }
}
