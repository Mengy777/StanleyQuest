using System;
using OfficeQuest;
using UnityEngine;

public static class RegressionSuite
{
    private static void AvatarContacts()
    {
        var owner = new GameObject("Contact test");
        var left = owner.AddComponent<PhysicalHand>();
        var right = owner.AddComponent<PhysicalHand>();
        var contacts = new GameObject("Avatar contact test").AddComponent<AvatarCollision>();
        try
        {
            left.Initialize(true, null);
            right.Initialize(false, null);
            contacts.Bind(left, right);
            left.AvatarContacts = contacts;
            right.AvatarContacts = contacts;
            left.SetTracking(true, new Pose(new Vector3(-2, 2, 0), Quaternion.identity),
                default, 0, 0, false, new Vector3(-2, 2, 0), .6f);
            right.SetTracking(true, new Pose(new Vector3(2, 2, 0), Quaternion.identity),
                default, 0, 0, false, new Vector3(2, 2, 0), .6f);
            contacts.SetPose(Vector3.up * 1.6f, Vector3.forward, 1,
                true, Vector3.left, Vector3.left * 1.2f, left.Wrist.position,
                true, Vector3.right, Vector3.right * 1.2f, right.Wrist.position);
            typeof(AvatarCollision).GetMethod("FixedUpdate",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(contacts, null);
            var capsules = contacts.GetComponentsInChildren<CapsuleCollider>();
            if (capsules.Length != 6 || Physics.GetIgnoreLayerCollision(HandAnatomy.Layer, HandAnatomy.AvatarLayer)
                || !Physics.GetIgnoreLayerCollision(0, HandAnatomy.AvatarLayer)
                || Physics.GetIgnoreCollision(left.Shapes[0], right.Shapes[0])
                || !Physics.GetIgnoreCollision(left.Shapes[0], capsules[2])
                || Physics.GetIgnoreCollision(left.Shapes[0], capsules[0]))
                throw new Exception("Hand and avatar contact filtering is incorrect.");
            Debug.Log("[RegressionSuite] PASS: hand and avatar contact filtering.");
        }
        finally
        {
            if (left.Body != null) UnityEngine.Object.DestroyImmediate(left.Body.gameObject);
            if (right.Body != null) UnityEngine.Object.DestroyImmediate(right.Body.gameObject);
            UnityEngine.Object.DestroyImmediate(contacts.gameObject);
            UnityEngine.Object.DestroyImmediate(owner);
        }
    }

    public static void Run()
    {
        try
        {
            HandSystemTest.Run();
            AvatarContacts();
            HandSystemTest.ValidateScenes();
            MapLogicTest.Run();
            NarrativeTest.Run();
            StanleyUpdateTest.Run();
            StoryRouteTest.Run();
            ControlRoomTest.Run();
            Debug.Log("[RegressionSuite] PASS");
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(1);
            throw;
        }
    }
}
