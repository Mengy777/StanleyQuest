using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OfficeQuest;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class StanleyMapImporter
{
    private static bool batchImport;
    public const string Root = "Assets/ThirdPartyGameData/Map1";
    public const string ScenePath = Root + "/Map1VR.unity";
    public const string Map2Root = "Assets/ThirdPartyGameData/Map2";
    public const string Map2Scene = Map2Root + "/Map2VR.unity";
    public const string Map3Root = "Assets/ThirdPartyGameData/Map3";
    public const string Map3Scene = Map3Root + "/Map3VR.unity";
    public const string Map4Root = "Assets/ThirdPartyGameData/Map4";
    public const string Map4Scene = Map4Root + "/Map4VR.unity";
    public const string Map5Root = "Assets/ThirdPartyGameData/Map5";
    public const string Map5Scene = Map5Root + "/Map5VR.unity";

    [Serializable] private sealed class MapData
    {
        public Node[] nodes;
        public MeshSpec[] meshes;
        public MaterialSpec[] materials;
        public string[] lightmaps;
    }

    [Serializable] private sealed class MeshSpec
    {
        public long offset;
        public int vertexCount, subMeshCount;
        public bool normals, uv, uv2;
    }

    [Serializable] private sealed class MaterialSpec
    {
        public string name, texture;
        public Color color;
        public Vector2 scale, offset;
        public int mode;
        public float cutoff;
    }

    [Serializable] private sealed class ColliderSpec
    {
        public string kind;
        public int mesh, direction;
        public Vector3 center, size;
        public float radius, height;
    }

    [Serializable] private sealed class LightSpec
    {
        public int type;
        public Color color;
        public float intensity, range, spotAngle;
    }

    [Serializable] private sealed class Node
    {
        public string name;
        public int parent, mesh;
        public int[] materials;
        public Vector3 position, scale;
        public Quaternion rotation;
        public ColliderSpec[] colliders;
        public LightSpec light;
        public bool door;
        public string storyCue;
        public Vector3 cueCenter, cueSize;
        public int lightmap;
        public Vector4 lightmapST;
    }

    public const string MenuRoot = "Assets/ThirdPartyGameData/MenuPC";

    private static string TexturePath(string root, string name) =>
        name.StartsWith("Assets/", StringComparison.Ordinal) ? name : root + "/Textures/" + name;

    [MenuItem("StanleyQuest/Import local Map 1")]
    public static void Import()
    {
        if (!File.Exists(Root + "/map.json") || !File.Exists(Root + "/meshes.bytes"))
            throw new FileNotFoundException("Export the local Map 1 data first.");
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            throw new OperationCanceledException("Import canceled.");
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        CreateGeometry(Root, false);
        var player = new GameObject("VR player").AddComponent<OfficeBootstrap>();
        player.ConfigureImportedEnvironment(new Vector3(-17.36f, 0, -22.56f) * 2f, 90);
        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new Exception("Could not save local Map 1 scene.");
        AssetDatabase.SaveAssets();
        Debug.Log("[StanleyMapImporter] Local Map 1 imported.");
    }

    [MenuItem("StanleyQuest/Import local Map 2")]
    public static void ImportMap2()
    {
        ImportAdditionalMap(2);
    }

    [MenuItem("StanleyQuest/Import local Freedom ending")]
    public static void ImportMap3()
    {
        ImportAdditionalMap(3);
    }

    [MenuItem("StanleyQuest/Import local Confusion route")]
    public static void ImportMap4() => ImportAdditionalMap(4);

    [MenuItem("StanleyQuest/Import local Confusion restart")]
    public static void ImportMap5() => ImportAdditionalMap(5);

    public static void ImportExtraRoutes()
    {
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        batchImport = true;
        try
        {
            for (int number = 6; number <= StoryMapCatalog.LastMap; number++)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(StoryMapCatalog.ScenePath(number)) != null) continue;
                ImportAdditionalMap(number);
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                EditorUtility.UnloadUnusedAssetsImmediate();
            }
        }
        finally { batchImport = false; }
    }

    private static void ImportAdditionalMap(int number)
    {
        string scenePath = StoryMapCatalog.ScenePath(number);
        string root = Path.GetDirectoryName(scenePath).Replace('\\', '/');
        if (!File.Exists(root + "/map.json") || !File.Exists(root + "/meshes.bytes"))
            throw new FileNotFoundException("Export local Map " + number + " first.");
        if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            throw new OperationCanceledException("Import canceled.");
        if (!batchImport) AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var map = CreateGeometry(root, false, number);
        // Map 2's info_player_start sits in an off-route reflectivity reference cube.
        // The first elevator destination is the actual entrance to the playable route.
        string[] spawnNames = number == 2 ? new[] { "teleportdest1" } :
            new[] { "info_player_start", "Player Start", "PLAYER START", "apartmentendingstart",
                "teleportdest1", "teleportdest", "introcamera5" };
        var transforms = map.GetComponentsInChildren<Transform>(true);
        var spawn = spawnNames.Select(name => transforms.FirstOrDefault(t =>
            string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(t => t != null);
        if (spawn == null)
            spawn = transforms.FirstOrDefault(t => t.name.StartsWith("info_player_start (", StringComparison.OrdinalIgnoreCase));
        // The Eight scene has no player-start entity. Enter from its door.
        if (spawn == null && number == 30)
            spawn = transforms.FirstOrDefault(t => t.name == "door16-combined-boss-enter");
        if (spawn == null && number >= 6)
        {
            var data = MapLogicData.Load(number);
            var destination = data.entities.FirstOrDefault(e => e.kind == "destination");
            if (destination != null) spawn = MapLogicData.Resolve(map.transform, destination.path);
        }
        if (spawn == null) throw new Exception("Map " + number + " spawn is missing.");
        var player = new GameObject("VR player").AddComponent<OfficeBootstrap>();
        Vector3 facing = Vector3.ProjectOnPlane(spawn.forward, Vector3.up);
        if (facing.sqrMagnitude < .01f) facing = Vector3.Cross(spawn.right, Vector3.up);
        Vector3 position = spawn.position + (number == 2 ? Vector3.up * .06f : Vector3.zero);
        if (number == 30) position -= facing.normalized * 1.2f;
        if (spawn.name.IndexOf("camera", StringComparison.OrdinalIgnoreCase) >= 0)
            position -= Vector3.up * 1.65f;
        if (number >= 6)
        {
            Physics.SyncTransforms();
            if (Physics.Raycast(position + Vector3.up * .4f, Vector3.down, out var floor, 3f,
                ~0, QueryTriggerInteraction.Ignore) && floor.normal.y > .65f)
                position = floor.point + Vector3.up * .05f;
        }
        player.ConfigureImportedEnvironment(position, Quaternion.LookRotation(facing, Vector3.up).eulerAngles.y, number);
        if (!EditorSceneManager.SaveScene(scene, scenePath)) throw new Exception("Could not save Map " + number);
        AssetDatabase.SaveAssets();
        Debug.Log("[StanleyMapImporter] Local Map " + number + " imported.");
    }

    private static GameObject CreateGeometry(string rootPath, bool menu, int mapNumber = 1)
    {
        string jsonPath = rootPath + "/map.json";
        string bankPath = rootPath + "/GeneratedMapAssets.asset";
        var data = JsonUtility.FromJson<MapData>(File.ReadAllText(jsonPath));
        if (data == null || data.meshes.Length == 0 || data.nodes.Length == 0)
            throw new InvalidDataException("Map data is empty.");

        var logic = menu ? null : MapLogicData.Load(mapNumber);
        if (!menu && logic?.entities == null)
            throw new FileNotFoundException("Export Map1Logic.json before importing Map 1.");
        var logicNodes = logic?.entities.ToDictionary(e => e.node);
        var lightmaps = new List<Texture2D>();
        if (!menu)
        {
            foreach (string name in data.materials.Select(m => m.texture).Where(n => !string.IsNullOrEmpty(n)).Distinct())
            {
                var textureImporter = AssetImporter.GetAtPath(TexturePath(rootPath, name)) as TextureImporter;
                if (textureImporter == null) continue;
                var android = textureImporter.GetPlatformTextureSettings("Android");
                if (textureImporter.maxTextureSize == 2048 && textureImporter.anisoLevel >= 4 &&
                    android.overridden && android.format == TextureImporterFormat.ASTC_6x6) continue;
                textureImporter.maxTextureSize = 2048;
                textureImporter.anisoLevel = 4;
                android.overridden = true;
                android.maxTextureSize = 2048;
                android.format = TextureImporterFormat.ASTC_6x6;
                textureImporter.SetPlatformTextureSettings(android);
                textureImporter.SaveAndReimport();
            }
        }
        foreach (string name in data.lightmaps ?? Array.Empty<string>())
        {
            string path = rootPath + "/Lightmaps/" + name;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new FileNotFoundException("Missing lightmap: " + path);
            if (importer.textureType != TextureImporterType.Default || importer.sRGBTexture)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = true;
                importer.maxTextureSize = 2048;
                var android = importer.GetPlatformTextureSettings("Android");
                android.overridden = true;
                android.maxTextureSize = 2048;
                android.format = TextureImporterFormat.ASTC_6x6;
                importer.SetPlatformTextureSettings(android);
                importer.SaveAndReimport();
            }
            lightmaps.Add(AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        }

        // This bank is generated from the local export and can be recreated.
        if (AssetDatabase.LoadAssetAtPath<Mesh>(bankPath) != null)
            AssetDatabase.DeleteAsset(bankPath);
        var meshes = new Mesh[data.meshes.Length];
        var worldMeshes = new HashSet<int>(data.nodes.Where(n => n.name == "static world geo" && n.mesh >= 0)
            .Select(n => n.mesh));
        int removedTriangles = 0, repairedHoles = 0;
        using (var stream = File.OpenRead(rootPath + "/meshes.bytes"))
        using (var reader = new BinaryReader(stream))
        {
            for (int i = 0; i < meshes.Length; i++)
            {
                var spec = data.meshes[i];
                stream.Position = spec.offset;
                var mesh = new Mesh { name = "Map1 mesh " + i };
                if (spec.vertexCount > 65535) mesh.indexFormat = IndexFormat.UInt32;
                var vertices = new Vector3[spec.vertexCount];
                for (int n = 0; n < vertices.Length; n++)
                    vertices[n] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                if (!menu && worldMeshes.Contains(i)) WeldWorldSeams(vertices);
                mesh.vertices = vertices;
                if (spec.normals)
                {
                    var normals = new Vector3[vertices.Length];
                    for (int n = 0; n < normals.Length; n++)
                        normals[n] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    mesh.normals = normals;
                }
                if (spec.uv)
                {
                    var uv = new Vector2[vertices.Length];
                    for (int n = 0; n < uv.Length; n++)
                        uv[n] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                    mesh.uv = uv;
                }
                if (spec.uv2)
                {
                    var uv2 = new Vector2[vertices.Length];
                    for (int n = 0; n < uv2.Length; n++)
                        uv2[n] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
                    mesh.uv2 = uv2;
                }
                mesh.subMeshCount = spec.subMeshCount;
                for (int sub = 0; sub < spec.subMeshCount; sub++)
                {
                    int count = checked((int)reader.ReadUInt32());
                    var indices = new int[count];
                    for (int n = 0; n < count; n++) indices[n] = checked((int)reader.ReadUInt32());
                    if (!menu) indices = CleanTriangles(vertices, indices, ref removedTriangles);
                    mesh.SetTriangles(indices, sub, false);
                }
                if (!spec.normals) mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                if (!menu && worldMeshes.Contains(i))
                    repairedHoles += WorldMeshRepair.Repair(mesh, Vector3.one * 2f);
                meshes[i] = mesh;
            }
        }
        if (!menu) Debug.Log("[StanleyMapImporter] Removed degenerate triangles: " + removedTriangles +
            ", repaired small holes: " + repairedHoles);
        AssetDatabase.CreateAsset(meshes[0], bankPath);
        for (int i = 1; i < meshes.Length; i++) AssetDatabase.AddObjectToAsset(meshes[i], bankPath);

        var shader = menu ? Shader.Find("Standard") : Resources.Load<Shader>("MapSurface");
        if (shader == null) throw new Exception("Map surface shader is unavailable.");
        var invisibleShader = Resources.Load<Shader>("MapInvisible");
        if (invisibleShader == null) throw new Exception("Invisible surface shader is unavailable.");
        var invisible = new Material(invisibleShader) { name = "Invisible tool surface" };
        AssetDatabase.AddObjectToAsset(invisible, bankPath);
        var materials = new Material[data.materials.Length];
        for (int i = 0; i < materials.Length; i++)
        {
            var spec = data.materials[i];
            var surfaceShader = !menu && string.Equals(spec.name, "cursor_mat", StringComparison.OrdinalIgnoreCase)
                ? Resources.Load<Shader>("MapCursor") : shader;
            var material = new Material(surfaceShader) { name = "Map1 " + spec.name };
            material.color = spec.color;
            if (mapNumber == 3 && spec.name == "Default-Material")
                material.color = new Color(.22f, .25f, .27f);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", 0.15f);
            if (!menu && material.HasProperty("_Emission"))
                material.SetFloat("_Emission", spec.name.IndexOf("light_panel_mat", StringComparison.OrdinalIgnoreCase) >= 0 ? .35f
                    : spec.name.IndexOf("computerscreens", StringComparison.OrdinalIgnoreCase) >= 0 ? .3f : 0f);
            material.enableInstancing = true;
            if (material.HasProperty("_Mode")) ConfigureRenderMode(material, spec.mode, spec.cutoff);
            // The outdoor cloud cards use texture alpha in the source scene.
            if (mapNumber == 3 && spec.name.StartsWith("cloud", StringComparison.OrdinalIgnoreCase))
            {
                ConfigureRenderMode(material, 2, .5f);
                material.SetInt("_Cull", (int)CullMode.Off);
            }
            // The original window shader uses refraction and its own tint. Its
            // serialized _Color is white, so using it directly makes opaque panes.
            if (!menu && spec.mode >= 2 &&
                spec.name.IndexOf("glasswindow", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                bool frosted = spec.name.IndexOf("frosted", StringComparison.OrdinalIgnoreCase) >= 0;
                material.color = new Color(.38f, .53f, .51f, frosted ? .16f : .09f);
                material.SetInt("_Cull", (int)CullMode.Off);
            }
            if (!string.IsNullOrEmpty(spec.texture))
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath(rootPath, spec.texture));
                if (texture != null)
                {
                    material.mainTexture = texture;
                    material.mainTextureScale = spec.scale;
                    material.mainTextureOffset = spec.offset;
                }
            }
            AssetDatabase.AddObjectToAsset(material, bankPath);
            materials[i] = material;
        }
        var fallback = new Material(shader) { name = "Map1 fallback" };
        fallback.color = new Color(0.65f, 0.65f, 0.65f);
        AssetDatabase.AddObjectToAsset(fallback, bankPath);
        AssetDatabase.SaveAssets();

        var root = new GameObject(menu ? "Original PC menu office" : "Map " + mapNumber + " local geometry");
        // The source map's door height is about 1.11 units. Convert to human scale.
        root.transform.localScale = Vector3.one * 2f;
        var objects = new GameObject[data.nodes.Length];
        var inactiveVariants = new bool[data.nodes.Length];
        var lightmapBindings = new List<ImportedLightmaps.Binding>();
        var streamingAreas = new List<Transform>();
        for (int i = 0; i < objects.Length; i++)
        {
            var node = data.nodes[i];
            var obj = new GameObject(node.name);
            objects[i] = obj;
            if (menu) obj.layer = MenuBackdrop.Layer;
            obj.transform.SetParent(node.parent < 0 ? root.transform : objects[node.parent].transform, false);
            obj.transform.localPosition = node.position;
            obj.transform.localRotation = node.rotation;
            obj.transform.localScale = node.scale;
            // Replace the source's white backdrop with the Freedom sky.
            if (mapNumber == 3 && node.materials != null && node.materials.Any(index => index >= 0 &&
                index < data.materials.Length && data.materials[index].name == "whiteparadox_mat"))
            {
                obj.SetActive(false);
                continue;
            }
            // A reflectivity calibration cube surrounds the Map 2 player start.
            // It is an editor reference object and also has a solid collider.
            if (mapNumber == 2 && node.name == "static world geo" && node.materials != null &&
                node.materials.Any(index => index >= 0 && index < data.materials.Length &&
                    data.materials[index].name == "reflectivity_20_mat"))
            {
                obj.SetActive(false);
                continue;
            }
            // The starting route remains resident. Other map sections can be
            // activated independently as the player approaches them.
            if (!menu && node.parent < 0 && node.name.StartsWith("Area_", StringComparison.Ordinal))
            {
                string[] parts = node.name.Split('_');
                if (mapNumber <= 3 && parts.Length > 1 && int.TryParse(parts[1], out int area) &&
                    (mapNumber == 2 ? area > 1 : area > 6 && area != 27))
                    streamingAreas.Add(obj.transform);
                else if (mapNumber >= 6 && node.name.EndsWith("_STATIC", StringComparison.OrdinalIgnoreCase))
                    streamingAreas.Add(obj.transform);
            }
            // Alternate story states are activated by the original game's logic.
            // The exported scene has no such logic, so keep them inactive initially.
            inactiveVariants[i] = node.name.StartsWith("zaxis_", StringComparison.OrdinalIgnoreCase)
                || (node.parent >= 0 && inactiveVariants[node.parent]);
            if (inactiveVariants[i])
            {
                obj.SetActive(false);
                continue;
            }
            // Loose paper on the floor belongs to alternate clutter states. Keep desk papers.
            if (!menu && node.mesh >= 0 && IsLoosePaper(node.name) &&
                Mathf.Abs(obj.transform.position.y) <= .12f)
            {
                obj.SetActive(false);
                continue;
            }
            bool worldSurface = node.name == "static world geo";
            bool toolSurface = node.materials != null && node.materials.Length > 0 && node.materials.All(index =>
                index >= 0 && index < data.materials.Length && IsHiddenSurfaceMaterial(data.materials[index].name, worldSurface));
            if (node.mesh >= 0 && !toolSurface)
            {
                obj.AddComponent<MeshFilter>().sharedMesh = meshes[node.mesh];
                var renderer = obj.AddComponent<MeshRenderer>();
                var assigned = new Material[meshes[node.mesh].subMeshCount];
                for (int n = 0; n < assigned.Length; n++)
                {
                    int index = node.materials != null && n < node.materials.Length ? node.materials[n] : -1;
                    assigned[n] = index >= 0 && index < materials.Length
                        ? (IsHiddenSurfaceMaterial(data.materials[index].name, worldSurface) ? invisible : materials[index]) : fallback;
                }
                renderer.sharedMaterials = assigned;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                if (!menu && worldSurface)
                    GameObjectUtility.SetStaticEditorFlags(obj, StaticEditorFlags.BatchingStatic);
                if (node.lightmap >= 0 && node.lightmap < lightmaps.Count)
                    lightmapBindings.Add(new ImportedLightmaps.Binding
                    { renderer = renderer, index = node.lightmap, scaleOffset = node.lightmapST });
            }
            MapLogicData.Entity logicNode = null;
            if (logicNodes != null) logicNodes.TryGetValue(i, out logicNode);
            bool hinged = logicNode != null && logicNode.kind == "door";
            foreach (var col in menu || node.name == "theroomrightdoor (1)"
                ? Array.Empty<ColliderSpec>() : node.colliders ?? Array.Empty<ColliderSpec>())
            {
                switch (col.kind)
                {
                    case "BoxCollider":
                        var box = obj.AddComponent<BoxCollider>();
                        box.center = col.center;
                        box.size = col.size;
                        break;
                    case "SphereCollider":
                        var sphere = obj.AddComponent<SphereCollider>();
                        sphere.center = col.center;
                        sphere.radius = col.radius;
                        break;
                    case "CapsuleCollider":
                        var capsule = obj.AddComponent<CapsuleCollider>();
                        capsule.center = col.center;
                        capsule.radius = col.radius;
                        capsule.height = col.height;
                        capsule.direction = col.direction;
                        break;
                    case "MeshCollider":
                        if (!hinged && col.mesh >= 0)
                            obj.AddComponent<MeshCollider>().sharedMesh = meshes[col.mesh];
                        break;
                }
            }
            if (hinged)
            {
                var door = obj.AddComponent<ImportedHingedDoor>();
                door.Configure(logicNode);
                if (logicNode.usable && obj.GetComponent<OfficeAction>() == null) obj.AddComponent<OfficeAction>();
            }
            else if (logicNode != null && logicNode.kind == "button" && obj.GetComponent<OfficeAction>() == null)
                obj.AddComponent<OfficeAction>();
        }

        // Limit dynamic lights for the standalone headset.
        // Start in the clear floor area beside the first door.
        var spawn = new Vector3(-17.36f, 0, -22.56f) * 2f;
        var lights = Enumerable.Range(0, objects.Length)
            .Where(i => data.nodes[i].light != null && data.nodes[i].light.range > 0)
            .OrderBy(i => (objects[i].transform.position - spawn).sqrMagnitude).Take(menu ? 24 : (lightmaps.Count > 0 ? 0 : 12));
        foreach (int i in lights)
        {
            var spec = data.nodes[i].light;
            if (spec.type < 0 || spec.type > 2) continue;
            var light = objects[i].AddComponent<Light>();
            light.type = (LightType)spec.type;
            light.color = spec.color;
            light.intensity = Mathf.Clamp(spec.intensity, 0.1f, 3f);
            light.range = Mathf.Clamp(spec.range * 2f, 1f, 32f);
            light.spotAngle = Mathf.Clamp(spec.spotAngle, 15f, 150f);
            light.renderMode = LightRenderMode.ForceVertex;
            light.shadows = LightShadows.None;
            light.cullingMask = menu ? 1 << MenuBackdrop.Layer : ~(1 << MenuBackdrop.Layer);
        }
        if (!menu)
        {
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = lightmaps.Count > 0 ? new Color(.35f, .35f, .35f) : new Color(.65f, .65f, .65f);
        var fill = new GameObject("VR fill light").AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.transform.rotation = Quaternion.Euler(50, -30, 0);
        fill.intensity = lightmaps.Count > 0 ? .2f : .65f;
        fill.shadows = LightShadows.None;
        fill.cullingMask = ~(1 << MenuBackdrop.Layer);
        }
        root.AddComponent<ImportedLightmaps>().Configure(lightmaps.ToArray(), lightmapBindings.ToArray(), menu, !menu);
        if (!menu && streamingAreas.Count > 0)
            root.AddComponent<MapAreaVisibility>().Configure(streamingAreas.ToArray(),
                mapNumber == 10 || mapNumber == 15 || mapNumber == 24 || mapNumber == 26,
                mapNumber >= 6 ? 60f : 22f, mapNumber >= 6 ? 72f : 28f);
        return root;
    }

    private static bool IsHiddenSurfaceMaterial(string name, bool worldSurface = false)
    {
        return name.StartsWith("tools", StringComparison.OrdinalIgnoreCase)
            || (!worldSurface && name.StartsWith("dev_measure", StringComparison.OrdinalIgnoreCase))
            || string.Equals(name, "probegrad_white", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "buttonhevscr_mat", StringComparison.OrdinalIgnoreCase);
    }

    // UV and lightmap seams often duplicate a position. Match nearly identical
    // world vertices while keeping their separate UVs and normals.
    private static void WeldWorldSeams(Vector3[] vertices)
    {
        const float cell = .00005f;
        var positions = new Dictionary<Vector3Int, Vector3>();
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 v = vertices[i];
            var key = new Vector3Int(Mathf.RoundToInt(v.x / cell), Mathf.RoundToInt(v.y / cell),
                Mathf.RoundToInt(v.z / cell));
            if (positions.TryGetValue(key, out Vector3 representative)) vertices[i] = representative;
            else positions.Add(key, v);
        }
    }

    // Source meshes contain collapsed faces along some floor and wall seams.
    // Keep the vertices and UVs intact so lightmap coordinates remain valid.
    private static int[] CleanTriangles(Vector3[] vertices, int[] indices, ref int removed)
    {
        var result = new List<int>(indices.Length);
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            Vector3 ab = vertices[b] - vertices[a], ac = vertices[c] - vertices[a];
            float edge = Mathf.Max(ab.sqrMagnitude, Mathf.Max(ac.sqrMagnitude, (vertices[c] - vertices[b]).sqrMagnitude));
            if (edge <= 1e-12f || Vector3.Cross(ab, ac).sqrMagnitude <= edge * edge * 1e-8f)
            {
                removed++;
                continue;
            }
            result.Add(a); result.Add(b); result.Add(c);
        }
        return result.Count == indices.Length ? indices : result.ToArray();
    }

    private static bool IsLoosePaper(string name) => name.StartsWith("prop_", StringComparison.OrdinalIgnoreCase)
        && (name.IndexOf(" : papers_", StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf(" : paper_single", StringComparison.OrdinalIgnoreCase) >= 0);

    private static void ConfigureRenderMode(Material material, int mode, float cutoff)
    {
        material.SetFloat("_Mode", mode);
        material.SetFloat("_Cutoff", Mathf.Clamp01(cutoff));
        material.DisableKeyword("_ALPHATEST_ON");
        material.DisableKeyword("_ALPHABLEND_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        if (mode == 1)
        {
            material.SetOverrideTag("RenderType", "TransparentCutout");
            material.SetInt("_SrcBlend", (int)BlendMode.One);
            material.SetInt("_DstBlend", (int)BlendMode.Zero);
            material.SetInt("_ZWrite", 1);
            material.EnableKeyword("_ALPHATEST_ON");
            material.renderQueue = (int)RenderQueue.AlphaTest;
        }
        else if (mode == 2 || mode == 3)
        {
            material.SetOverrideTag("RenderType", "Transparent");
            material.SetInt("_SrcBlend", (int)(mode == 2 ? BlendMode.SrcAlpha : BlendMode.One));
            material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0);
            material.EnableKeyword(mode == 2 ? "_ALPHABLEND_ON" : "_ALPHAPREMULTIPLY_ON");
            material.renderQueue = (int)RenderQueue.Transparent;
        }
        else
        {
            material.SetOverrideTag("RenderType", "");
            material.SetInt("_SrcBlend", (int)BlendMode.One);
            material.SetInt("_DstBlend", (int)BlendMode.Zero);
            material.SetInt("_ZWrite", 1);
            material.renderQueue = -1;
        }
    }

    public static void ImportAndBuild()
    {
        Import();
        ValidateAndBuild();
    }

    public static void ImportExpandedAndBuild()
    {
        if (!File.Exists(Map4Scene)) ImportMap4();
        EditorUtility.UnloadUnusedAssetsImmediate();
        if (!File.Exists(Map5Scene)) ImportMap5();
        EditorUtility.UnloadUnusedAssetsImmediate();
        ValidateAndBuild();
    }

    public static void ImportStoryMaps()
    {
        ImportMap2();
        ImportMap3();
        if (File.Exists(Map4Root + "/map.json")) ImportMap4();
        if (File.Exists(Map5Root + "/map.json")) ImportMap5();
        StoryRouteTest.Run();
    }

    public static void ValidateAndBuild()
    {
        WorldMeshRepair.Run();
        StoryVoiceBankTest.Run();
        StanleyUpdateTest.Run();
        HandSystemTest.Run();
        NarrativeTest.Run();
        MapLogicTest.Run();
        StoryRouteTest.Run();
        HandSystemTest.ValidateScenes();
        EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        StanleyQuestBuild.BuildStanleyQuestAndroid();
    }
}
