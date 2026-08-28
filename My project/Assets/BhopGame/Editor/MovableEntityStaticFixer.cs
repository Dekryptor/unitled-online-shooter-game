using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// **Hareket eden harita entity'lerini static batching'den cikarir.**
    ///
    /// Importer her brush entity'sini worldspawn ile ayni sekilde isaretliyor:
    /// <c>BatchingStatic | OccluderStatic | OccludeeStatic | ReflectionProbeStatic</c>.
    /// Duran geometri icin dogru; hareket eden bir kapi icin YIKICI.
    ///
    /// Static batching, sahne yuklenirken mesh'i devasa bir birlesik mesh'e gomup
    /// **dunya uzayina sabitler**. Sonra <c>transform.position</c>'i degistirmek
    /// cizilen goruntuye hicbir sey yapmaz — ama <c>Collider</c> transformu takip
    /// etmeye devam eder.
    ///
    /// Kullanicinin gordugu tam olarak buydu: "E'ye basiyorum, kapinin sadece
    /// collider'i aciliyor, texture ayni kalıyor, kapinin icinden geciyorum."
    /// Hicbir hata yok, hicbir log yok.
    ///
    /// Bayrak calisma zamaninda degistirilemez (batch sahne yuklenirken kuruluyor),
    /// bu yuzden duzeltme **sahneye yazilmali** — bu araç onu yapiyor.
    ///
    /// Yalnizca TRANSFORMU DEGISEN siniflar listede. Kirilabilir (func_breakable)
    /// yerinde yok oluyor, static kalmasi sorun degil.
    /// </summary>
    public static class MovableEntityStaticFixer
    {
        /// <summary>Transformu oyun sirasinda degisen entity siniflari.</summary>
        static readonly HashSet<string> Movable = new HashSet<string>
        {
            "func_door",
            "func_door_rotating",
            "func_button",
            "func_rot_button",
            "func_train",
            "func_plat",
            "func_rotating",
        };

        /// <summary>Hareketli bir nesnenin tasimamasi gereken bayraklar.</summary>
        const StaticEditorFlags Forbidden =
            StaticEditorFlags.BatchingStatic |
            StaticEditorFlags.OccluderStatic |
            StaticEditorFlags.ContributeGI;

        [MenuItem("Tools/Bhop/Haritalar/Hareketli Entity'leri Static'ten Cikar")]
        public static void FixAll()
        {
            string[] guids = AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" });
            var report = new StringBuilder();
            int scenesTouched = 0, totalFixed = 0, totalSeen = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);

                int seen, fixedCount;
                FixOpenScene(out seen, out fixedCount);
                totalSeen += seen;
                totalFixed += fixedCount;

                if (fixedCount > 0)
                {
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                    scenesTouched++;
                }

                if (seen > 0)
                    report.AppendLine(string.Format("  {0,-28} hareketli={1,4}  duzeltilen={2,4}",
                                                    scene.name, seen, fixedCount));
            }

            Debug.Log(string.Format(
                "[StaticFixer] {0} sahne kaydedildi. Toplam hareketli entity={1}, static'ten cikarilan={2}\n{3}",
                scenesTouched, totalSeen, totalFixed, report));
        }

        /// <summary>
        /// ACIK sahnedeki hareketli entity'lerin bayraklarini duzeltir.
        /// Importer bunu her harita kurulumundan sonra cagirir; boylece
        /// yeni import edilen bir harita ayni hataya bir daha dusmez.
        /// </summary>
        public static void FixOpenScene(out int seen, out int fixedCount)
        {
            seen = 0;
            fixedCount = 0;

            var infos = Object.FindObjectsByType<CS16Importer.BSPEntityInfo>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (var info in infos)
            {
                if (info == null || string.IsNullOrEmpty(info.ClassName)) continue;
                if (!Movable.Contains(info.ClassName.ToLowerInvariant())) continue;

                seen++;

                var go = info.gameObject;
                var flags = GameObjectUtility.GetStaticEditorFlags(go);
                if ((flags & Forbidden) == 0) continue;

                GameObjectUtility.SetStaticEditorFlags(go, flags & ~Forbidden);
                fixedCount++;
            }
        }
    }
}
