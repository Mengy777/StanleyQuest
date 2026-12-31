using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace OfficeQuest
{
    // Restricted playback of authored phase events. Only known game inputs are
    // dispatched. Console commands and arbitrary Unity methods are never run.
    public sealed class MapPhaseRuntime
    {
        [Serializable] public sealed class Target
        {
            public int id, node, lightType;
            public string path, kind;
            public bool enabled;
            public float intensity, range, spotAngle;
            public Color lightColor;
        }
        [Serializable] public sealed class Call
        {
            public int target, objectArg, integer, mode;
            public float floating;
            public string method, text, assetName;
            public bool boolean;
        }
        [Serializable] public sealed class Item { public bool enabled; public float seconds; public Call[] calls; }
        [Serializable] public sealed class Phase { public int target; public Item[] enter, leave; }
        [Serializable] public sealed class Manager { public int target; public bool auto; public int[] phases; }
        [Serializable] public sealed class Nest { public int target, eventType; public bool fireOnce; public Call[] calls, offCalls; }
        [Serializable] public sealed class Link { public int source, output, target; public float delay; public bool once; }
        [Serializable] public sealed class Graph
        {
            public Target[] targets; public Phase[] phases; public Manager[] managers; public Nest[] nests; public Link[] links;
        }
        private sealed class Routine
        {
            public Phase previous, next;
            public bool leaving;
            public int index;
            public float wait;
        }
        private sealed class Pending
        {
            public int target;
            public float wait;
        }

        private readonly Graph graph;
        private readonly MapLogicRuntime logic;
        private readonly Transform root;
        private readonly PhaseMotionPlayer motion;
        private Dictionary<string, Material> materials;
        private readonly Transform[] transforms;
        private readonly Dictionary<int, Phase> phases = new Dictionary<int, Phase>();
        private readonly Dictionary<int, Manager> managers = new Dictionary<int, Manager>();
        private readonly Dictionary<int, Nest> nests = new Dictionary<int, Nest>();
        private readonly Dictionary<int, Routine> routines = new Dictionary<int, Routine>();
        private readonly List<int> runningKeys = new List<int>();
        private readonly Dictionary<int, int> current = new Dictionary<int, int>();
        private readonly Dictionary<int, List<Link>> links = new Dictionary<int, List<Link>>();
        private readonly List<Pending> pending = new List<Pending>();
        private readonly HashSet<Link> fired = new HashSet<Link>();
        private readonly HashSet<int> invoking = new HashSet<int>();
        private readonly HashSet<int> firedNests = new HashSet<int>();
        private readonly HashSet<int> onNests = new HashSet<int>();
        private readonly Dictionary<int, Renderer[]> propRenderers = new Dictionary<int, Renderer[]>();
        private readonly MaterialPropertyBlock propertyBlock = new MaterialPropertyBlock();
        private bool[] enabled;

        public MapPhaseRuntime(Transform root, int number, MapLogicRuntime logic)
        {
            this.logic = logic;
            this.root = root;
            motion = new PhaseMotionPlayer(root, number);
            var asset = Resources.Load<TextAsset>("Story/Map" + number + "Phases");
            if (asset == null) { transforms = Array.Empty<Transform>(); return; }
            graph = JsonUtility.FromJson<Graph>(asset.text);
            transforms = new Transform[graph.targets.Length];
            for (int i = 0; i < transforms.Length; i++)
                transforms[i] = MapLogicData.Resolve(root, graph.targets[i].path);
            foreach (var p in graph.phases) phases[p.target] = p;
            foreach (var m in graph.managers) managers[m.target] = m;
            foreach (var n in graph.nests) nests[n.target] = n;
            foreach (var l in graph.links)
            {
                if (!links.TryGetValue(l.source, out var group)) links[l.source] = group = new List<Link>();
                group.Add(l);
            }
            Reset();
        }

        public void Reset()
        {
            routines.Clear(); current.Clear(); pending.Clear(); fired.Clear(); invoking.Clear();
            firedNests.Clear(); onNests.Clear();
            if (graph == null) return;
            enabled = new bool[graph.targets.Length];
            for (int i = 0; i < enabled.Length; i++) enabled[i] = graph.targets[i].enabled;
        }

        public void Begin()
        {
            if (graph == null) return;
            foreach (var m in graph.managers)
                if (m.auto && enabled[m.target]) Switch(m.target, 0, true);
        }

        public void Output(int node, int output)
        {
            if (!links.TryGetValue(node, out var group)) return;
            foreach (var link in group)
            {
                if (link.output != output || (link.once && !fired.Add(link))) continue;
                pending.Add(new Pending { target = link.target, wait = link.delay });
            }
        }

        public void Tick(float dt)
        {
            if (graph == null) return;
            dt = Mathf.Max(0, dt);
            motion.Tick(dt);
            for (int i = 0; i < pending.Count; i++) pending[i].wait -= dt;
            // Preserve authored ordering for simultaneous outputs. Newly queued
            // zero-delay events may run this frame, with a bound for cyclic graphs.
            for (int i = 0, budget = 256; i < pending.Count && budget > 0;)
            {
                var p = pending[i];
                if (p.wait > 0) { i++; continue; }
                pending.RemoveAt(i);
                budget--;
                Invoke(p.target);
            }
            // A phase can switch another manager during an event.
            runningKeys.Clear();
            runningKeys.AddRange(routines.Keys);
            foreach (int key in runningKeys)
            {
                if (!routines.TryGetValue(key, out var routine)) continue;
                routine.wait -= dt;
                if (routine.wait <= 0) Advance(key, routine);
            }
        }

        private void Switch(int manager, int index, bool first = false)
        {
            if (!managers.TryGetValue(manager, out var m) || !enabled[manager] ||
                m.phases == null || index < 0 || index >= m.phases.Length ||
                !phases.TryGetValue(m.phases[index], out var next)) return;
            Phase previous = null;
            if (!first && current.TryGetValue(manager, out int old) && old >= 0 && old < m.phases.Length)
                phases.TryGetValue(m.phases[old], out previous);
            current[manager] = index;
            routines[manager] = new Routine { previous = previous, next = next, leaving = previous != null };
        }

        private void Advance(int manager, Routine r)
        {
            for (int budget = 0; budget < 128; budget++)
            {
                if (!routines.TryGetValue(manager, out var active) || active != r) return;
                var items = r.leaving ? r.previous.leave : r.next.enter;
                if (items == null || r.index >= items.Length)
                {
                    if (r.leaving) { r.leaving = false; r.index = 0; continue; }
                    routines.Remove(manager);
                    return;
                }
                var item = items[r.index++];
                if (!item.enabled) continue;
                Execute(item.calls);
                if (item.seconds > 0) { r.wait = item.seconds; return; }
            }
        }

        private void Invoke(int id)
        {
            if (id < 0 || id >= enabled.Length || !enabled[id] || !invoking.Add(id)) return;
            try
            {
                if (!nests.TryGetValue(id, out var n) || (n.fireOnce && firedNests.Contains(id))) return;
                firedNests.Add(id);
                if (n.eventType == 2 || n.eventType == 16)
                {
                    bool turnOn = onNests.Add(id);
                    if (!turnOn) onNests.Remove(id);
                    Execute(turnOn ? n.calls : n.offCalls);
                }
                else if (n.eventType == 1 || n.eventType == 4 || n.eventType == 32) Execute(n.calls);
            }
            finally { invoking.Remove(id); }
        }

        private void Execute(Call[] calls)
        {
            if (calls == null) return;
            foreach (var call in calls)
            {
                if (call.target < 0 || call.target >= graph.targets.Length) continue;
                var t = graph.targets[call.target];
                var tr = transforms[call.target];
                if (tr == null) continue;
                if ((t.kind == "PropDynamic" && call.method == "Input_SetAnimation") ||
                    (t.kind == "Animator" && call.method == "Play"))
                {
                    motion.Play(call.target, call.text);
                    continue;
                }
                if (t.kind == "ClientCommand" && call.method == "Input_Command")
                {
                    logic.ApplyStoryCommand(call.text);
                    continue;
                }
                if (t.kind == "PropDynamic")
                {
                    if (call.method == "Input_Color") { SetPropColor(call.target, tr, call.text); continue; }
                    if (call.method == "Input_Enable" || call.method == "Input_Disable")
                    {
                        bool show = call.method == "Input_Enable";
                        enabled[call.target] = show;
                        foreach (var renderer in PropRenderers(call.target, tr)) renderer.enabled = show;
                        foreach (var collider in tr.GetComponents<Collider>()) collider.enabled = show;
                        continue;
                    }
                }
                if (call.method == "set_enabled")
                {
                    enabled[call.target] = call.boolean;
                    if (t.kind == "NestInput" || t.kind == "PhaseManager") continue;
                    if (t.kind == "Light") SetLight(tr, t, call.boolean);
                    else if (t.kind.Contains("Renderer")) { var c = tr.GetComponent<Renderer>(); if (c != null) c.enabled = call.boolean; }
                    else if (t.kind.Contains("Collider")) { var c = tr.GetComponent<Collider>(); if (c != null) c.enabled = call.boolean; }
                    else if (t.kind == "FuncButton" && t.node >= 0) logic.SendInput(t.node, call.boolean ? 12 : 13);
                    continue;
                }
                if (call.method == "set_material" && t.kind.Contains("Renderer"))
                {
                    var renderer = tr.GetComponent<Renderer>();
                    var material = FindMaterial(call.assetName);
                    if (renderer != null && material != null) renderer.sharedMaterial = material;
                    continue;
                }
                if (call.method == "SetActive" && t.kind == "GameObject") { tr.gameObject.SetActive(call.boolean); continue; }
                if (t.kind == "NestInput" && call.method == "Invoke") { Invoke(call.target); continue; }
                if (t.kind == "PhaseManager")
                {
                    if (call.method == "StartFirstPhase") Switch(call.target, 0, true);
                    else if (call.method == "AdvanceToNextPhase")
                        Switch(call.target, current.TryGetValue(call.target, out int i) ? i + 1 : 0);
                    else if (call.method == "EnterPhase" && managers.TryGetValue(call.target, out var m))
                        Switch(call.target, Array.IndexOf(m.phases, call.objectArg));
                    continue;
                }
                if (t.node < 0) continue;
                int input = -1;
                switch (call.method)
                {
                    case "Input_Start": input = 1; break;
                    case "Input_Stop": input = 13; break;
                    case "Input_Enable": input = 12; break;
                    case "Input_Disable": input = 13; break;
                    case "Input_Kill": input = 14; break;
                    case "Input_Lock": input = 8; break;
                    case "Input_Unlock": input = 9; break;
                    case "Input_Open": input = 6; break;
                    case "Input_Close": input = 7; break;
                    case "Input_Trigger": input = 0; break;
                    case "Input_ChangeLevel": input = 26; break;
                }
                if (input >= 0) logic.SendInput(t.node, input, call.text);
            }
        }

        private Renderer[] PropRenderers(int id, Transform tr)
        {
            if (!propRenderers.TryGetValue(id, out var result))
                propRenderers[id] = result = tr.GetComponentsInChildren<Renderer>(true);
            return result;
        }

        private void SetPropColor(int id, Transform tr, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            var parts = value.Split(' ');
            if (parts.Length != 3 ||
                !float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) ||
                !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float g) ||
                !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float b)) return;
            var color = new Color(Mathf.Clamp01(r / 255), Mathf.Clamp01(g / 255), Mathf.Clamp01(b / 255), 1);
            foreach (var renderer in PropRenderers(id, tr))
            {
                renderer.GetPropertyBlock(propertyBlock);
                propertyBlock.SetColor("_Color", color);
                propertyBlock.SetColor("_BaseColor", color);
                renderer.SetPropertyBlock(propertyBlock);
            }
        }

        private static void SetLight(Transform tr, Target spec, bool enabled)
        {
            var light = tr.GetComponent<Light>();
            if (light == null && enabled && spec.lightType >= 0 && spec.lightType <= 2)
            {
                light = tr.gameObject.AddComponent<Light>();
                light.type = (LightType)spec.lightType;
                light.color = spec.lightColor;
                light.intensity = Mathf.Clamp(spec.intensity, .1f, 3);
                light.range = Mathf.Clamp(spec.range * 2, 1, 32);
                light.spotAngle = Mathf.Clamp(spec.spotAngle, 15, 150);
                light.renderMode = LightRenderMode.ForceVertex;
                light.shadows = LightShadows.None;
            }
            if (light != null) light.enabled = enabled;
        }

        private Material FindMaterial(string name)
        {
            if (string.IsNullOrEmpty(name) || root == null) return null;
            if (materials == null)
            {
                materials = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                    foreach (var material in renderer.sharedMaterials)
                    {
                        if (material == null) continue;
                        string key = material.name.StartsWith("Map1 ", StringComparison.Ordinal)
                            ? material.name.Substring(5) : material.name;
                        if (!materials.ContainsKey(key)) materials.Add(key, material);
                    }
            }
            return materials.TryGetValue(name, out var result) ? result : null;
        }
    }
}
