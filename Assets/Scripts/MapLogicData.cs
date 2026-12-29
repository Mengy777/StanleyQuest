using System;
using UnityEngine;

namespace OfficeQuest
{
    [Serializable]
    public sealed class MapLogicData
    {
        [Serializable] public sealed class Shape { public string path; public Vector3 center, size; }
        [Serializable] public sealed class Link
        {
            public int output, input, target;
            public float delay;
            public bool once;
            public string parameter;
        }
        [Serializable] public sealed class Entity
        {
            public int node, target, orientationTarget = -1;
            public string path, name, kind, destination;
            public bool enabled, once, locked, usable, drawing, auto, useOrientation;
            public float spawnAngle, openAngle, speed, resetDelay, minimum, maximum, value;
            public float distance, startPos, lip, initialSpeed;
            public int velocityType;
            public bool worldToLocal;
            public Vector3 axis, moveDir;
            public Shape[] shapes;
            public string[] cues;
            public Link[] links;
        }
        public Entity[] entities;
        public static MapLogicData Load(int mapNumber = 1)
        {
            var asset = Resources.Load<TextAsset>("Story/Map" + mapNumber + "Logic");
            return asset != null ? JsonUtility.FromJson<MapLogicData>(asset.text) : null;
        }

        public static Transform Resolve(Transform root, string path)
        {
            if (root == null || string.IsNullOrEmpty(path)) return null;
            foreach (string part in path.Split('/'))
            {
                if (!int.TryParse(part, out int i) || i < 0 || i >= root.childCount) return null;
                root = root.GetChild(i);
            }
            return root;
        }
    }
}
