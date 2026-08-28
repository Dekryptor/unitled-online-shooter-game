using UnityEngine;
using UnityEngine.SceneManagement;
using CS16Importer;
using BhopGame.Maps;

namespace BhopGame.Player
{
    /// <summary>
    /// Bir haritanin spawn noktasini cozer ve oyuncuyu oraya yerlestirir.
    /// Faz 3'te sunucu tarafinda da bu cozumleyici kullanilacak — bu yuzden
    /// spawn cozumu (<see cref="Resolve"/>) instantiate'ten ayri tutuldu.
    /// </summary>
    public static class PlayerSpawnService
    {
        /// <summary>
        /// Harita tanimindan oyuncunun AYAK konumunu ve yaw acisini cozer.
        /// GoldSrc'de info_player_start hull'un merkezindedir (zeminden ~36 unit yukarida);
        /// entity konumunu ayak konumu saymak oyuncuyu guvenli tarafa, biraz yukari birakir.
        /// </summary>
        public static bool Resolve(MapDefinition map, Scene scene, out Vector3 feet, out float yaw)
        {
            feet = Vector3.zero;
            yaw = 0f;
            if (map == null) return false;

            if (map.SpawnMode == SpawnSelection.ExplicitPosition)
            {
                feet = map.ExplicitPosition + Vector3.up * map.SpawnHeightOffset;
                yaw = map.ExplicitYaw;
                return true;
            }

            BSPSpawnPoint[] spawns = FindSpawns(scene);
            if (spawns == null || spawns.Length == 0) return false;

            int index;
            if (map.SpawnMode == SpawnSelection.ByIndex)
            {
                index = Mathf.Clamp(map.SpawnIndex, 0, spawns.Length - 1);
            }
            else
            {
                // GoldSrc'de info_player_start CT spawn'idir ve bhop haritalarinda
                // parkurun baslangicidir; info_player_deathmatch'e tercih edilir.
                index = 0;
                for (int i = 0; i < spawns.Length; i++)
                {
                    if (string.Equals(spawns[i].SourceClassName, "info_player_start",
                                      System.StringComparison.OrdinalIgnoreCase))
                    {
                        index = i;
                        break;
                    }
                }
            }

            var sp = spawns[index];
            feet = sp.transform.position + Vector3.up * map.SpawnHeightOffset;
            yaw = sp.transform.eulerAngles.y;
            return true;
        }

        /// <summary>
        /// Bir oyuncu slotu icin spawn cozer. Haritada hem T hem CT spawn'i varsa
        /// oyuncular sirayla farkli baselere dagitilir (1. oyuncu T, 2. CT, 3. T ...)
        /// ve ayni takimdaki oyuncular da farkli noktalara oturtulur.
        ///
        /// Bhop haritalarinda tek takim (info_player_start) bulundugu icin bu yol
        /// kendiliginden devre disi kalir: herkes parkurun basinda baslar.
        ///
        /// <b>Mode = Deathmatch</b> ise takim yolu HIC calismaz; bkz.
        /// <see cref="ResolveFreeForAll"/>.
        /// </summary>
        public static bool ResolveForSlot(MapDefinition map, Scene scene, int slot,
                                          out Vector3 feet, out float yaw, out BspTeam team)
        {
            return ResolveForSlot(map, scene, slot, OccupiedPositions(), out feet, out yaw, out team);
        }

        /// <summary>
        /// Yukaridakinin ayni isi, ama "sahnede su an kimler var" listesi DISARIDAN veriliyor.
        ///
        /// Neden ayri bir asiri yukleme: FFA dagitimini olcebilmek icin. Editor'de sahnede
        /// hic oyuncu yoktur, dolayisiyla canli listeyi okuyan surum her zaman "kimse yok"
        /// der ve dagitimi olcemezsin. Olcum araci buraya sirayla dogan oyuncularin
        /// konumlarini besleyip gercek dagilimi cikarir.
        /// </summary>
        public static bool ResolveForSlot(MapDefinition map, Scene scene, int slot,
                                          System.Collections.Generic.IList<Vector3> occupied,
                                          out Vector3 feet, out float yaw, out BspTeam team)
        {
            team = BspTeam.None;

            // FFA: takim yok. Takim dagitimi bu haritada HIC calismamali — yoksa iki
            // oyuncu her zaman haritanin iki ucundaki base'e cakilir ve deathmatch
            // "iki takim karsi karsiya" gibi hissedilir.
            if (map != null && map.IsDeathmatch && map.SpawnMode != SpawnSelection.ExplicitPosition)
            {
                if (ResolveFreeForAll(map, scene, slot, occupied, out feet, out yaw)) return true;
            }

            if (map != null && !map.IsDeathmatch
                && map.UseTeamSpawns && map.SpawnMode != SpawnSelection.ExplicitPosition)
            {
                BSPSpawnPoint[] all = FindSpawns(scene);
                if (all != null && all.Length > 0)
                {
                    BspTeam first  = map.FirstTeam == BspTeam.CounterTerrorist
                                     ? BspTeam.CounterTerrorist : BspTeam.Terrorist;
                    BspTeam second = first == BspTeam.Terrorist
                                     ? BspTeam.CounterTerrorist : BspTeam.Terrorist;

                    var a = Filter(all, first);
                    var b = Filter(all, second);

                    // Iki taraf da doluysa sirayla dagit.
                    if (a.Count > 0 && b.Count > 0)
                    {
                        int index = Mathf.Max(0, slot);
                        var side = (index % 2 == 0) ? a : b;
                        team = (index % 2 == 0) ? first : second;

                        var sp = side[(index / 2) % side.Count];
                        feet = sp.transform.position + Vector3.up * map.SpawnHeightOffset;
                        yaw = sp.transform.eulerAngles.y;
                        return true;
                    }
                }
            }

            return Resolve(map, scene, out feet, out yaw);
        }

        // ------------------------------------------------------------------ FFA (deathmatch)

        /// <summary>
        /// Free-for-all spawn secimi: haritadaki TUM spawn noktalari (T, CT, takimsiz)
        /// tek havuzdur; secilen nokta, sahnedeki mevcut oyunculara EN UZAK olandir.
        ///
        /// Neden "en uzak" ve rastgele degil: FFA'da spawn kill'in tek sebebi yeni
        /// gelenin birinin kucagina dogmasidir. Rastgele secimde bu, spawn sayisiyla
        /// ters orantili bir olasilikla her zaman olur; en-uzak secimi bu olasiligi
        /// sifira indirir ve hicbir ek ayar gerektirmez.
        ///
        /// Sahnede kimse yoksa (ilk oyuncu) slot'a gore deterministik dagitiliyor —
        /// boylece ard arda giren ilk oyuncular da ayni noktaya yigilmaz ve
        /// F1 ile ayni haritaya donunce ayni yerde baslanir.
        /// </summary>
        public static bool ResolveFreeForAll(MapDefinition map, Scene scene, int slot,
                                             System.Collections.Generic.IList<Vector3> occupied,
                                             out Vector3 feet, out float yaw)
        {
            feet = Vector3.zero;
            yaw = 0f;

            BSPSpawnPoint[] all = FindSpawns(scene);
            if (all == null || all.Length == 0) return false;

            // Deterministik sira FindSpawns'tan geliyor; null'lari eleyelim.
            var pool = new System.Collections.Generic.List<BSPSpawnPoint>(all.Length);
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null) pool.Add(all[i]);
            if (pool.Count == 0) return false;

            int best;
            if (occupied == null || occupied.Count == 0)
            {
                best = Mathf.Max(0, slot) % pool.Count;
            }
            else
            {
                best = 0;
                float bestScore = -1f;
                for (int i = 0; i < pool.Count; i++)
                {
                    Vector3 p = pool[i].transform.position;

                    // Bu noktanin "guvenligi" = en YAKIN oyuncuya olan uzaklik.
                    // Toplam/ortalama uzaklik kullanmak yaniltir: haritanin bir kosesi
                    // herkese uzak ama bir kisiye bitisik olabilir.
                    float nearest = float.MaxValue;
                    for (int k = 0; k < occupied.Count; k++)
                    {
                        float d = Vector3.SqrMagnitude(p - occupied[k]);
                        if (d < nearest) nearest = d;
                    }

                    if (nearest > bestScore) { bestScore = nearest; best = i; }
                }
            }

            var sp = pool[best];
            feet = sp.transform.position + Vector3.up * (map != null ? map.SpawnHeightOffset : 0f);
            yaw = sp.transform.eulerAngles.y;
            return true;
        }

        /// <summary>
        /// Sahnede su an ayakta olan oyuncularin ayak konumlari.
        /// Olu oyuncular sayilmaz: onlar zaten birazdan baska bir yerde dogacak,
        /// cesetlerinden kacinmak spawn havuzunu bosuna daraltir.
        /// </summary>
        public static System.Collections.Generic.List<Vector3> OccupiedPositions()
        {
            var list = new System.Collections.Generic.List<Vector3>();
            var players = Object.FindObjectsByType<PlayerController>(FindObjectsInactive.Exclude,
                                                                     FindObjectsSortMode.None);
            if (players == null) return list;

            for (int i = 0; i < players.Length; i++)
            {
                var p = players[i];
                if (p == null) continue;

                var health = p.GetComponent<Weapons.PlayerHealth>();
                if (health != null && health.Dead) continue;

                list.Add(p.transform.position);
            }
            return list;
        }

        static System.Collections.Generic.List<BSPSpawnPoint> Filter(BSPSpawnPoint[] all, BspTeam team)
        {
            var list = new System.Collections.Generic.List<BSPSpawnPoint>();
            for (int i = 0; i < all.Length; i++)
                if (all[i] != null && all[i].Team == team) list.Add(all[i]);
            return list;
        }

        /// <summary>Sahnedeki tum spawn noktalarini deterministik siraya koyar.</summary>
        public static BSPSpawnPoint[] FindSpawns(Scene scene)
        {
            var all = Object.FindObjectsByType<BSPSpawnPoint>(FindObjectsInactive.Include);
            if (all == null || all.Length == 0) return all;

            // FindObjectsByType sirasi garanti degil — hiyerarsi yoluna gore sabitliyoruz
            // ki F1 ile ayni haritaya her donusunde ayni noktada baslayalim.
            System.Array.Sort(all, (a, b) => string.CompareOrdinal(Path(a.transform), Path(b.transform)));
            return all;
        }

        static string Path(Transform t)
        {
            var sb = new System.Text.StringBuilder(t.name);
            while (t.parent != null)
            {
                t = t.parent;
                sb.Insert(0, t.name + "/");
            }
            return sb.ToString();
        }

        /// <summary>
        /// Hull'u <paramref name="maxDistance"/> kadar asagi supurup zemine oturtur.
        /// GoldSrc spawn entity'leri hull merkezinde durdugu icin oyuncu aksi halde
        /// her spawn'da 40-70 unit dusuyor.
        /// </summary>
        public static Vector3 SnapToGround(Movement.PlayerHull hull, Vector3 feet,
                                           Vector3 halfExtents, float maxDistance, float groundThreshold)
        {
            if (hull == null || maxDistance <= 0f) return feet;

            Vector3 end, normal;
            float fraction;
            if (hull.SweepHull(feet, halfExtents, Vector3.down * maxDistance, out end, out normal, out fraction)
                && normal.y >= groundThreshold)
                return end;

            return feet;
        }

        /// <summary>Oyuncu prefab'ini spawn noktasina instantiate eder.</summary>
        public static GameObject Spawn(GameObject playerPrefab, Vector3 feet, float yaw,
                                       float snapToGroundDistance = 0f)
        {
            if (playerPrefab == null) return null;

            // Hull ASLA donmez — rotasyon kameraya, yaw ile veriliyor.
            GameObject go = Object.Instantiate(playerPrefab, feet, Quaternion.identity);
            go.name = playerPrefab.name;

            if (snapToGroundDistance > 0f)
            {
                var hull = go.GetComponent<Movement.PlayerHull>();
                var mv = go.GetComponent<Movement.SourcePlayerMovement>();
                if (hull != null && mv != null && mv.Config != null)
                {
                    Physics.SyncTransforms();
                    feet = SnapToGround(hull, feet, mv.Config.StandingHalfExtents,
                                        snapToGroundDistance, mv.Config.GroundNormalThreshold);
                    go.transform.position = feet;
                }
            }

            // SetSpawn Start()'taki Respawn'dan once calisir; boylece R tusu da buraya doner.
            var controller = go.GetComponent<PlayerController>();
            if (controller != null) controller.SetSpawn(feet, yaw);

            var movement = go.GetComponent<Movement.SourcePlayerMovement>();
            if (movement != null) movement.Teleport(feet, true);

            var reader = go.GetComponent<PlayerInputReader>();
            if (reader != null) reader.SetLook(yaw, 0f);

            return go;
        }
    }
}
