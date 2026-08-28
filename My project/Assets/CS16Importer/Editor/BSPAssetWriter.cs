// -----------------------------------------------------------------------------
//  CS16Importer - BSPAssetWriter.cs  (Editor only)
//  Persists a BspBuildResult as real project assets: textures, lightmap atlases,
//  materials, meshes, a prefab and a dedicated scene.
// -----------------------------------------------------------------------------
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CS16Importer.EditorTools
{
    public class BspImportResult
    {
        public string MapName;
        public GameObject Prefab;
        public string PrefabPath;
        public string ScenePath;
        public int MaterialCount;
        public int TextureCount;
        public int LightmapCount;
        public BspBuildResult Build;
        public BspLog Log;
    }

    public static class BSPAssetWriter
    {
        public const string RootFolder = "Assets/CS16Importer";
        public const string TexturesFolder = RootFolder + "/Textures";
        public const string LightmapsFolder = RootFolder + "/Lightmaps";
        public const string MaterialsFolder = RootFolder + "/Materials";
        public const string MeshesFolder = RootFolder + "/Meshes";
        public const string PrefabsFolder = RootFolder + "/Prefabs";
        public const string ScenesFolder = "Assets/Scenes/CS16";

        public const string OpaqueShaderName = "CS16Importer/BSPLightmapped";
        public const string TransparentShaderName = "CS16Importer/BSPLightmappedTransparent";

        // =====================================================================
        //  Entry point
        // =====================================================================
        public static BspImportResult Import(string bspPath, BspImportOptions options,
                                             bool createScene, BspLog log = null)
        {
            log = log ?? new BspLog();
            options = options ?? new BspImportOptions();

            var result = new BspImportResult { Log = log };

            try
            {
                log.Step("BSP okunuyor", 0.02f);
                var bsp = BSPParser.ParseFile(bspPath, log);
                result.MapName = bsp.MapName;

                // Always let the importer look next to the map and inside Assets/Maps.
                var dirs = new List<string>(options.WadSearchDirectories ?? new List<string>());
                string assetsMaps = Path.Combine(Application.dataPath, "Maps");
                if (Directory.Exists(assetsMaps)) dirs.Add(assetsMaps);
                string streaming = Path.Combine(Application.dataPath, "StreamingAssets");
                if (Directory.Exists(streaming)) dirs.Add(streaming);
                options = options.Clone();
                options.WadSearchDirectories = dirs;

                var build = BSPMeshBuilder.Build(bsp, options, log);
                result.Build = build;

                string safeMap = SafeName(bsp.MapName);

                EnsureFolder(RootFolder);
                EnsureFolder(TexturesFolder);
                EnsureFolder(LightmapsFolder);
                EnsureFolder(MaterialsFolder);
                EnsureFolder(MeshesFolder);
                EnsureFolder(PrefabsFolder);

                log.Step("Texture'lar yaziliyor", 0.82f);
                var albedo = WriteTextures(build, safeMap, log);
                result.TextureCount = albedo.Count;

                log.Step("Lightmap atlaslari yaziliyor", 0.86f);
                var lightmaps = WriteLightmaps(build, safeMap, log);
                result.LightmapCount = lightmaps.Length;

                log.Step("Material'lar olusturuluyor", 0.89f);
                var materials = CreateMaterials(build, safeMap, albedo, lightmaps, log);
                result.MaterialCount = materials.Count;

                log.Step("Mesh'ler kaydediliyor", 0.92f);
                SaveMeshes(build, safeMap, log);

                log.Step("Prefab olusturuluyor", 0.95f);
                EnsureSpawnPointTag();

                // The target scene has to be created BEFORE anything dirties the current
                // scene: Unity refuses an additive NewScene while an untitled scene is dirty.
                Scene previousActive = SceneManager.GetActiveScene();
                Scene targetScene = default;
                bool haveScene = false;

                if (createScene)
                {
                    try
                    {
                        targetScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                        SceneManager.SetActiveScene(targetScene);
                        haveScene = true;
                    }
                    catch (Exception e)
                    {
                        log.Warn("Sahne olusturulamadi (" + e.Message +
                                 "). Acik olan kaydedilmemis sahneyi kaydedip tekrar dene. Prefab yine de uretiliyor.");
                    }
                }

                var assembled = BSPSceneAssembler.Assemble(build, k =>
                    materials.TryGetValue(k, out var m) ? m : null, log);

                MarkStatic(assembled);

                string prefabPath = $"{PrefabsFolder}/{safeMap}.prefab";
                GameObject prefab;
                bool ok;
                if (haveScene)
                {
                    // Keeps the scene object as a live instance of the prefab we just wrote.
                    prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(
                        assembled.Root, prefabPath, InteractionMode.AutomatedAction, out ok);
                }
                else
                {
                    prefab = PrefabUtility.SaveAsPrefabAsset(assembled.Root, prefabPath, out ok);
                }

                if (!ok || prefab == null) log.Error("Prefab kaydedilemedi: " + prefabPath);
                else log.Info("Prefab: " + prefabPath);

                result.Prefab = prefab;
                result.PrefabPath = prefabPath;

                Material skybox = options.CreateSkybox ? BuildSkyboxMaterial(build, safeMap, log) : null;

                if (haveScene)
                {
                    log.Step("Sahne kaydediliyor", 0.98f);
                    result.ScenePath = FinalizeScene(targetScene, previousActive, assembled, build, safeMap, skybox, log);
                }
                else
                {
                    UnityEngine.Object.DestroyImmediate(assembled.Root);
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                log.Step("Tamamlandi", 1f);
                log.Info($"'{bsp.MapName}' import edildi.");
                build.Textures?.Dispose();
                return result;
            }
            catch (BspException e)
            {
                log.Error(e.Message);
                throw;
            }
            catch (Exception e)
            {
                log.Error(e.ToString());
                throw;
            }
        }

        // =====================================================================
        //  Textures
        // =====================================================================
        static Dictionary<int, Texture2D> WriteTextures(BspBuildResult build, string safeMap, BspLog log)
        {
            var map = new Dictionary<int, Texture2D>();
            var lib = build.Textures;
            if (lib == null) return map;

            // Only write textures that a visible face actually uses.
            var used = new HashSet<int>();
            foreach (var k in build.AllSubmeshKeys) used.Add(k.TextureIndex);

            string folder = TexturesFolder + "/" + safeMap;
            EnsureFolder(folder);

            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paths = new Dictionary<int, string>();

            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (int ti in used)
                {
                    var bt = lib.Get(ti);
                    if (bt == null || bt.Pixels == null) continue;

                    string baseName = BspTextureRules.SafeAssetName(bt.Name);
                    string name = baseName;
                    int suffix = 1;
                    while (!usedNames.Add(name)) name = baseName + "_" + (suffix++);

                    string path = $"{folder}/{name}.png";
                    WritePng(bt, path);
                    paths[ti] = path;
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            AssetDatabase.Refresh();

            foreach (var kv in paths)
            {
                var bt = lib.Get(kv.Key);
                ConfigureAlbedoImporter(kv.Value, bt);
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(kv.Value);
                if (tex != null) map[kv.Key] = tex;
                else log.Warn("Texture asset yuklenemedi: " + kv.Value);
            }

            log.Info($"{map.Count} texture PNG olarak yazildi -> {folder}");
            return map;
        }

        static void WritePng(BspTexture bt, string assetPath)
        {
            var tex = new Texture2D(bt.Width, bt.Height, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(bt.Pixels);
            tex.Apply(false, false);
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);

            string full = ToSystemPath(assetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllBytes(full, png);
        }

        static void ConfigureAlbedoImporter(string assetPath, BspTexture bt)
        {
            var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (imp == null) return;

            bool changed = false;

            if (imp.textureType != TextureImporterType.Default) { imp.textureType = TextureImporterType.Default; changed = true; }
            if (imp.filterMode != FilterMode.Bilinear) { imp.filterMode = FilterMode.Bilinear; changed = true; }
            if (imp.wrapMode != TextureWrapMode.Repeat) { imp.wrapMode = TextureWrapMode.Repeat; changed = true; }
            if (!imp.mipmapEnabled) { imp.mipmapEnabled = true; changed = true; }
            // GoldSrc textures are multiples of 16 but rarely power-of-two: never rescale them,
            // otherwise every UV in the map is wrong.
            if (imp.npotScale != TextureImporterNPOTScale.None) { imp.npotScale = TextureImporterNPOTScale.None; changed = true; }
            if (imp.maxTextureSize < 2048) { imp.maxTextureSize = 2048; changed = true; }
            if (imp.sRGBTexture != true) { imp.sRGBTexture = true; changed = true; }
            if (imp.alphaIsTransparency != bt.HasAlpha) { imp.alphaIsTransparency = bt.HasAlpha; changed = true; }
            if (imp.anisoLevel != 4) { imp.anisoLevel = 4; changed = true; }
            if (imp.crunchedCompression) { imp.crunchedCompression = false; changed = true; }
            var wanted = bt.HasAlpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            if (imp.alphaSource != wanted) { imp.alphaSource = wanted; changed = true; }

            if (changed)
            {
                imp.SaveAndReimport();
            }
        }

        // =====================================================================
        //  Lightmaps
        // =====================================================================
        static Texture2D[] WriteLightmaps(BspBuildResult build, string safeMap, BspLog log)
        {
            var lm = build.Lightmaps;
            if (lm == null || lm.AtlasCount == 0) return Array.Empty<Texture2D>();

            string folder = LightmapsFolder + "/" + safeMap;
            EnsureFolder(folder);

            var paths = new string[lm.AtlasCount];
            for (int i = 0; i < lm.AtlasCount; i++)
            {
                var tex = lm.CreateTexture(i, $"{safeMap}_lm{i}");
                byte[] png = tex.EncodeToPNG();
                UnityEngine.Object.DestroyImmediate(tex);

                paths[i] = $"{folder}/{safeMap}_lm{i}.png";
                string full = ToSystemPath(paths[i]);
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllBytes(full, png);
            }

            AssetDatabase.Refresh();

            var result = new Texture2D[lm.AtlasCount];
            for (int i = 0; i < paths.Length; i++)
            {
                ConfigureLightmapImporter(paths[i], lm.AtlasSize);
                result[i] = AssetDatabase.LoadAssetAtPath<Texture2D>(paths[i]);
            }

            log.Info($"{lm.AtlasCount} lightmap atlasi ({lm.AtlasSize}x{lm.AtlasSize}) yazildi -> {folder}");
            return result;
        }

        static void ConfigureLightmapImporter(string assetPath, int size)
        {
            var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (imp == null) return;

            imp.textureType = TextureImporterType.Default;
            imp.sRGBTexture = true;
            imp.filterMode = FilterMode.Bilinear;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = false;          // mips would bleed neighbouring patches together
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.alphaSource = TextureImporterAlphaSource.None;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.crunchedCompression = false;
            imp.anisoLevel = 1;
            imp.maxTextureSize = Mathf.Clamp(Mathf.NextPowerOfTwo(size), 32, 8192);
            imp.SaveAndReimport();
        }

        // =====================================================================
        //  Materials
        // =====================================================================
        static Dictionary<BspSubmeshKey, Material> CreateMaterials(
            BspBuildResult build, string safeMap,
            Dictionary<int, Texture2D> albedo, Texture2D[] lightmaps, BspLog log)
        {
            var result = new Dictionary<BspSubmeshKey, Material>();

            var opaque = Shader.Find(OpaqueShaderName);
            var transparent = Shader.Find(TransparentShaderName);
            if (opaque == null)
            {
                log.Error($"Shader '{OpaqueShaderName}' bulunamadi. Assets/CS16Importer/Shaders klasoru duruyor mu?");
                opaque = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Texture");
            }
            if (transparent == null) transparent = opaque;

            string folder = MaterialsFolder + "/" + safeMap;
            EnsureFolder(folder);

            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lib = build.Textures;
            bool multiAtlas = lightmaps.Length > 1;
            float lmScale = build.Options.LightmapShaderScale;

            foreach (var key in build.AllSubmeshKeys)
            {
                var bt = lib.Get(key.TextureIndex);
                string texName = bt != null ? BspTextureRules.SafeAssetName(bt.Name) : "tex" + key.TextureIndex;
                string baseName = multiAtlas ? $"{safeMap}_{texName}_lm{key.AtlasIndex}" : $"{safeMap}_{texName}";
                string name = baseName;
                int n = 1;
                while (!usedNames.Add(name)) name = baseName + "_" + (n++);

                var kind = bt != null ? bt.Kind : BspSurfaceKind.Normal;
                bool isWater = kind == BspSurfaceKind.Water;
                bool isMasked = kind == BspSurfaceKind.Masked || (bt != null && bt.HasAlpha);

                var shader = isWater ? transparent : opaque;
                string path = $"{folder}/{name}.mat";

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

                if (albedo.TryGetValue(key.TextureIndex, out var tex) && tex != null)
                    mat.SetTexture("_MainTex", tex);

                int atlas = Mathf.Clamp(key.AtlasIndex, 0, Mathf.Max(0, lightmaps.Length - 1));
                if (lightmaps.Length > 0 && lightmaps[atlas] != null)
                    mat.SetTexture("_Lightmap", lightmaps[atlas]);

                if (mat.HasProperty("_LightmapScale")) mat.SetFloat("_LightmapScale", lmScale);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);

                if (isWater)
                {
                    if (mat.HasProperty("_Alpha")) mat.SetFloat("_Alpha", 0.65f);
                    if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                }
                else if (isMasked)
                {
                    if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 1f);
                    if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", 0.5f);
                    mat.EnableKeyword("_ALPHATEST_ON");
                    if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                }
                else
                {
                    if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
                    mat.DisableKeyword("_ALPHATEST_ON");
                    if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Back);
                    mat.renderQueue = -1;
                }

                EditorUtility.SetDirty(mat);
                result[key] = mat;
            }

            log.Info($"{result.Count} material olusturuldu -> {folder}");
            return result;
        }

        // =====================================================================
        //  Meshes
        // =====================================================================
        static void SaveMeshes(BspBuildResult build, string safeMap, BspLog log)
        {
            string path = $"{MeshesFolder}/{safeMap}.asset";

            // Replace any previous container so re-imports do not accumulate garbage.
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path) != null)
                AssetDatabase.DeleteAsset(path);

            Mesh container = null;
            int saved = 0;

            foreach (var m in build.Models)
            {
                if (m == null) continue;
                foreach (var mesh in new[] { m.VisualMesh, m.CollisionMesh })
                {
                    if (mesh == null) continue;
                    if (container == null)
                    {
                        container = mesh;
                        AssetDatabase.CreateAsset(mesh, path);
                    }
                    else
                    {
                        AssetDatabase.AddObjectToAsset(mesh, path);
                    }
                    saved++;
                }
            }

            if (container != null)
            {
                AssetDatabase.SaveAssets();
                log.Info($"{saved} mesh kaydedildi -> {path}");
            }
            else
            {
                log.Warn("Kaydedilecek mesh bulunamadi.");
            }
        }

        // =====================================================================
        //  Scene
        // =====================================================================
        /// <summary>
        /// The map hierarchy has already been built inside <paramref name="scene"/> and turned
        /// into a prefab instance; this adds the camera + render settings and saves it.
        /// </summary>
        static string FinalizeScene(Scene scene, Scene previousActive, BspAssembledMap assembled,
                                    BspBuildResult build, string safeMap, Material skybox, BspLog log)
        {
            EnsureFolder("Assets/Scenes");
            EnsureFolder(ScenesFolder);
            string path = $"{ScenesFolder}/{safeMap}.unity";

            // Unity refuses to save over a scene that is already open (e.g. a previous
            // import of this same map is still loaded in the editor). Close it first.
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                var open = SceneManager.GetSceneAt(i);
                if (open == scene) continue;
                if (!string.Equals(open.path, path, StringComparison.OrdinalIgnoreCase)) continue;

                if (SceneManager.sceneCount <= 1)
                {
                    log.Warn($"'{path}' su anda editorde acik ve tek sahne oldugu icin kapatilamiyor; " +
                             "sahne guncellenmedi. Baska bir sahne acip tekrar import et.");
                    return path;
                }
                if (previousActive == open) previousActive = default;
                EditorSceneManager.CloseScene(open, true);
            }

            try
            {
                var instance = assembled.Root;
                instance.transform.position = Vector3.zero;

                // Camera placed on the first spawn point so opening the scene looks
                // like spawning into the map in CS 1.6.
                var camGo = new GameObject("Main Camera");
                SceneManager.MoveGameObjectToScene(camGo, scene);
                var cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
                // Clip planes follow the import scale. GoldSrc maps span up to ~8000 units
                // corner to corner, so a fixed far plane silently clips the far side of the
                // map once Scale leaves 0.0254 (at Scale=1 a 2000 far plane cuts a 6000-unit
                // map in thirds). Expressed in GoldSrc units and converted, they stay right
                // at every scale: 1 unit near / 10000 unit far, matching the CS:GO defaults.
                cam.nearClipPlane = 1f * build.Options.Scale;
                cam.farClipPlane = 10000f * build.Options.Scale;
                cam.clearFlags = skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.16f, 0.18f, 0.22f, 1f);
                TrySetTag(camGo, "MainCamera");

                var firstSpawn = FindFirstSpawn(instance);
                if (firstSpawn != null)
                {
                    camGo.transform.SetPositionAndRotation(
                        firstSpawn.position + Vector3.up * (56f * build.Options.Scale),
                        Quaternion.Euler(0f, firstSpawn.eulerAngles.y, 0f));
                }
                else if (build.WorldModel != null)
                {
                    camGo.transform.position = build.WorldModel.Bounds.center;
                }

                RenderSettings.skybox = skybox;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.28f, 0.29f, 0.32f, 1f);
                RenderSettings.fog = false;

                // Use the map's own light_environment as the scene sun when there is one.
                foreach (var l in instance.GetComponentsInChildren<Light>(true))
                {
                    if (l.type == LightType.Directional) { RenderSettings.sun = l; break; }
                }

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene, path);
                log.Info("Sahne: " + path);
            }
            finally
            {
                if (previousActive.IsValid() && previousActive.isLoaded)
                    SceneManager.SetActiveScene(previousActive);

                // Unity cannot close the last remaining scene - leave it open in that case.
                if (SceneManager.sceneCount > 1) EditorSceneManager.CloseScene(scene, true);
            }

            return path;
        }

        static Transform FindFirstSpawn(GameObject root)
        {
            var spawns = root.GetComponentsInChildren<BSPSpawnPoint>(true);
            if (spawns == null || spawns.Length == 0) return null;
            Array.Sort(spawns, (a, b) => a.Order.CompareTo(b.Order));
            foreach (var s in spawns)
                if (s.Team == BspTeam.CounterTerrorist) return s.transform;
            return spawns[0].transform;
        }

        // =====================================================================
        //  Skybox
        // =====================================================================
        static Material BuildSkyboxMaterial(BspBuildResult build, string safeMap, BspLog log)
        {
            string sky = build.SkyName;
            if (string.IsNullOrEmpty(sky))
            {
                log.Info("Harita bir 'skyname' tanimlamiyor.");
                return BuildFallbackSky(build, safeMap, log);
            }

            var shader = Shader.Find("Skybox/6 Sided");
            if (shader == null) { log.Warn("'Skybox/6 Sided' shader bulunamadi."); return null; }

            // GoldSrc face suffix -> Unity property (Unity labels Left as +X, Right as -X).
            var mapping = new (string suffix, string prop)[]
            {
                ("lf", "_FrontTex"),   // GoldSrc +Y  -> Unity +Z
                ("rt", "_BackTex"),    // GoldSrc -Y  -> Unity -Z
                ("ft", "_LeftTex"),    // GoldSrc +X  -> Unity +X
                ("bk", "_RightTex"),   // GoldSrc -X  -> Unity -X
                ("up", "_UpTex"),
                ("dn", "_DownTex")
            };

            var found = new Dictionary<string, Texture2D>();
            foreach (var (suffix, prop) in mapping)
            {
                var tex = FindSkyTexture(sky, suffix);
                if (tex != null) found[prop] = tex;
            }

            if (found.Count == 0)
            {
                log.Warn($"skyname '{sky}' icin gfx/env dosyalari bulunamadi.");
                return BuildFallbackSky(build, safeMap, log);
            }
            if (found.Count < 6)
                log.Warn($"skyname '{sky}': 6 yuzden {found.Count} tanesi bulundu.");

            EnsureFolder(MaterialsFolder);
            string folder = MaterialsFolder + "/" + safeMap;
            EnsureFolder(folder);
            string path = $"{folder}/{safeMap}_skybox.mat";

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = safeMap + "_skybox" };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            foreach (var kv in found)
            {
                ConfigureSkyImporter(AssetDatabase.GetAssetPath(kv.Value));
                mat.SetTexture(kv.Key, kv.Value);
            }
            EditorUtility.SetDirty(mat);

            log.Info($"Skybox material olusturuldu ({sky}) -> {path}");
            return mat;
        }

        /// <summary>
        /// Skybox for maps with no usable gfx/env set. Tinted from the map's own baked
        /// lightmap so the sky reads as part of that map instead of Unity's stock sky.
        /// The material is a normal asset, so it stays editable in the Inspector.
        /// </summary>
        static Material BuildFallbackSky(BspBuildResult build, string safeMap, BspLog log)
        {
            if (build.Options.SkyFallback == BspSkyFallback.None)
            {
                log.Warn("SkyFallback=None - sahne Unity varsayilan skybox'inda kalacak.");
                return null;
            }

            var shader = Shader.Find("CS16Importer/GradientSky");
            if (shader == null) { log.Warn("'CS16Importer/GradientSky' shader bulunamadi."); return null; }

            // The geometry is drawn as albedo * lightmap * _LightmapScale, so the raw atlas
            // average is about half as bright as what actually reaches the screen. Applying
            // the same multiplier keeps the sky in the same exposure as the world under it —
            // without it every map gets a dusk-looking sky regardless of its real lighting.
            Color horizon = SampleLightmapAverage(safeMap) * Mathf.Max(1f, build.Options.LightmapShaderScale);
            horizon.a = 1f;
            // Zenith reads as the horizon pushed darker and bluer; ground darker still.
            // Keeping both derived from one sample means a bright map gets a bright sky
            // and a neon/indoor map gets a dark one, with no per-map hand tuning.
            Color zenith = new Color(horizon.r * 0.35f, horizon.g * 0.42f, Mathf.Min(1f, horizon.b * 0.70f), 1f);
            Color ground = new Color(horizon.r * 0.18f, horizon.g * 0.18f, horizon.b * 0.20f, 1f);

            EnsureFolder(MaterialsFolder);
            string folder = MaterialsFolder + "/" + safeMap;
            EnsureFolder(folder);
            string path = $"{folder}/{safeMap}_skybox.mat";

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = safeMap + "_skybox" };
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.shader = shader;
            mat.SetColor("_HorizonColor", horizon);
            mat.SetColor("_ZenithColor", zenith);
            mat.SetColor("_GroundColor", ground);
            mat.SetFloat("_HorizonSharp", 2.5f);
            mat.SetFloat("_Exposure", 1f);
            EditorUtility.SetDirty(mat);

            log.Info($"Gradient skybox olusturuldu (horizon={horizon}) -> {path}");
            return mat;
        }

        /// <summary>Average colour of the map's baked lightmap atlas, or a neutral grey.</summary>
        static Color SampleLightmapAverage(string safeMap)
        {
            var fallback = new Color(0.38f, 0.42f, 0.50f, 1f);
            string folder = LightmapsFolder + "/" + safeMap;
            if (!AssetDatabase.IsValidFolder(folder)) return fallback;

            var guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder });
            if (guids.Length == 0) return fallback;

            var texPath = AssetDatabase.GUIDToAssetPath(guids[0]);
            var imp = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (imp == null) return fallback;

            // The atlas is written non-readable for runtime; flip it just long enough
            // to sample, then restore so the import leaves no side effect behind.
            bool wasReadable = imp.isReadable;
            if (!wasReadable) { imp.isReadable = true; imp.SaveAndReimport(); }
            try
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                if (tex == null) return fallback;

                var px = tex.GetPixels32();
                if (px.Length == 0) return fallback;

                // Stride-sample: a 4k atlas is 16M pixels and averaging all of them
                // buys no accuracy over a few thousand.
                long r = 0, g = 0, b = 0; int n = 0;
                int stride = Mathf.Max(1, px.Length / 4096);
                for (int i = 0; i < px.Length; i += stride) { r += px[i].r; g += px[i].g; b += px[i].b; n++; }
                if (n == 0) return fallback;

                var avg = new Color(r / (255f * n), g / (255f * n), b / (255f * n), 1f);
                // Very dark maps would produce a black sky that reads as a rendering bug;
                // lift the sample to a visible floor while keeping its hue.
                float lum = avg.r * 0.299f + avg.g * 0.587f + avg.b * 0.114f;
                if (lum < 0.12f) avg = lum > 0.001f ? avg * (0.12f / lum) : fallback;
                return avg;
            }
            finally
            {
                if (!wasReadable) { imp.isReadable = false; imp.SaveAndReimport(); }
            }
        }

        static Texture2D FindSkyTexture(string skyName, string suffix)
        {
            string wanted = (skyName + suffix).ToLowerInvariant();
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D " + skyName))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                string file = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                if (file == wanted) return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            }
            return null;
        }

        static void ConfigureSkyImporter(string assetPath)
        {
            var imp = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (imp == null) return;
            if (imp.wrapMode == TextureWrapMode.Clamp && imp.mipmapEnabled == false) return;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.mipmapEnabled = false;
            imp.maxTextureSize = Mathf.Max(imp.maxTextureSize, 1024);
            imp.SaveAndReimport();
        }

        // =====================================================================
        //  Utilities
        // =====================================================================
        static void MarkStatic(BspAssembledMap map)
        {
            const StaticEditorFlags flags =
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                StaticEditorFlags.OccludeeStatic | StaticEditorFlags.ReflectionProbeStatic;

            if (map.WorldGeometry != null) GameObjectUtility.SetStaticEditorFlags(map.WorldGeometry, flags);
            foreach (var go in map.BrushEntities)
                if (go != null) GameObjectUtility.SetStaticEditorFlags(go, flags);
        }

        public static void EnsureFolder(string assetFolder)
        {
            if (string.IsNullOrEmpty(assetFolder) || AssetDatabase.IsValidFolder(assetFolder)) return;

            string parent = Path.GetDirectoryName(assetFolder).Replace('\\', '/');
            string leaf = Path.GetFileName(assetFolder);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent) && parent != "Assets")
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        public static string ToSystemPath(string assetPath)
        {
            return Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", assetPath)
                       .Replace('/', Path.DirectorySeparatorChar);
        }

        public static string SafeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "map";
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (char c in s) sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            return sb.ToString();
        }

        static void TrySetTag(GameObject go, string tag)
        {
            try { go.tag = tag; } catch (UnityException) { }
        }

        /// <summary>Adds the "SpawnPoint" tag to the project if it does not exist yet.</summary>
        public static void EnsureSpawnPointTag()
        {
            const string tag = BSPSceneAssembler.SpawnPointTag;
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return;

            var so = new SerializedObject(assets[0]);
            var tags = so.FindProperty("tags");
            if (tags == null) return;

            for (int i = 0; i < tags.arraySize; i++)
                if (tags.GetArrayElementAtIndex(i).stringValue == tag) return;

            tags.InsertArrayElementAtIndex(tags.arraySize);
            tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }
    }
}
