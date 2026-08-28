using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using CS16Importer;
using BhopGame.Weapons;

namespace BhopGame.EditorTools
{
    /// <summary>
    /// dust2'nin CT tarafina ates edilebilir antrenman kuklalari koyar.
    ///
    /// Kuklalar oyuncuyla ayni olculerde (32 x 72 hull) ve ayni hitbox mantigina
    /// sahip: gövde 25, kafa 75 hasar alir. Boylece nisan alistirirken gercek
    /// oyuncuya vurmakla ayni sey hissedilir.
    ///
    /// Menu: Tools → Bhop → Dust2'ye Kukla Koy
    /// </summary>
    public static class DummySetup
    {
        const string ScenePath = "Assets/Scenes/CS16/css_dust2se_go.unity";
        const string HolderName = "TrainingDummies";
        const int PlayerLayer = 3;

        [MenuItem("Tools/Bhop/Dust2'ye Kukla Koy", priority = 52)]
        public static void RunMenu()
        {
            Debug.Log(Run());
        }

        public static string Run()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== ANTRENMAN KUKLALARI ===");

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // Eskileri temizle — arac iki kez calistirilinca kukla birikmesin.
            var old = GameObject.Find(HolderName);
            if (old != null) Object.DestroyImmediate(old);

            var holder = new GameObject(HolderName);

            // CT spawn'larini bul; kuklalari oraya, birbirinden ayrik dizeriz.
            var spawns = new List<BSPSpawnPoint>();
            foreach (var s in Object.FindObjectsByType<BSPSpawnPoint>(FindObjectsInactive.Include,
                                                                     FindObjectsSortMode.None))
                if (s != null && s.Team == BspTeam.CounterTerrorist) spawns.Add(s);

            sb.AppendLine("CT spawn sayisi: " + spawns.Count);
            if (spawns.Count == 0)
            {
                sb.AppendLine("CT spawn'i yok — kukla konulamadi.");
                return sb.ToString();
            }

            // Kuklalari CT SPAWN NOKTALARININ UZERINE koyuyoruz. Hesaplanmis bir
            // hatta dizmek denendi ama noktalarin bir kismi duvarin icine dusuyordu;
            // spawn noktalari ise tanimi geregi zeminde ve bosta.
            int wanted = Mathf.Min(6, spawns.Count);
            int made = 0;
            var placed = new List<string>();

            // Spawn'lari birbirinden uzak olacak sekilde secelim ki kuklalar ic ice girmesin.
            var chosen = new List<BSPSpawnPoint>();
            foreach (var s in spawns)
            {
                bool tooClose = false;
                foreach (var c in chosen)
                    if (Vector3.Distance(c.transform.position, s.transform.position) < 70f) { tooClose = true; break; }

                if (!tooClose) chosen.Add(s);
                if (chosen.Count >= wanted) break;
            }

            for (int i = 0; i < chosen.Count; i++)
            {
                Vector3 feet;
                if (!DropToGround(chosen[i].transform.position + Vector3.up * 8f, out feet))
                    feet = chosen[i].transform.position;

                BuildDummy(holder.transform, "Dummy" + (i + 1), feet,
                           Quaternion.Euler(0f, chosen[i].transform.eulerAngles.y + 180f, 0f));
                made++;
                placed.Add(feet.ToString("F0"));
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);

            sb.AppendLine("kurulan kukla: " + made);
            sb.AppendLine("konumlar: " + string.Join("  ", placed.ToArray()));
            sb.AppendLine("her kukla: can=100, govde 25 / kafa 75 hasar, olunce 3 sn sonra kalkar");
            return sb.ToString();
        }

        /// <summary>Havadaki bir noktadan asagi isin gonderip zemini bulur.</summary>
        static bool DropToGround(Vector3 from, out Vector3 feet)
        {
            feet = from;
            RaycastHit hit;
            if (!Physics.Raycast(from + Vector3.up * 400f, Vector3.down, out hit, 2000f,
                                 ~(1 << PlayerLayer), QueryTriggerInteraction.Ignore))
                return false;

            feet = hit.point + Vector3.up * 0.5f;
            return true;
        }

        /// <summary>
        /// Oyuncuyla ayni olculerde bir kukla: 32 x 72 govde, ustte kafa.
        /// Hitbox'lar oyuncununkiyle BIREBIR ayni (kafa y=63, govde y=27).
        /// </summary>
        static GameObject BuildDummy(Transform parent, string name, Vector3 feet, Quaternion rotation)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(feet, rotation);

            var dummy = root.AddComponent<TargetDummy>();

            // Gorunen govde (collider'siz — carpisma hitbox'larda).
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Visual";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 27f, 0f);
            body.transform.localScale = new Vector3(32f, 54f, 20f);
            Object.DestroyImmediate(body.GetComponent<Collider>());

            var head = GameObject.CreatePrimitive(PrimitiveType.Cube);
            head.name = "HeadVisual";
            head.transform.SetParent(root.transform, false);
            head.transform.localPosition = new Vector3(0f, 63f, 0f);
            head.transform.localScale = new Vector3(20f, 18f, 20f);
            Object.DestroyImmediate(head.GetComponent<Collider>());

            // Hitbox'lar — oyuncununkiyle ayni olculer.
            MakeHitbox(root.transform, "HeadHitbox", PlayerHitbox.Zone.Head, dummy,
                       new Vector3(0f, 63f, 0f), new Vector3(22f, 18f, 22f));
            MakeHitbox(root.transform, "BodyHitbox", PlayerHitbox.Zone.Body, dummy,
                       new Vector3(0f, 27f, 0f), new Vector3(32f, 54f, 32f));

            return root;
        }

        static void MakeHitbox(Transform parent, string name, PlayerHitbox.Zone zone,
                               TargetDummy dummy, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.layer = PlayerLayer;        // movement bu katmani yok sayar

            var box = go.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;

            var hb = go.AddComponent<PlayerHitbox>();
            hb.Region = zone;
            hb.Dummy = dummy;
        }
    }
}
