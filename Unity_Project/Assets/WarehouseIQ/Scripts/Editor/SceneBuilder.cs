using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using WarehouseIQ.Runtime;

namespace WarehouseIQ.EditorTools
{
    /// <summary>
    /// Generates every asset the game needs from code: materials, the material library, the robot
    /// prefab and the Warehouse scene with all references wired up. Running it again simply
    /// regenerates the same assets, so the project never depends on hand-made scene edits.
    /// Menu: WarehouseIQ > Rebuild Scene and Assets.
    /// </summary>
    public static class SceneBuilder
    {
        public const string Root = "Assets/WarehouseIQ";
        public const string MaterialsFolder = Root + "/Materials";
        public const string PrefabsFolder = Root + "/Prefabs";
        public const string ScenesFolder = Root + "/Scenes";
        public const string ScenePath = ScenesFolder + "/Warehouse.unity";
        public const string LibraryPath = MaterialsFolder + "/MaterialLibrary.asset";
        public const string RobotPrefabPath = PrefabsFolder + "/Robot.prefab";

        [MenuItem("WarehouseIQ/Rebuild Scene and Assets", priority = 0)]
        public static void BuildAll()
        {
            EnsureFolder(MaterialsFolder);
            EnsureFolder(PrefabsFolder);
            EnsureFolder(ScenesFolder);
            var library = BuildMaterials();
            var prefab = BuildRobotPrefab(library);
            BuildScene(library, prefab);
            ConfigureProjectSettings();
            AssetDatabase.SaveAssets();
            Debug.Log("[WarehouseIQ] Scene and assets generated at " + ScenePath);
        }

        public static bool SceneExists() => File.Exists(ScenePath);

        // =====================================================================
        //  Materials
        // =====================================================================

        private static MaterialLibrary BuildMaterials()
        {
            var lib = AssetDatabase.LoadAssetAtPath<MaterialLibrary>(LibraryPath);
            if (lib == null)
            {
                lib = ScriptableObject.CreateInstance<MaterialLibrary>();
                AssetDatabase.CreateAsset(lib, LibraryPath);
            }

            lib.floor = Lit("Floor", new Color(0.43f, 0.45f, 0.47f), 0.0f, 0.35f);
            lib.floorMarkingYellow = Lit("MarkingYellow", new Color(1.0f, 0.76f, 0.05f), 0f, 0.4f, 0.15f);
            lib.floorMarkingWhite = Lit("MarkingWhite", new Color(0.92f, 0.93f, 0.95f), 0f, 0.4f);
            lib.wall = Lit("Wall", new Color(0.22f, 0.25f, 0.30f), 0f, 0.2f);
            lib.shelfFrame = Lit("ShelfFrame", new Color(0.13f, 0.30f, 0.62f), 0.6f, 0.5f);
            lib.shelfBoard = Lit("ShelfBoard", new Color(0.55f, 0.58f, 0.62f), 0.5f, 0.35f);
            lib.package = Lit("Package", new Color(0.72f, 0.53f, 0.33f), 0f, 0.15f);
            lib.packageTape = Lit("PackageTape", new Color(0.86f, 0.78f, 0.62f), 0f, 0.3f);
            lib.chargerPad = Lit("ChargerPad", new Color(0.10f, 0.32f, 0.20f), 0.2f, 0.5f);
            lib.chargerPost = Lit("ChargerPost", new Color(0.18f, 0.20f, 0.24f), 0.5f, 0.5f);
            lib.chargerLight = Lit("ChargerLight", new Color(0.2f, 0.95f, 0.45f), 0f, 0.6f, 1.6f);
            lib.dockPad = Lit("DockPad", new Color(0.10f, 0.20f, 0.46f), 0.1f, 0.45f);
            lib.dockStripeDark = Lit("StripeDark", new Color(0.08f, 0.08f, 0.09f), 0f, 0.3f);
            lib.conveyor = Lit("Conveyor", new Color(0.30f, 0.32f, 0.36f), 0.7f, 0.6f);
            lib.pillar = Lit("Pillar", new Color(0.62f, 0.62f, 0.60f), 0f, 0.2f);
            lib.barrier = Lit("Barrier", new Color(1.0f, 0.42f, 0.08f), 0f, 0.45f, 0.25f);
            lib.robotBody = Lit("RobotBody", new Color(0.88f, 0.90f, 0.93f), 0.2f, 0.65f);
            lib.robotBody.EnableKeyword("_EMISSION");
            lib.robotDark = Lit("RobotDark", new Color(0.12f, 0.13f, 0.16f), 0.4f, 0.55f);
            lib.robotAccent = Lit("RobotAccent", new Color(0.25f, 0.55f, 1f), 0f, 0.6f, 0.4f);
            lib.statusLight = Lit("StatusLight", new Color(0.3f, 1f, 0.5f), 0f, 0.8f, 2f);
            lib.batteryBack = Lit("BatteryBack", new Color(0.05f, 0.06f, 0.08f), 0f, 0.3f);
            lib.batteryFill = Lit("BatteryFill", new Color(0.2f, 0.9f, 0.4f), 0f, 0.5f, 0.6f);
            lib.selectionRing = Lit("SelectionRing", new Color(1f, 0.82f, 0.1f), 0f, 0.5f, 1.2f);
            lib.pathLine = Unlit("PathLine", Color.white);
            lib.cursorValid = Unlit("CursorValid", new Color(0.25f, 1f, 0.45f, 0.45f));
            lib.cursorInvalid = Unlit("CursorInvalid", new Color(1f, 0.25f, 0.25f, 0.45f));
            EditorUtility.SetDirty(lib);
            return lib;
        }

        private static Shader FindLitShader()
        {
            return Shader.Find("Standard") ?? Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Diffuse");
        }

        private static Material Lit(string name, Color color, float metallic, float smoothness, float emission = 0f)
        {
            var mat = LoadOrCreate(name, FindLitShader());
            mat.color = color;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
            if (emission > 0f)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", color * emission);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                // The emission keyword stays enabled on robot parts that are tinted at runtime.
                if (name == "RobotAccent" || name == "StatusLight" || name == "BatteryFill") mat.EnableKeyword("_EMISSION");
            }
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material Unlit(string name, Color color)
        {
            var shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            var mat = LoadOrCreate(name, shader);
            mat.color = color;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material LoadOrCreate(string name, Shader shader)
        {
            string path = MaterialsFolder + "/" + name + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }
            return mat;
        }

        // =====================================================================
        //  Robot prefab
        // =====================================================================

        private static RobotView BuildRobotPrefab(MaterialLibrary lib)
        {
            var root = new GameObject("Robot");
            var view = root.AddComponent<RobotView>();

            Part(root.transform, "Base", PrimitiveType.Cube, new Vector3(0, 0.11f, 0), new Vector3(0.74f, 0.14f, 0.74f), lib.robotDark);
            var bodyPart = Part(root.transform, "Body", PrimitiveType.Cube, new Vector3(0, 0.28f, 0), new Vector3(0.68f, 0.2f, 0.68f), lib.robotBody);
            var accent = Part(root.transform, "AccentStripe", PrimitiveType.Cube, new Vector3(0, 0.2f, 0), new Vector3(0.70f, 0.045f, 0.70f), lib.robotAccent);
            Part(root.transform, "FrontBumper", PrimitiveType.Cube, new Vector3(0, 0.12f, 0.385f), new Vector3(0.6f, 0.08f, 0.05f), lib.floorMarkingYellow);
            Part(root.transform, "Lidar", PrimitiveType.Cylinder, new Vector3(0, 0.41f, 0.22f), new Vector3(0.15f, 0.03f, 0.15f), lib.robotDark);
            Part(root.transform, "LiftPlate", PrimitiveType.Cube, new Vector3(0, 0.4f, -0.02f), new Vector3(0.54f, 0.035f, 0.54f), lib.robotDark);
            Part(root.transform, "Mast", PrimitiveType.Cube, new Vector3(-0.27f, 0.62f, -0.27f), new Vector3(0.05f, 0.46f, 0.05f), lib.robotDark);
            var light = Part(root.transform, "StatusLight", PrimitiveType.Sphere, new Vector3(-0.27f, 0.88f, -0.27f), new Vector3(0.15f, 0.15f, 0.15f), lib.statusLight);
            var package = Part(root.transform, "CarriedPackage", PrimitiveType.Cube, new Vector3(0.03f, 0.6f, 0.02f), new Vector3(0.42f, 0.36f, 0.42f), lib.package);
            var tape = Part(package.transform, "Tape", PrimitiveType.Cube, Vector3.zero, Vector3.one, lib.packageTape);
            tape.transform.localPosition = new Vector3(0f, 0.5f, 0f);
            tape.transform.localScale = new Vector3(0.2f, 0.02f, 1.01f);
            package.SetActive(false);

            var batteryBar = new GameObject("BatteryBar");
            batteryBar.transform.SetParent(root.transform, false);
            batteryBar.transform.localPosition = new Vector3(0, 1.08f, 0);
            batteryBar.transform.localScale = new Vector3(0.62f, 0.07f, 0.08f);
            Part(batteryBar.transform, "BatteryBack", PrimitiveType.Cube, Vector3.zero, new Vector3(1.06f, 0.8f, 0.8f), lib.batteryBack);
            var fill = Part(batteryBar.transform, "BatteryFill", PrimitiveType.Cube, Vector3.zero, Vector3.one, lib.batteryFill);

            var ring = Part(root.transform, "SelectionRing", PrimitiveType.Cylinder, new Vector3(0, 0.012f, 0), new Vector3(1.08f, 0.006f, 1.08f), lib.selectionRing);
            ring.SetActive(false);

            var marker = Part(root.transform, "DestinationMarker", PrimitiveType.Cube, new Vector3(0, 0.05f, 0), new Vector3(0.34f, 0.025f, 0.34f), lib.selectionRing);
            marker.SetActive(false);

            var line = root.AddComponent<LineRenderer>();
            line.sharedMaterial = lib.pathLine;
            line.widthMultiplier = 0.09f;
            line.numCornerVertices = 2;
            line.numCapVertices = 2;
            line.useWorldSpace = true;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            // "View" alignment keeps the ribbon facing the angled camera so routes stay readable.
            line.alignment = LineAlignment.View;

            view.statusLight = light.GetComponent<Renderer>();
            view.accentStripe = accent.GetComponent<Renderer>();
            view.body = bodyPart.GetComponent<Renderer>();
            // Slightly larger than one cell's footprint would suggest, so robots read clearly from the overview camera.
            root.transform.localScale = Vector3.one * 1.22f;
            view.carriedPackage = package;
            view.batteryFill = fill.transform;
            view.batteryFillRenderer = fill.GetComponent<Renderer>();
            view.selectionRing = ring;
            view.pathLine = line;
            view.destinationMarker = marker.transform;

            var saved = PrefabUtility.SaveAsPrefabAsset(root, RobotPrefabPath);
            Object.DestroyImmediate(root);
            return saved.GetComponent<RobotView>();
        }

        private static GameObject Part(Transform parent, string name, PrimitiveType type, Vector3 localPosition, Vector3 localScale, Material material)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.DestroyImmediate(collider);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = material;
            return go;
        }

        // =====================================================================
        //  Scene
        // =====================================================================

        private static void BuildScene(MaterialLibrary lib, RobotView robotPrefab)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Lighting: one warm key light with soft shadows + a cool fill light, flat-ish ambient.
            var sun = new GameObject("Key Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(55f, -35f, 0f);
            sun.intensity = 1.05f;
            sun.color = new Color(1f, 0.97f, 0.92f);
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.55f;
            var fill = new GameObject("Fill Light").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.transform.rotation = Quaternion.Euler(35f, 150f, 0f);
            fill.intensity = 0.35f;
            fill.color = new Color(0.75f, 0.85f, 1f);
            fill.shadows = LightShadows.None;

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.60f, 0.70f);
            RenderSettings.ambientEquatorColor = new Color(0.40f, 0.42f, 0.47f);
            RenderSettings.ambientGroundColor = new Color(0.18f, 0.18f, 0.20f);
            RenderSettings.fog = false;

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.035f, 0.055f, 0.10f);
            cam.allowMSAA = true;
            camGo.AddComponent<AudioListener>();
            var rig = camGo.AddComponent<CameraRig>();

            var warehouseGo = new GameObject("Warehouse");
            var view = warehouseGo.AddComponent<WarehouseView>();
            view.materials = lib;
            view.robotPrefab = robotPrefab;

            var systems = new GameObject("Game Systems");
            var audio = systems.AddComponent<AudioManager>();
            var game = systems.AddComponent<GameManager>();
            game.warehouseView = view;
            game.cameraRig = rig;
            game.audioManager = audio;
            var dashboard = systems.AddComponent<DashboardUI>();
            dashboard.game = game;
            dashboard.cameraRig = rig;
            dashboard.warehouseView = view;
            var capture = systems.AddComponent<AutoCapture>();
            capture.game = game;
            capture.dashboard = dashboard;

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        private static void ConfigureProjectSettings()
        {
            PlayerSettings.companyName = "WarehouseIQ";
            PlayerSettings.productName = "WarehouseIQ";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, "com.warehouseiq.simulator");
            PlayerSettings.defaultScreenWidth = 1600;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            QualitySettings.shadowDistance = 90f;
            QualitySettings.antiAliasing = 4;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
