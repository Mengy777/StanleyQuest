using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Repairs only small, closed triangular holes in static world geometry.
// Existing vertices preserve UV and baked-lighting coordinates.
public static class WorldMeshRepair
{
    private struct Edge
    {
        public int from, to, a, b, sub, count;
        public Vector3 normal;
    }

    private static ulong Key(int a, int b) =>
        ((ulong)(uint)Mathf.Min(a, b) << 32) | (uint)Mathf.Max(a, b);

    public static void Run()
    {
        int total = 0;
        var seen = new HashSet<Mesh>();
        for (int number = 1; number <= 5; number++)
        {
            string scene = number == 1 ? StanleyMapImporter.ScenePath :
                number == 2 ? StanleyMapImporter.Map2Scene : number == 3 ? StanleyMapImporter.Map3Scene :
                number == 4 ? StanleyMapImporter.Map4Scene : StanleyMapImporter.Map5Scene;
            EditorSceneManager.OpenScene(scene);
            var root = GameObject.Find("Map " + number + " local geometry");
            if (root == null) continue;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.name != "static world geo" || filter.sharedMesh == null ||
                    !seen.Add(filter.sharedMesh)) continue;
                int fixedCount = Repair(filter.sharedMesh, filter.transform.lossyScale);
                if (fixedCount == 0) continue;
                total += fixedCount;
                EditorUtility.SetDirty(filter.sharedMesh);
            }
        }
        if (total > 0) AssetDatabase.SaveAssets();
        Debug.Log("[WorldMeshRepair] Filled " + total + " small planar holes.");
    }

    private static int Repair(Mesh mesh, Vector3 scale)
    {
        var vertices = mesh.vertices;
        if (vertices.Length < 3 || vertices.Length > 150000) return 0;
        var canonical = new int[vertices.Length];
        var positions = new Dictionary<Vector3Int, int>();
        const float precision = .00005f;
        for (int i = 0; i < vertices.Length; i++)
        {
            var v = vertices[i] / precision;
            var k = new Vector3Int(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y), Mathf.RoundToInt(v.z));
            if (!positions.TryGetValue(k, out int id)) { id = positions.Count; positions.Add(k, id); }
            canonical[i] = id;
        }
        var edges = new Dictionary<ulong, Edge>();
        var triangles = new List<int>[mesh.subMeshCount];
        for (int sub = 0; sub < mesh.subMeshCount; sub++)
        {
            triangles[sub] = new List<int>(mesh.GetTriangles(sub));
            var list = triangles[sub];
            for (int i = 0; i + 2 < list.Count; i += 3)
            {
                int a = list[i], b = list[i + 1], c = list[i + 2];
                Vector3 normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).normalized;
                if (normal.sqrMagnitude < .5f) continue;
                Add(a,b,sub,normal); Add(b,c,sub,normal); Add(c,a,sub,normal);
            }
        }
        void Add(int a, int b, int sub, Vector3 normal)
        {
            int x = canonical[a], y = canonical[b];
            if (x == y) return;
            ulong key = Key(x,y);
            if (edges.TryGetValue(key, out var e)) { e.count++; edges[key] = e; }
            else edges.Add(key, new Edge { from = x, to = y, a = a, b = b, sub = sub, count = 1, normal = normal });
        }
        var outgoing = new Dictionary<int, List<Edge>>();
        foreach (var e in edges.Values)
        {
            if (e.count != 1) continue;
            if (!outgoing.TryGetValue(e.from, out var list)) outgoing[e.from] = list = new List<Edge>();
            list.Add(e);
        }
        float worldScale = Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        if (worldScale < .0001f) return 0;
        int filled = 0;
        foreach (var group in outgoing.Values)
        foreach (var ab in group)
        {
            if (!outgoing.TryGetValue(ab.to, out var next)) continue;
            foreach (var bc in next)
            {
                if (bc.sub != ab.sub || Vector3.Dot(ab.normal, bc.normal) < .97f ||
                    !outgoing.TryGetValue(bc.to, out var last)) continue;
                foreach (var ca in last)
                {
                    if (ca.to != ab.from || ca.sub != ab.sub || Vector3.Dot(ab.normal, ca.normal) < .97f) continue;
                    // Each cycle is visited three times. Use the smallest vertex once.
                    if (ab.from >= ab.to || ab.from >= bc.to) continue;
                    Vector3 a = vertices[ab.a], b = vertices[bc.a], c = vertices[ca.a];
                    float longest = Mathf.Max((a-b).magnitude, Mathf.Max((b-c).magnitude, (c-a).magnitude)) * worldScale;
                    Vector3 cross = Vector3.Cross(c-a, b-a);
                    float area = cross.magnitude * .5f * worldScale * worldScale;
                    if (longest > .45f || area < .00001f || area > .025f ||
                        Vector3.Dot(cross.normalized, ab.normal) < .97f) continue;
                    triangles[ab.sub].Add(ab.a); triangles[ab.sub].Add(ca.a); triangles[ab.sub].Add(bc.a);
                    filled++;
                }
            }
        }
        if (filled > 0)
            for (int sub = 0; sub < triangles.Length; sub++) mesh.SetTriangles(triangles[sub], sub, false);
        return filled;
    }
}
