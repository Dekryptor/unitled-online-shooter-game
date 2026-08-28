using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using BhopGame.Movement;
using BhopGame.Player;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// MovementTest sahnesini ve bagimliliklarini (bhop preset'i, Player prefab'i)
    /// programatik olarak uretir. Tum geometri sabitleri burada — testler bunlara guveniyor.
    /// </summary>
    public static class MovementTestSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/MovementTest.unity";
        public const string PlayerPrefabPath = "Assets/BhopGame/Prefabs/Player/Player.prefab";
        public const string BhopPresetPath = "Assets/BhopGame/Settings/Movement/bhop.asset";

        public const int PlayerLayer = 3;

        // --- test geometrisi (unit) ---
        public static readonly Vector3 GroundCenter = new Vector3(0f, -10f, 0f);
        public static readonly Vector3 GroundSize = new Vector3(20000f, 20f, 20000f);

        public const float Step18X = 6000f;
        public const float Step19X = 6600f;

        /// <summary>Basamagin on yuzu. Oyuncu -Z'den gelip buraya carpar.</summary>
        public const float StepFaceZ = 100f;

        /// <summary>Platform derinligi — oyuncunun cikip karsi kenardan dusmemesi icin genis.</summary>
        public const float StepDepth = 2000f;
        public const float StepWidth = 400f;

        public const float StepCenterZ = StepFaceZ + StepDepth * 0.5f;

        public const float RampX = 8000f;
        public const float RampCenterY = 700f;
        public const float RampAngleDeg = 50f;          // normal.y = cos(50) = 0.643 < 0.7 => surf
        public static readonly Vector3 RampSize = new Vector3(1400f, 60f, 1200f);

        // --- surf rampa DIZISI ---
        // Tek bir 50 derecelik rampa "surf calisiyor mu" sorusunu cevaplamiyor: kritik
        // esik GroundNormalThreshold (0.7 = 45.57 derece) ve gercek surf haritalari bu
        // esigin IKI YANINDA da rampa iceriyor. Esigi gecen bir rampa "yurunebilir zemin"
        // sayilip friction yiyor ve oyuncu duruyor — kullanicinin "yukari bakinca karakter
        // direkt duruyor" sikayeti tam olarak bu. O yuzden esigin etrafini tariyoruz.
        public static readonly float[] RampAngles = { 40f, 44f, 45f, 46f, 50f, 55f, 60f, 65f };

        /// <summary>Rampalarin X ekseninde birbirinden uzakligi — birbirine karismasinlar.</summary>
        public const float RampSpacing = 4000f;

        /// <summary>Dizideki i. rampanin merkezi.</summary>
        public static Vector3 RampCenterFor(int i)
        {
            return new Vector3(RampX + RampSpacing * (i + 1), RampCenterY, 0f);
        }

        public static Quaternion RampRotationFor(int i)
        {
            return Quaternion.Euler(0f, 0f, -RampAngles[i]);
        }

        public static Vector3 RampNormalFor(int i) { return RampRotationFor(i) * Vector3.up; }

        /// <summary>i. rampanin ust bolgesinde, yuzeyin 3 unit uzerinde spawn.</summary>
        public static Vector3 RampSpawnFor(int i)
        {
            Quaternion rot = RampRotationFor(i);
            Vector3 normal = rot * Vector3.up;
            Vector3 surface = RampCenterFor(i) + normal * (RampSize.y * 0.5f);
            Vector3 upSlope = -(rot * Vector3.right);
            return surface + upSlope * 300f + normal * 3f;
        }

        public static Vector3 FlatSpawn { get { return new Vector3(0f, 2f, 0f); } }
        public static Vector3 Step18Spawn { get { return new Vector3(Step18X, 2f, StepFaceZ - 300f); } }
        public static Vector3 Step19Spawn { get { return new Vector3(Step19X, 2f, StepFaceZ - 300f); } }
        public static Vector3 HighSpawn { get { return new Vector3(0f, 1000f, 0f); } }

        public static Quaternion RampRotation
        {
            get { return Quaternion.Euler(0f, 0f, -RampAngleDeg); }
        }

        /// <summary>Rampanin ust yuzeyinin normali.</summary>
        public static Vector3 RampNormal { get { return RampRotation * Vector3.up; } }

        /// <summary>Rampanin ust bolgesinde, yuzeyin 3 unit uzerinde bir spawn noktasi.</summary>
        public static Vector3 SurfSpawn
        {
            get
            {
                Vector3 center = new Vector3(RampX, RampCenterY, 0f);
                Vector3 surface = center + RampNormal * (RampSize.y * 0.5f);
                Vector3 upSlope = -(RampRotation * Vector3.right);      // yokus yukari yon
                return surface + upSlope * 300f + RampNormal * 3f;
            }
        }

        [MenuItem("Tools/Bhop/Rebuild Movement Test Scene", priority = 20)]
        public static void BuildMenu()
        {
            string report = BuildAll();
            Debug.Log(report);
        }

        /// <summary>Preset + prefab + sahneyi (yoksa) uretir, olusan sayilari raporlar.</summary>
        public static string BuildAll()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== MovementTest kurulumu ===");
            sb.AppendLine(EnsurePreset());
            sb.AppendLine(EnsurePlayerPrefab());
            sb.AppendLine(BuildScene());
            return sb.ToString();
        }

        public static string EnsurePreset()
        {
            var existing = AssetDatabase.LoadAssetAtPath<SourceMovementConfig>(BhopPresetPath);
            if (existing != null) return "preset: zaten var → " + BhopPresetPath;

            EnsureFolder("Assets/BhopGame/Settings/Movement");
            var cfg = ScriptableObject.CreateInstance<SourceMovementConfig>();
            cfg.DisplayName = "bhop";
            AssetDatabase.CreateAsset(cfg, BhopPresetPath);
            AssetDatabase.SaveAssets();
            return "preset: olusturuldu → " + BhopPresetPath;
        }

        public static string EnsurePlayerPrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            if (existing != null) return "prefab: zaten var → " + PlayerPrefabPath;

            EnsureFolder("Assets/BhopGame/Prefabs/Player");

            var cfg = AssetDatabase.LoadAssetAtPath<SourceMovementConfig>(BhopPresetPath);

            var root = new GameObject("Player");
            root.layer = PlayerLayer;

            var box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(32f, 72f, 32f);
            box.center = new Vector3(0f, 36f, 0f);

            var hull = root.AddComponent<PlayerHull>();
            hull.WorldMask = ~(1 << PlayerLayer);

            var move = root.AddComponent<SourcePlayerMovement>();
            move.Config = cfg;
            move.Hull = hull;

            var reader = root.AddComponent<PlayerInputReader>();
            var controller = root.AddComponent<PlayerController>();
            controller.Movement = move;
            controller.InputReader = reader;

            // Gorsel placeholder: hull ile ayni olcude kapsul degil, kutu.
            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Visual";
            visual.layer = PlayerLayer;
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = new Vector3(0f, 36f, 0f);
            visual.transform.localScale = new Vector3(32f, 72f, 32f);
            Object.DestroyImmediate(visual.GetComponent<BoxCollider>());

            var camGo = new GameObject("Camera");
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 64f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 10000f;
            camGo.AddComponent<AudioListener>();
            var pc = camGo.AddComponent<PlayerCamera>();
            pc.Movement = move;
            pc.HullRoot = root.transform;
            controller.View = pc;

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            return "prefab: olusturuldu → " + PlayerPrefabPath;
        }

        public static string BuildScene()
        {
            EnsureFolder("Assets/Scenes");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var world = new GameObject("TestWorld");

            MakeBox("Ground", GroundCenter, Quaternion.identity, GroundSize, world.transform);
            MakeBox("Step18", new Vector3(Step18X, 9f, StepCenterZ), Quaternion.identity,
                    new Vector3(StepWidth, 18f, StepDepth), world.transform);
            MakeBox("Step19", new Vector3(Step19X, 9.5f, StepCenterZ), Quaternion.identity,
                    new Vector3(StepWidth, 19f, StepDepth), world.transform);
            MakeBox("SurfRamp50", new Vector3(RampX, RampCenterY, 0f), RampRotation,
                    RampSize, world.transform);

            // Esik taramasi icin rampa dizisi. Genis ve uzun tutuldu ki 10 saniyelik
            // kaymada oyuncu rampanin kenarindan dusmesin — dusen bir test "surf
            // calismiyor" gibi gorunurdu.
            for (int i = 0; i < RampAngles.Length; i++)
            {
                MakeBox("SurfRamp_" + RampAngles[i].ToString("F0"), RampCenterFor(i),
                        RampRotationFor(i), new Vector3(3000f, 60f, 3000f), world.transform);
            }

            var spawns = new GameObject("Spawns");
            MakeMarker("Spawn_Flat", FlatSpawn, spawns.transform);
            MakeMarker("Spawn_Step18", Step18Spawn, spawns.transform);
            MakeMarker("Spawn_Step19", Step19Spawn, spawns.transform);
            MakeMarker("Spawn_Surf", SurfSpawn, spawns.transform);
            MakeMarker("Spawn_High", HighSpawn, spawns.transform);
            for (int i = 0; i < RampAngles.Length; i++)
                MakeMarker("Spawn_Ramp_" + RampAngles[i].ToString("F0"), RampSpawnFor(i), spawns.transform);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            int playerCount = 0;
            if (prefab != null)
            {
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                inst.transform.position = FlatSpawn;
                var ctrl = inst.GetComponent<PlayerController>();
                var marker = GameObject.Find("Spawn_Flat");
                if (ctrl != null && marker != null) ctrl.SpawnPoint = marker.transform;
                playerCount = 1;
            }

            EditorSceneManager.SaveScene(scene, ScenePath);

            int colliders = Object.FindObjectsByType<Collider>(FindObjectsInactive.Include).Length;
            return string.Format("sahne: {0} — collider={1}, spawn marker={2}, player={3}",
                                 ScenePath, colliders, 5 + RampAngles.Length, playerCount);
        }

        static GameObject MakeBox(string name, Vector3 pos, Quaternion rot, Vector3 size, Transform parent)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = rot;
            go.transform.localScale = size;
            go.isStatic = true;
            return go;
        }

        static GameObject MakeMarker(string name, Vector3 pos, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            return go;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string[] parts = path.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }
    }
}
