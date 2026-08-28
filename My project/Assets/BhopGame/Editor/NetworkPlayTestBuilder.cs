using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine.SceneManagement;
using Mirror;
using CS16Importer;
using BhopGame.Net;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Faz 3'un bitis kriteri iki AYRI surec ister ("2 instance birbirini goruyor").
    /// Editor play mode tek surectir ve pencere odakta degilken donar — bu yuzden
    /// dogrulama, kucuk bir test sahnesinin standalone build'i alinip host ve client
    /// olarak IKI KEZ calistirilmasiyla yapiliyor. Iki surec de gordugunu dosyaya yazar.
    /// </summary>
    public static class NetworkPlayTestBuilder
    {
        public const string ScenePath = "Assets/Scenes/NetTest.unity";

        [MenuItem("Tools/Bhop/Build Network Test Scene", priority = 41)]
        public static void BuildSceneMenu()
        {
            BuildScene();
            Debug.Log("[nettest] test sahnesi yazildi: " + ScenePath);
        }

        /// <summary>
        /// Duz zeminli, tek spawn noktali kucuk bir sahne. Amaci harita degil ag:
        /// buyuk BSP haritalarini build etmek dakikalar surer, oysa test edilen sey
        /// replikasyon.
        /// </summary>
        public static void BuildScene()
        {
            if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var light = new GameObject("Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(6000f, 40f, 6000f);
            ground.transform.position = new Vector3(0f, -20f, 0f);

            var spawn = new GameObject("info_player_start");
            spawn.transform.position = new Vector3(0f, 8f, 0f);
            var sp = spawn.AddComponent<BSPSpawnPoint>();
            sp.SourceClassName = "info_player_start";

            var mgrPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NetworkSetupAudit.NetworkManagerPath);
            if (mgrPrefab == null) { Debug.LogError("[nettest] NetworkManager prefab yok"); return; }
            var mgr = (GameObject)PrefabUtility.InstantiatePrefab(mgrPrefab);
            mgr.name = "BhopNetworkManager";

            var harness = new GameObject("NetTestHarness");
            harness.AddComponent<NetTestHarness>();

            EditorSceneManager.SaveScene(scene, ScenePath);
        }

        // ------------------------------------------------------------------ build

        [MenuItem("Tools/Bhop/Build Network Test Player", priority = 42)]
        public static void BuildPlayerMenu()
        {
            string exe;
            Debug.Log(BuildStandalone(out exe) ? "[nettest] build tamam: " + exe : "[nettest] BUILD BASARISIZ");
        }

        /// <summary>
        /// Test sahnesini tek sahnelik bir standalone player'a build eder.
        /// Build Settings'teki sahne listesine kalici olarak dokunmaz.
        /// </summary>
        public static bool BuildStandalone(out string exePath)
        {
            exePath = null;
            if (!File.Exists(ScenePath)) BuildScene();

            string dir = Path.Combine(Path.GetTempPath(), "bhop-nettest");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            exePath = Path.Combine(dir, "BhopNetTest.exe");

            var options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.Development | BuildOptions.StrictMode
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            bool ok = report.summary.result == BuildResult.Succeeded;
            Debug.Log("[nettest] build sonucu=" + report.summary.result +
                      " sure=" + report.summary.totalTime.TotalSeconds.ToString("F0") + "sn" +
                      " boyut=" + (report.summary.totalSize / (1024 * 1024)) + "MB");
            return ok;
        }
    }
}
