using System.Collections.Generic;
using UnityEngine;
using BhopGame.Weapons;

namespace BhopGame.Net
{
    /// <summary>Kill feed'de gorunen tek satir.</summary>
    public struct KillFeedEntry
    {
        public string KillerName;
        public string VictimName;
        public Color KillerColor;
        public Color VictimColor;

        /// <summary>Oldurenlerden biri YEREL oyuncu mu? (satir vurgulanir)</summary>
        public bool LocalInvolved;

        /// <summary>Olduren yoksa (dusme, kill sinirinin altina inme, T tusu) true.</summary>
        public bool NoKiller;

        /// <summary>Satirin dogdugu an (Time.unscaledTime).</summary>
        public float Time;
    }

    /// <summary>
    /// "Kim kimi oldurdu" listesi. Ciziminden <see cref="UI.KillFeedUI"/> sorumlu;
    /// burada yalnizca olayin NASIL ogrenildigi var.
    ///
    /// Iki yol destekleniyor:
    ///
    /// 1. <b>Acik bildirim</b> (<see cref="Report"/>) — sunucu bir ClientRpc ile
    ///    "A, B'yi oldurdu" der. En dogrusu budur ama <c>PlayerHealth</c>'e bir
    ///    satir eklemeyi gerektirir.
    ///
    /// 2. <b>SyncVar izleme</b> (<see cref="Poll"/>) — varsayilan. <c>PlayerHealth.Kills</c>
    ///    ve <c>Deaths</c> zaten birer SyncVar, yani herkese replike oluyor. Bir
    ///    oyuncunun Deaths'i artmissa olmustur; ayni karede baskasinin Kills'i
    ///    artmissa onu o oldurmustur. Ek ag trafigi YOK, PlayerHealth'e dokunulmuyor.
    ///
    ///    Zayifligi: ayni SyncVar paketinde iki olum birden gelirse esleme sirayla
    ///    yapilir ve teorik olarak ters dusebilir. Pratikte iki olumun ayni ~100 ms
    ///    icinde olmasi gerekir.
    ///
    /// <see cref="Report"/> bir kez cagrilirsa izleme KENDILIGINDEN kapanir
    /// (<see cref="ExplicitMode"/>) — iki yol ayni olumu iki kez yazmasin diye.
    /// Yani PlayerHealth'e ileride bildirim satiri eklenirse burada hicbir sey
    /// degistirmek gerekmez.
    /// </summary>
    public static class KillFeed
    {
        /// <summary>Yeni satir eklendiginde tetiklenir.</summary>
        public static event System.Action<KillFeedEntry> Added;

        /// <summary>Ekranda gosterilecek satirlar (en yeni EN SONDA).</summary>
        public static readonly List<KillFeedEntry> Entries = new List<KillFeedEntry>();

        /// <summary>Sunucu acik bildirim yolluyor mu? Oyleyse SyncVar izleme kapalidir.</summary>
        public static bool ExplicitMode { get; private set; }

        /// <summary>Listenin buyumesini sinirlar — HUD zaten birkac satir gosteriyor.</summary>
        const int MaxEntries = 16;

        // Slot basina en son gorulen skor. netId degil SLOT kullaniliyor:
        // netId oyuncu yeniden spawn olunca degisebilir, slot kalicidir.
        struct Seen { public int Kills; public int Deaths; }
        static readonly Dictionary<int, Seen> _seen = new Dictionary<int, Seen>();

        static readonly List<NetworkPlayer> _victims = new List<NetworkPlayer>();
        static readonly List<NetworkPlayer> _killers = new List<NetworkPlayer>();
        static readonly List<int> _killerCredits = new List<int>();

        /// <summary>Oyuncunun skor tablosundaki adiyla AYNI ad — iki yerde farkli isim kafa karistirir.</summary>
        public static string NameOf(NetworkPlayer p)
        {
            return p == null ? "?" : p.Label;
        }

        public static Color ColorOf(NetworkPlayer p)
        {
            if (p == null) return Color.gray;
            var appearance = p.GetComponent<Player.PlayerAppearance>();
            return appearance != null ? appearance.Color : Color.white;
        }

        /// <summary>
        /// Sunucudan gelen acik bildirim. Ilk cagrida SyncVar izlemeyi kapatir.
        /// <paramref name="killer"/> null ise "oldu" satiri yazilir.
        /// </summary>
        public static void Report(NetworkPlayer killer, NetworkPlayer victim)
        {
            ExplicitMode = true;
            Push(killer, victim);
        }

        /// <summary>Sahne/oturum degisiminde temizler.</summary>
        public static void Clear()
        {
            Entries.Clear();
            _seen.Clear();
        }

        /// <summary>
        /// SyncVar izleme adimi. Her karede <see cref="UI.KillFeedUI"/> cagirir.
        /// Yeni gorulen oyuncunun mevcut skoru SESSIZCE kaydedilir: aksi halde
        /// oyuna sonradan katilan biri, kendinden onceki tum olumleri bir anda
        /// ekraninda gorurdu.
        /// </summary>
        public static void Poll()
        {
            if (ExplicitMode) return;

            var all = NetworkPlayer.All;
            if (all == null || all.Count == 0) return;

            _victims.Clear();
            _killers.Clear();
            _killerCredits.Clear();

            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p == null) continue;
                if (p.PlayerSlot < 0) continue;          // slot henuz sunucudan gelmedi

                var health = p.GetComponent<PlayerHealth>();
                if (health == null) continue;

                Seen prev;
                if (!_seen.TryGetValue(p.PlayerSlot, out prev))
                {
                    // Ilk kez goruyoruz — mevcut skoru taban al, satir YAZMA.
                    _seen[p.PlayerSlot] = new Seen { Kills = health.Kills, Deaths = health.Deaths };
                    continue;
                }

                if (health.Deaths > prev.Deaths) _victims.Add(p);

                int gained = health.Kills - prev.Kills;
                if (gained > 0) { _killers.Add(p); _killerCredits.Add(gained); }

                _seen[p.PlayerSlot] = new Seen { Kills = health.Kills, Deaths = health.Deaths };
            }

            if (_victims.Count == 0) return;

            // Kurbanlari, o karede kill kazananlarla sirayla eslestir. Kill kazanan
            // kalmadiysa olum "oldurensiz"dir (dusme / kill sinirinin altina inme).
            int cursor = 0;
            for (int v = 0; v < _victims.Count; v++)
            {
                NetworkPlayer killer = null;
                while (cursor < _killers.Count && _killerCredits[cursor] <= 0) cursor++;
                if (cursor < _killers.Count)
                {
                    killer = _killers[cursor];
                    _killerCredits[cursor] = _killerCredits[cursor] - 1;
                }
                Push(killer, _victims[v]);
            }
        }

        /// <summary>
        /// Ayni olumun iki kez yazilmasini engelleyen pencere (sn).
        ///
        /// <see cref="ExplicitMode"/> tek basina YETMIYOR: sunucu <c>Kills</c>/<c>Deaths</c>
        /// SyncVar'larini yazdiktan sonra <c>RpcKilled</c> yolluyor, ama HOST'ta
        /// <see cref="Poll"/> ayni karede Rpc'den ONCE calisabiliyor. O anda
        /// ExplicitMode hala false oldugu icin Poll bir satir yaziyor, hemen ardindan
        /// Report ikinci satiri yaziyor.
        ///
        /// Olculdu: tek bir olum icin kill feed'de iki ozdes satir, ikisi de ayni
        /// yasta (36,3 sn). Bu yuzden Push kendi kendini de kontrol ediyor.
        /// </summary>
        public const float DuplicateWindow = 1.0f;

        static void Push(NetworkPlayer killer, NetworkPlayer victim)
        {
            if (victim == null) return;

            if (IsDuplicate(killer, victim)) return;

            var local = NetworkPlayer.Local;
            var entry = new KillFeedEntry
            {
                KillerName = killer != null ? NameOf(killer) : "",
                VictimName = NameOf(victim),
                KillerColor = ColorOf(killer),
                VictimColor = ColorOf(victim),
                NoKiller = killer == null,
                LocalInvolved = local != null && (killer == local || victim == local),
                Time = UnityEngine.Time.unscaledTime,
            };

            Entries.Add(entry);
            while (Entries.Count > MaxEntries) Entries.RemoveAt(0);

            if (Added != null) Added(entry);
        }

        /// <summary>
        /// Ayni kurban (ve ayni olduren) <see cref="DuplicateWindow"/> icinde zaten
        /// yazildi mi? Slot degil ISIM karsilastiriliyor — Poll ile Report ayni
        /// oyuncu nesnesini gorur, dolayisiyla isimler de aynidir.
        ///
        /// Ayni oyuncuyu 1 saniye icinde iki kez oldurmek mumkun degil: olen oyuncu
        /// <c>RespawnDelay</c> (2 sn) sonra doguyor ve dogunca spawn korumasi var.
        /// </summary>
        static bool IsDuplicate(NetworkPlayer killer, NetworkPlayer victim)
        {
            if (Entries.Count == 0) return false;

            string victimName = NameOf(victim);
            string killerName = killer != null ? NameOf(killer) : "";
            float now = UnityEngine.Time.unscaledTime;

            for (int i = Entries.Count - 1; i >= 0; i--)
            {
                var e = Entries[i];
                if (now - e.Time > DuplicateWindow) break;   // liste zaman sirali
                if (e.VictimName == victimName && e.KillerName == killerName) return true;
            }
            return false;
        }
    }
}
