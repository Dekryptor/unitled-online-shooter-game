using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using BhopGame.Maps;
using BhopGame.Player;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// Her haritanin spawn noktasindan, oyuncunun goz hizasindan ve entity yaw'i ile
    /// bir PNG uretir. Play mode gerektirmez — kamera elle konumlandigi icin
    /// "kamera o karede henuz guncellenmemis" belirsizligi yok.
    /// </summary>
    public static class SpawnPreviewCapture
    {
        const string RotationPath = "Assets/BhopGame/Settings/Maps/MapRotation.asset";

        public static string Capture(int index, string outputDir, int width = 960, int height = 540)
        {
            var rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            if (rotation == null) return "MapRotation yok";
            var first = rotation.Get(index);
            if (first == null) return "harita yok: " + index;
            string scenePath = first.ScenePath;

            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();

            // OpenScene asset'leri bosaltir — yeniden yukle.
            rotation = AssetDatabase.LoadAssetAtPath<MapRotation>(RotationPath);
            var map = rotation.Get(index);

            Vector3 feet;
            float yaw;
            if (!PlayerSpawnService.Resolve(map, scene, out feet, out yaw))
                return "[" + index + "] spawn cozulemedi";

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MovementTestSceneBuilder.PlayerPrefabPath);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var hull = inst.GetComponent<Movement.PlayerHull>();
            var cfg = map.MovementPreset;
            Physics.SyncTransforms();

            feet = PlayerSpawnService.SnapToGround(hull, feet, cfg.StandingHalfExtents,
                                                   map.SnapToGroundDistance, cfg.GroundNormalThreshold);
            inst.transform.position = feet;

            // Oyuncunun kendi kutusu goruntuyu kapatmasin.
            var visual = inst.transform.Find("Visual");
            if (visual != null) visual.gameObject.SetActive(false);

            var camGo = new GameObject("__spawnPreview");
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 10000f;
            cam.fieldOfView = Camera.HorizontalToVerticalFieldOfView(90f, (float)width / height);
            camGo.transform.position = feet + Vector3.up * cfg.EyeHeight;
            camGo.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            System.IO.Directory.CreateDirectory(outputDir);
            string path = System.IO.Path.Combine(outputDir, "spawn_" + index + "_" + map.SceneName + ".png");

            var rt = new RenderTexture(width, height, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;

            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(camGo);
            Object.DestroyImmediate(inst);

            return string.Format("[{0}] {1}: goz={2} yaw={3:F0} → {4}",
                   index, map.Label, (feet + Vector3.up * cfg.EyeHeight).ToString("F0"), yaw,
                   System.IO.Path.GetFileName(path));
        }
    }
}
