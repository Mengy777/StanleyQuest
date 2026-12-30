using System;
using System.Linq;
using UnityEngine;

namespace OfficeQuest
{
    // Follows the source path nodes. Children and riders travel with the platform.
    public sealed class ImportedTrackTrain : MonoBehaviour
    {
        public event Action<int> Passed;
        public bool GateIsOpen => gate != null && gateProgress >= .9f;
        public bool MonitorCabinOpen => monitorCabin != null && monitorCabin.IsOpen;
        public bool WaitingForBoarding => waitingForBoarding && !closingForDeparture;
        public bool AtMonitorDestination => monitorCabin != null && next < 0 && speed <= 0 && monitorCabin.IsOpen;
        private MapLogicData.Entity spec;
        private Func<int, Transform> resolve;
        private Func<int, MapLogicData.Entity> path;
        private Func<string, int> findPath;
        private float scale, speed, pathSpeed;
        private int current, next;
        private Transform gate;
        private Collider[] gateBlockers;
        private Vector3 gateClosed;
        private float gateProgress;
        private bool gateOpening;
        private MonitorElevatorCabin monitorCabin;
        private bool waitingForBoarding, closingForDeparture;

        public void Configure(MapLogicData.Entity source, float mapScale, Func<int, Transform> resolveNode,
            Func<int, MapLogicData.Entity> resolvePath, Func<string, int> lookupPath)
        {
            spec = source;
            scale = Mathf.Max(.001f, mapScale);
            resolve = resolveNode;
            path = resolvePath;
            findPath = lookupPath;
            if (source.name == "freedomelevator") CreateGate();
            if (source.name == "monitorelevator") monitorCabin = new MonitorElevatorCabin(transform);
            ResetTrain();
        }

        private void CreateGate()
        {
            // The source door is a skinned prop. Use the matching fixed door mesh
            // for its sliding panel, with the authored blocker at the entrance.
            var fixedDoor = GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "freedomelevatordoor");
            var blocker = GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Door Blocker");
            if (fixedDoor == null || blocker == null) return;
            var mesh = fixedDoor.GetComponent<MeshFilter>();
            var renderer = fixedDoor.GetComponent<MeshRenderer>();
            if (mesh == null || renderer == null) return;
            var panel = new GameObject("Elevator sliding panel");
            gate = panel.transform;
            gate.SetParent(fixedDoor.parent, false);
            Quaternion turn = Quaternion.Euler(0, 0, 90);
            gateClosed = turn * fixedDoor.localPosition + new Vector3(-.2f, 0, 0);
            gate.localRotation = turn * fixedDoor.localRotation;
            gate.localScale = fixedDoor.localScale;
            panel.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            panel.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
            gateBlockers = blocker.GetComponentsInChildren<Collider>(true);
        }

        public void ResetTrain()
        {
            speed = pathSpeed = Mathf.Max(0, spec.initialSpeed);
            gateProgress = 0; gateOpening = false;
            waitingForBoarding = closingForDeparture = false;
            monitorCabin?.Reset();
            if (gate != null) gate.localPosition = gateClosed;
            if (gateBlockers != null) foreach (var collider in gateBlockers) collider.enabled = true;
            SetPath(spec.target);
        }

        private void SetPath(int node)
        {
            var source = path(node);
            var point = resolve(node);
            if (source == null || point == null) return;
            current = node;
            next = source.target;
            transform.position = point.position;
            if (source.speed > 0) pathSpeed = source.speed;
        }

        public void Input(int input, string parameter)
        {
            switch (input)
            {
                case 28:
                    var point = path(current);
                    speed = pathSpeed = point != null && point.speed > 0 ? point.speed : spec.speed;
                    break;
                case 29: speed = 0; break;
                case 30: SetPath(findPath(parameter)); break;
                case 60:
                    if (float.TryParse(parameter, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float value))
                        speed = Mathf.Clamp(value / 100f, 0, spec.speed);
                    break;
            }
        }

        public void Advance(float dt)
        {
            monitorCabin?.Tick(dt, (waitingForBoarding && !closingForDeparture) || (speed <= 0 && next < 0));
            if (closingForDeparture && monitorCabin != null && monitorCabin.IsClosed)
            {
                closingForDeparture = waitingForBoarding = false;
                Input(28, null);
            }
            if (gateOpening && gate != null && gateProgress < 1)
            {
                gateProgress = Mathf.MoveTowards(gateProgress, 1, Mathf.Max(0, dt) * .8f);
                gate.localPosition = gateClosed + Vector3.up * (1.15f * gateProgress);
                if (gateProgress >= .9f && gateBlockers != null)
                    foreach (var collider in gateBlockers) collider.enabled = false;
            }
            if (speed <= 0 || next < 0) return;
            var target = resolve(next);
            var nextPath = path(next);
            if (target == null || nextPath == null) { speed = 0; return; }
            float actualSpeed = speed;
            var origin = resolve(current);
            if (spec.velocityType != 0 && nextPath.speed > 0 && origin != null)
            {
                Vector3 segment = target.position - origin.position;
                float t = segment.sqrMagnitude > .000001f
                    ? Mathf.Clamp01(Vector3.Dot(transform.position - origin.position, segment) / segment.sqrMagnitude) : 1;
                if (spec.velocityType != 1) t = Mathf.SmoothStep(0, 1, t);
                actualSpeed = Mathf.Lerp(pathSpeed, nextPath.speed, t);
            }
            Vector3 position = Vector3.MoveTowards(transform.position, target.position, actualSpeed * scale * Mathf.Max(0, dt));
            transform.position = position;
            if ((position - target.position).sqrMagnitude > .000001f) return;
            int passed = next;
            current = passed;
            next = nextPath.target;
            if (nextPath.speed > 0) pathSpeed = nextPath.speed;
            if (next < 0) speed = 0;
            if (monitorCabin != null && nextPath.name == "monitorelevatorpath1")
            {
                // The first stop is a pickup. The source path fires Stop here;
                // resume only after the player enters the open cabin.
                speed = 0;
                waitingForBoarding = true;
            }
            if (gate != null && nextPath.name == "freedompath5")
            {
                // Keep the car level with the landing while the player exits.
                speed = 0;
                gateOpening = true;
            }
            Passed?.Invoke(passed);
        }

        public void CheckBoarding(Vector3 feet)
        {
            if (!waitingForBoarding || closingForDeparture || monitorCabin == null || !monitorCabin.IsOpen) return;
            Vector3 local = transform.InverseTransformPoint(feet);
            if (Mathf.Abs(local.x) < .40f && Mathf.Abs(local.y) < .40f && local.z > -.15f && local.z < 1.4f)
                closingForDeparture = true;
        }
    }
}
