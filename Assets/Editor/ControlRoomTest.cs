using System;
using System.Linq;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class ControlRoomTest
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("[ControlRoomTest] " + message);
    }

    public static void Run()
    {
        try
        {
            EditorSceneManager.OpenScene(StanleyMapImporter.Map2Scene);
            var map = GameObject.Find("Map 2 local geometry").transform;
            var data = MapLogicData.Load(2);
            var bridge = data.entities.First(e => e.name == "monitorbridgeA");
            var bridgeTransform = MapLogicData.Resolve(map, bridge.path);
            Vector3 authored = bridgeTransform.localPosition;
            var logic = new MapLogicRuntime(map, data, null, null);
            logic.Begin(false);
            Check(Vector3.Distance(authored, bridgeTransform.localPosition) < .001f,
                "A bridge moved away from its authored initial position.");
            foreach (int node in new[] { 5322, 5323, 5324 })
                Check(MapLogicData.Resolve(map, data.entities.First(e => e.node == node).path)
                    .GetComponent<ControlPanelButton>() != null, "Missing visible button " + node);
            logic.Press(5324);
            for (int i = 0; i < 62; i++) logic.Tick(Vector3.one * 10000, .1f);
            var screen = data.entities.First(e => e.name == "screenmoniters");
            Check(MapLogicData.Resolve(map, screen.path).GetComponent<MeshRenderer>().enabled,
                "The main monitor never turned on.");
            var trainSpec = data.entities.First(e => e.name == "monitorelevator");
            var train = MapLogicData.Resolve(map, trainSpec.path).GetComponent<ImportedTrackTrain>();
            Vector3 start = train.transform.position;
            logic.Press(5322);
            bool boarded = false;
            for (int i = 0; i < 12000; i++)
            {
                logic.Tick(Vector3.one * 10000, .1f);
                train.Advance(.1f);
                if (train.WaitingForBoarding && train.MonitorCabinOpen)
                {
                    train.CheckBoarding(train.transform.TransformPoint(new Vector3(0, 0, .1f)));
                    boarded = true;
                }
                else if (train.AtMonitorDestination) break;
            }
            Check(Vector3.Distance(start, train.transform.position) > 1, "The elevator did not move.");
            Check(boarded, "The elevator did not open at the pickup.");
            Check(train.AtMonitorDestination, "The elevator did not arrive and open.");
            logic.Dispose();
            Debug.Log("[ControlRoomTest] PASS: bridge, button visuals, monitors and elevator.");
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            if (Application.isBatchMode) EditorApplication.Exit(1);
            throw;
        }
    }
}
