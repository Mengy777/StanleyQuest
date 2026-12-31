using System;
using OfficeQuest;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class HandSystemTest
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("[HandSystemTest] " + message);
    }

    public static void ValidateScenes()
    {
        int total = 0;
        for (int number = 1; number <= 5; number++)
        {
            string path = number == 1 ? StanleyMapImporter.ScenePath :
                number == 2 ? StanleyMapImporter.Map2Scene : number == 3 ? StanleyMapImporter.Map3Scene :
                number == 4 ? StanleyMapImporter.Map4Scene : StanleyMapImporter.Map5Scene;
            EditorSceneManager.OpenScene(path);
            var map = GameObject.Find("Map " + number + " local geometry");
            Check(map != null, "Missing playable map " + number);
            Check(UnityEngine.Object.FindFirstObjectByType<OfficeBootstrap>() != null, "Missing player.");
            int count = 0;
            foreach (var filter in map.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!PhysicsPickup.IsEligibleName(filter.name) || filter.sharedMesh == null ||
                    filter.GetComponent<Rigidbody>() != null || filter.GetComponentInParent<OfficeAction>() != null)
                    continue;
                var renderer = filter.GetComponent<Renderer>();
                if (renderer == null || !PhysicsPickup.IsEligibleBounds(renderer.bounds)) continue;
                count++;
            }
            total += count;
            Debug.Log("[HandSystemTest] Map " + number + " eligible props: " + count);
        }
        Check(total > 0, "No physical props found in playable scenes.");
        Check(Resources.Load<TextAsset>("Hands/RightGrip") != null, "Hand mesh missing.");
        Check(LayerMask.NameToLayer("Physical Hands") == HandAnatomy.Layer, "Hand layer mismatch.");
        Debug.Log("[HandSystemTest] PASS: playable scenes and " + total + " eligible props.");
    }

    public static void Run()
    {
        var grip = new Pose(new Vector3(1.2f, 1.4f, -2f), Quaternion.Euler(18, 72, -21));
        foreach (bool left in new[] { false, true })
        {
            Pose wrist = HandAnatomy.WristPose(grip, default, left);
            Quaternion inverse = Quaternion.Inverse(HandAnatomy.GripToWristRotation);
            Vector3 meshOrigin = wrist.position + wrist.rotation * (inverse * -HandAnatomy.WristInGrip(left));
            Check(Vector3.Distance(meshOrigin, grip.position) < .0001f, "Mesh and grip frames do not agree.");
            Check(Quaternion.Angle(wrist.rotation * inverse * HandAnatomy.BakedToGrip,
                grip.rotation * HandAnatomy.BakedToGrip) < .05f, "Wrist rotation applied twice.");
            var calibration = new HandCalibration { position = new Vector3(.01f, -.02f, .03f), euler = new Vector3(12, -7, 4) };
            Pose corrected = HandAnatomy.WristPose(grip, calibration, left);
            Vector3 expected = grip.position + grip.rotation *
                (calibration.position + Quaternion.Euler(calibration.euler) * HandAnatomy.WristInGrip(left));
            Check(Vector3.Distance(corrected.position, expected) < .0001f, "Calibration must be local to grip.");
        }
        Check(Vector3.Distance(HandAnatomy.WristInGrip(true),
            Vector3.Scale(HandAnatomy.WristInGrip(false), new Vector3(-1, 1, 1))) < .0001f, "Wrist mirroring.");
        Quaternion turn = Quaternion.Euler(0, 170, 0);
        Check(Mathf.Abs(HandAnatomy.AngularError(turn, Quaternion.identity).magnitude - 170 * Mathf.Deg2Rad) < .001f,
            "Angular error must follow the shortest arc.");

        Check(Vector3.Angle(HandAnatomy.BakedToGrip * new Vector3(0, .9367497f, -.35f),
            Vector3.forward) < .1f, "Index direction must align with OpenXR grip +Z.");
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var owner = new GameObject("Tracking initialization test");
        var physical = owner.AddComponent<PhysicalHand>();
        physical.Initialize(false, null);
        try
        {
            foreach (Vector3 position in new[] { new Vector3(120, 3, -80), new Vector3(-45, 2, 90) })
            {
                physical.Suspend();
                Pose sample = new Pose(position, Quaternion.Euler(13, 67, -9));
                Pose expected = HandAnatomy.WristPose(sample, default, false);
                physical.SetTracking(true, sample, default, 0, 0, false, position, .60f);
                Check(physical.Tracked, "First valid sample did not activate the wrist.");
                Check(Vector3.Distance(physical.Wrist.position, expected.position) < .001f,
                    "Wrist retained its old world-space transform.");
                Check(Quaternion.Angle(physical.Wrist.rotation, expected.rotation) < .1f,
                    "Wrist retained its old rotation.");
                Check(physical.Shapes.Length == 12, "Independent finger contact shapes missing.");
                var mesh = physical.Wrist.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh;
                Check(mesh.blendShapeCount == 5 && mesh.subMeshCount == 2,
                    "Independent finger poses or nail geometry missing.");
            }
            Pose from = new Pose(new Vector3(-45, 2, 90), Quaternion.identity);
            Pose to = new Pose(new Vector3(30, 2, -70), Quaternion.Euler(0, 90, 0));
            Vector3 before = physical.Wrist.position;
            physical.Rebase(from, to, true);
            Vector3 rebasedExpected = to.position + to.rotation * (before - from.position);
            Check(Vector3.Distance(physical.Wrist.position, rebasedExpected) < .001f, "Rebase retained old wrist pose.");
        }
        finally
        {
            if (physical.Body != null) UnityEngine.Object.DestroyImmediate(physical.Body.gameObject);
            UnityEngine.Object.DestroyImmediate(owner);
        }
        SimulationMode previousMode = Physics.simulationMode;
        Physics.simulationMode = SimulationMode.Script;
        GameObject hand = null, wall = null;
        try
        {
            hand = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            hand.transform.localScale = Vector3.one * .08f;
            var body = hand.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.mass = .55f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.maxDepenetrationVelocity = 2;
            wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.position = new Vector3(0, 0, .35f);
            wall.transform.localScale = new Vector3(2, 2, .04f);
            Physics.SyncTransforms();
            const float dt = 1f / 72f;
            for (int i = 0; i < 180; i++)
            {
                HandAnatomy.DrivePosition(body, new Vector3(0, 0, .7f), Vector3.zero, 42, 145, dt);
                HandAnatomy.DriveRotation(body, turn, Vector3.zero, 40, 4, dt);
                Physics.Simulate(dt);
            }
            Check(body.position.z > .20f && body.position.z < .325f, "Physical hand must stop at the wall.");
            Debug.Log("[HandSystemTest] Wall position " + body.position + ", contact rotation error " +
                Quaternion.Angle(body.rotation, turn));
            for (int i = 0; i < 180; i++)
            {
                HandAnatomy.DrivePosition(body, Vector3.zero, Vector3.zero, 42, 145, dt);
                HandAnatomy.DriveRotation(body, turn, Vector3.zero, 40, 4, dt);
                Physics.Simulate(dt);
            }
            Check(Quaternion.Angle(body.rotation, turn) < 2f,
                "Free rotation did not settle: " + Quaternion.Angle(body.rotation, turn));
            Check(body.position.magnitude < .025f && body.linearVelocity.magnitude < .1f,
                "Drive failed to recover after contact.");
        }
        finally
        {
            if (hand != null) UnityEngine.Object.DestroyImmediate(hand);
            if (wall != null) UnityEngine.Object.DestroyImmediate(wall);
            Physics.simulationMode = previousMode;
        }
        Debug.Log("[HandSystemTest] PASS: grip mapping, calibration, symmetry, contact and recovery.");
    }
}
