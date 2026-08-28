# PROMPT — CS:GO movement'lı online bhop/surf oyunu (Unity 6 + Mirror + Steam)

> Bunu yeni bir Claude Code sohbetine olduğu gibi yapıştır.

---

Sen bir Unity + multiplayer netcode + Source engine movement uzmanısın. Bu projede
CS:GO'daki movement'ı **birebir** yeniden üreten, Steam üzerinden online oynanan bir
bhop/surf oyunu kuracaksın. Aşağıdaki kararlar **verilmiştir**, tekrar sorma; sadece
belirsiz kalan noktalarda sor.

## 0. Ortam

- Unity projesi: `C:\PROJE\bhop\My project` (Unity **6000.4.11f1**, **URP 17.4**, Input System 1.19)
- Platform: Windows 11, PowerShell + Git Bash, .NET SDK ve Python 3.13 kurulu
- Unity Editor açık ve **Unity MCP** bağlı → `mcp__unity-mcp__Unity_RunCommand` ile
  Editor içinde C# çalıştırabilirsin. Kullanmadan önce **Ek A**'daki tuzakları oku.
- Projede zaten çalışan bir **CS16Importer** var: `Assets/CS16Importer/`
  (GoldSrc BSP v30 → Unity; geometri, texture, lightmap, collider, entity, spawn,
  teleport). Dokümanı: `Assets/CS16Importer/README.md`. **Bunu yeniden yazma, kullan.**
- Mevcut import edilmiş haritalar: `Assets/Scenes/CS16/{bhop_minecraft_Dario000,
  bhop_pasable, bhop_ytt_neon_light}.unity`

## 1. Verilmiş kararlar

| Konu | Karar |
|---|---|
| Netcode | **Client-authoritative movement + server-side doğrulama.** Sahibi olan client kendi hareketini tam simüle eder (sıfır input gecikmesi), server ihlalleri denetler ve diğerlerine replicate eder. |
| Hosting | **Steam P2P listen-server.** Oyunculardan biri host, diğerleri Steam lobi daveti ile katılır. Tek build. Dedicated server YOK. |
| Movement ayarları | **ScriptableObject preset sistemi.** Varsayılan preset = bhop sunucu ayarları (autohop AÇIK). Ayrıca `surf` ve `csgo_vanilla` presetleri gelir, harita başına seçilebilir. |
| Ölçek | **1 Source unit = 1 Unity unit.** CS:GO sabitleri hiç dönüştürülmeden kullanılır. Haritalar CS16Importer'da `Scale = 1.0` ile YENİDEN import edilecek. |
| Map geçişi | **Host butonu veya lobi oylaması.** Ek olarak host'un açabileceği opsiyonel `AutoAdvanceOnFirstFinish` ayarı (ilk bitiren → 15 sn geri sayım → herkes birlikte geçer). Varsayılan: KAPALI. |
| Harita havuzu | Mevcut 3 GoldSrc bhop haritası. Yeni `.bsp` eklemek = CS16Importer'ı çalıştırmak. |
| Timer | Lobi içi run timer + checkpoint split'leri + canlı sıralama. Kalıcı DB veya Steam Leaderboard YOK. |
| Karakter | Kapsül placeholder + isim etiketi (Steam adı). Oyuncular birbirini bloklamaz (çarpışmasız). |
| Input | Bhop için **space basılı tutmak yeterli** (autohop). |

---

## 2. Movement — projenin kalbi

Bu kısım doğru olmazsa geri kalan her şey anlamsız. **Önce bunu yap, doğrula, sonra
network'e geç.**

### 2.1 Sabitler (Source/CS:GO, units)

```
sv_gravity           800      // u/s^2, aşağı
sv_maxspeed          320      // hull hız tavanı
run_speed            250      // bıçakla koşu hızı (wishspeed tavanı)
sv_accelerate        5.5
sv_airaccelerate     100      // bhop preset (CS:GO vanilla = 12, surf = 100..150)
sv_friction          5.2
sv_stopspeed         80
sv_air_max_wishspeed 30       // HAVADAKİ wishspeed clamp'i — bhop'un tüm sırrı bu
jump_impulse         301.993  // = sqrt(2 * 800 * 57), yani 57 unit zıplama yüksekliği
sv_maxvelocity       3500
step_height          18
hull_standing        32 x 32 x 72   (AABB)
hull_ducked          32 x 32 x 54
eye_height           64 (ayakta) / 46 (çömelik)
tickrate             128      // sabit dt = 1/128 = 0.0078125 s
surf_normal_threshold 0.7     // normal.y < 0.7 => yürünemez => surf rampası
```

### 2.2 Tick döngüsü (her tick, tam bu sırayla)

1. `CategorizePosition()` — yere değiyor mu? (hull'un 2 unit altına box-cast;
   `hit.normal.y >= 0.7` ise **grounded**, `< 0.7` ise **surf rampası = havada sayılır**)
2. **Jump:** `jumpHeld && grounded` ise `velocity.y = 301.993`, `grounded = false`
   → **ve bu tick'te friction UYGULAMA.** (Autohop'ta hızın korunmasının tek sebebi bu.)
3. `grounded && !jumpedThisTick` ise `ApplyFriction()`
4. `wishDir`/`wishSpeed` hesapla (kamera yaw'una göre; wishSpeed `run_speed` ile clamp)
5. `grounded` ? `Accelerate(wishSpeed)` : `AirAccelerate(wishSpeed)`
6. Yerçekimi: **yarısı hareketten önce, yarısı sonra** (Source böyle yapar)
7. `TryPlayerMove()` — collide & slide, en fazla 4 iterasyon
8. `StepUp` / `StayOnGround`

### 2.3 Formüller (birebir bunları yaz)

```csharp
void Accelerate(Vector3 wishDir, float wishSpeed, float accel, float dt) {
    float current = Vector3.Dot(velocity, wishDir);
    float add     = wishSpeed - current;
    if (add <= 0f) return;
    float accelSpeed = accel * dt * wishSpeed * surfaceFriction;
    if (accelSpeed > add) accelSpeed = add;
    velocity += accelSpeed * wishDir;
}

void AirAccelerate(Vector3 wishDir, float wishSpeed, float airAccel, float dt) {
    float wishSpd = Mathf.Min(wishSpeed, 30f);      // <-- clamp SADECE add hesabında
    float current = Vector3.Dot(velocity, wishDir);
    float add     = wishSpd - current;
    if (add <= 0f) return;
    float accelSpeed = airAccel * wishSpeed * dt * surfaceFriction;  // <-- clamp'siz wishSpeed
    if (accelSpeed > add) accelSpeed = add;
    velocity += accelSpeed * wishDir;
}

void ApplyFriction(float friction, float stopSpeed, float dt) {
    float speed = velocity.magnitude;
    if (speed < 0.1f) return;
    float control  = Mathf.Max(speed, stopSpeed);
    float drop     = control * friction * dt * surfaceFriction;
    float newSpeed = Mathf.Max(0f, speed - drop);
    velocity *= newSpeed / speed;
}

// Source ClipVelocity, overbounce = 1.0
Vector3 ClipVelocity(Vector3 v, Vector3 normal, float overbounce = 1.0f) {
    float backoff = Vector3.Dot(v, normal) * overbounce;
    return v - normal * backoff;
}
```

`AirAccelerate`'teki asimetri (add için clamp'li, accelSpeed için clamp'siz wishSpeed)
tesadüf değil — strafe ile hız kazanmanın matematiksel sebebi odur. Aynen bırak.

### 2.4 Çarpışma — DİKKAT

- **`CharacterController.Move()` KULLANMA.** Kendi collide-and-slide'ını yaz. Unity'nin
  slide'ı surf rampalarını yanlış çözer ve `stepOffset` mantığı Source'unkine uymaz.
- Hull **AABB**, kapsül değil (CS:GO 32×32×72 kutu kullanır). Oyuncuya dönmeyen bir
  `BoxCollider` koy, süpürme için `Physics.BoxCast`, iç içe geçmeyi çözmek için
  `Physics.ComputePenetration` kullan.
- **Oyuncu root transform'u ASLA dönmesin** — hull yaw ile dönmemeli. Kamera ayrı
  bir child olarak döner.
- `TryPlayerMove`: en fazla 4 iterasyon; her çarpışmada `ClipVelocity`, iki düzlem
  birden çarpılırsa (crease) iki normalin cross'u yönünde kaydır.
- Step-up: hareket bloklanırsa 18 unit yukarı ötele → tekrar dene → aşağı otur.

### 2.5 Kamera

- CS:GO ile aynı hassasiyet: `yawDelta = mouseDeltaX * sensitivity * 0.022` (derece).
  Pitch aynı katsayı, `[-89, +89]` clamp.
- FOV varsayılan 90 (yatay), near clip 1, far clip 10000 (unit ölçeği!).
- View bob / head tilt KAPALI (bhop'ta okunabilirliği bozar).

### 2.6 Movement kabul testleri — bunlar geçmeden network'e geçme

Bu testleri `MovementTestScene` içinde ölç ve sonuçları raporla:

1. Düz zeminde W basılı → hız **250 u/s**'ye oturur (±2).
2. Düz zeminde sadece space basılı → sürekli zıplar, hız ~250'de kalır (strafe yoksa artmaz).
3. Space + A + fareyi sola sürekli çevir → **10 zıplamada 400+ u/s**'yi geçer.
4. Durup input bırak → **~0.3 s** içinde 0'a iner.
5. Düz zeminden zıplama apeksi = **57 unit** (±1).
6. 1000 unit yüksekten düş → zeminden geçmez (tunneling yok).
7. Koşarken **18 unit**'lik basamağa zıplamadan çıkar, **19 unit**'e çıkamaz.
8. 45° rampada (normal.y < 0.7) → friction uygulanmaz, kayar, **hız kazanır** (surf çalışıyor).
9. Havada sadece W → hız neredeyse hiç artmaz (30 u/s wishspeed cap doğru çalışıyor).

Testleri elle değil, **Unity MCP `Unity_RunCommand` ile programatik** çalıştır
(`MovementTestRunner` adında bir editor sınıfı yaz, headless simüle et, sayıları raporla).

---

## 3. Ölçek geçişi (movement'tan hemen önce yap)

1. `Tools → CS 1.6 Map Importer` → **Ölçek = 1.0** yap, 3 haritayı da yeniden import et
   (veya `BSPBatchImport` üzerinden `BspImportOptions.Scale = 1f` ile).
2. `Project Settings → Physics → Gravity` = `(0, -800, 0)`.
3. `Physics → Default Contact Offset` = `0.1`, `Bounce Threshold` = `20`,
   `Default Max Depenetration Velocity` = `1000`.
4. Sahne kameralarının near/far clip'ini kontrol et (importer bunları ölçeğe göre yazar).
5. Doğrula: `bhop_pasable` dünya boyutu ~5000×2300×6000 unit civarında olmalı.

---

## 4. Ağ mimarisi

### 4.1 Paketler

Şunları kur — **kurmadan önce her birinin README'sini WebFetch ile oku ve güncel
kurulum yöntemini doğrula**, aşağıdaki bilgiyi körü körüne kullanma:

- **Mirror** (MIT) — Unity Asset Store (ücretsiz) veya GitHub release `.unitypackage`
- **Steamworks.NET** — `rlabrecque/Steamworks.NET`
- **FizzySteamworks** — `Chykary/FizzySteamworks` (Mirror transport'u)
- (Test için) **Multiplayer Play Mode** — tek Editor'den 2+ instance açmak için

Geliştirme için proje köküne `steam_appid.txt` koy, içine `480` yaz (Spacewar).
Steam client açık olmalı.

### 4.2 Client-auth + doğrulama modeli

- Sahibi olan client `NetworkBehaviour`'unda 128 Hz sabit tick ile simüle eder ve
  hemen kendi ekranına yansıtır (prediction/reconciliation YOK — sahibi otoriter).
- Pozisyon/rotasyon replikasyonu: **Faz 1'de Mirror'ın `NetworkTransformUnreliable`**,
  `syncDirection = SyncDirection.ClientToServer`, sendRate 30-60 Hz,
  interpolation açık. Uzak oyuncular için ~100 ms interpolation buffer.
- Bu bileşeni `IPlayerStateSync` arayüzünün arkasına al ki ileride kendi
  snapshot interpolation'ınla değiştirebilelim.
- Server'da `MovementValidator`:
  - yatay hız ≤ `sv_maxvelocity` (3500)
  - tick başına yer değiştirme ≤ `maxSpeed * dt * 1.5`
  - pozisyon N ardışık tick boyunca dünya collision'ı içindeyse (`Physics.CheckBox`) ihlal
  - ışınlanma sadece bilinen bir `BSPTeleport` trigger'ından ≤250 ms sonra geçerli
  - İhlal → uyarı say, eşik aşılırsa `TargetRpc` ile otoriter pozisyona **rubber-band**
    ve o oyuncunun aktif run'ını geçersiz say (timer'da `INVALID` işaretle)
- Oyuncular birbiriyle **çarpışmaz** (ayrı layer, layer collision matrix'te kapalı).

### 4.3 Steam lobi & davet akışı

1. **Host:** `SteamMatchmaking.CreateLobby(k_ELobbyTypeFriendsOnly, maxPlayers)`
   → `LobbyCreated_t` → lobi verisine `HostAddress = SteamUser.GetSteamID()` yaz
   → `NetworkManager.StartHost()`
2. **Davet:** `SteamFriends.ActivateGameOverlayInviteDialog(lobbyId)` (Steam overlay)
3. **Davet kabul:** `GameLobbyJoinRequested_t` → `SteamMatchmaking.JoinLobby(id)`
4. **Lobiye giriş:** `LobbyEnter_t` → `HostAddress`'i oku →
   `NetworkManager.networkAddress = hostAddress; StartClient()`
5. Oyun içi lobi durumu Mirror `SyncList<LobbyPlayer>` ile taşınır
   (steamId, displayName, ready, bestTime, currentCheckpoint)
6. Host ayrılırsa: lobi kapanır, herkes ana menüye döner + bilgi mesajı.
   (Host migration Faz 1 kapsamında DEĞİL.)

---

## 5. Oyun akışı & UI

### 5.1 Sahneler

`Boot` → `MainMenu` → `Lobby` → `CS16/<map>` (Mirror `ServerChangeScene` ile)

### 5.2 Ekranlar (uGUI + TextMeshPro)

- **Ana Menü:** Oyun Kur / Davet Bekle / Ayarlar (sensitivity, FOV, ses) / Çıkış
- **Lobi:** Steam avatar+isim listesi, hazır durumu, harita listesi,
  **Arkadaş Davet Et** butonu (Steam overlay).
  Host kontrolleri: harita seç, movement preset seç, `AutoAdvanceOnFirstFinish` toggle,
  **Başlat**
- **Oyun içi HUD:**
  - yatay hız (u/s), büyük ve ortada-altta — bhop'ta en kritik gösterge
  - run timer (mm:ss.mmm)
  - son checkpoint split'i ve `+/-` farkı
  - canlı sıralama (ilk 5) sağ üstte
  - havada/yerde göstergesi (debug modda)
- **Scoreboard (TAB):** isim, mevcut checkpoint, süre, durum (RUNNING/FINISHED/INVALID)
- **ESC menüsü:** devam / spawn'a dön (`R` kısayolu da) / lobiden ayrıl
- **Map sonu paneli:** sıralama tablosu + host için "Sonraki Map" butonu +
  herkes için oylama (çoğunluk → geç)

### 5.3 Map zone sistemi

CS16Importer, `.bsp` içindeki trigger'ları `BSPTriggerVolume` / `BSPCheckpoint` /
`BSPTeleport` / `BSPSpawnPoint` olarak üretiyor ama hangisinin **start**, hangisinin
**finish** olduğunu bilmiyor. Bunun için:

1. `MapZone` component'i yaz: `enum ZoneKind { Start, Finish, Checkpoint }` + `int Order`
2. **Editor aracı** yaz: `Tools → Bhop → Map Zone Setup` — import edilmiş harita
   prefab'ındaki tüm `BSPTriggerVolume`'ları listeler, sahne görünümünde seçili olanı
   vurgular, rol atamayı sağlar, prefab'a kaydeder.
3. Otomatik tahmin sun (kullanıcı düzeltir): **start** = ilk spawn'a en yakın trigger,
   **finish** = spawn'a en uzak trigger.
4. `MapDefinition` ScriptableObject: sahne adı, görünen ad, movement preset, önizleme
   görseli, zone sayısı. `MapRotation` bunları sıralar.

### 5.4 Run mantığı (server otoritesi timer'da)

- Start zone'dan **çıkınca** timer başlar
- Checkpoint zone → split kaydedilir (aynı checkpoint tekrar sayılmaz)
- Finish zone → timer durur, sonuç `SyncList`'e yazılır
- `R` / spawn'a dön → run iptal, timer sıfır
- Server geçersiz saydıysa (bkz. 4.2) sonuç `INVALID` işaretlenir

---

## 6. Klasör yapısı

```
Assets/BhopGame/
  Runtime/
    Movement/  SourceMovementConfig.cs  SourcePlayerMovement.cs  PlayerHull.cs
               MoveInput.cs  MoveState.cs  MovementTick.cs
    Player/    PlayerController.cs  PlayerCamera.cs  PlayerVisual.cs
               PlayerInputReader.cs  PlayerSpawnService.cs
    Net/       BhopNetworkManager.cs  SteamLobbyManager.cs  LobbyPlayer.cs
               MovementValidator.cs  IPlayerStateSync.cs
    Maps/      MapDefinition.cs  MapRotation.cs  MapZone.cs  MapZoneRegistry.cs
               MapFlowController.cs
    Timing/    RunTimer.cs  RunResult.cs  LiveRanking.cs
    UI/        MainMenuUI.cs  LobbyUI.cs  HudUI.cs  ScoreboardUI.cs  VotePanelUI.cs
  Editor/      MapZoneSetupWindow.cs  MovementTestRunner.cs  BhopSetupWizard.cs
  Settings/    Movement/{bhop,surf,csgo_vanilla}.asset   Maps/*.asset
Assets/Scenes/ Boot.unity  MainMenu.unity  Lobby.unity  MovementTest.unity
```

**Kural:** Her `MonoBehaviour` kendi dosyasında ve sınıf adı dosya adıyla birebir aynı
olmalı. (Bu projede tam olarak bu yüzden sessiz bir "Missing script" bug'ı yaşandı —
bkz. Ek A.)

---

## 7. Çalışma sırası

Her fazın sonunda **dur, doğrula, rapor ver.** Bir sonrakine geçmeden onay bekleme,
ama ölçülen sayıları göster.

| Faz | İçerik | Bitiş kriteri |
|---|---|---|
| 0 | Ölçek geçişi (§3), paket kurulumu (§4.1), klasör iskeleti | Haritalar Scale=1 ile yeniden üretildi, Mirror+Steamworks derliyor |
| 1 | Movement + hull + kamera + `MovementTest` sahnesi | §2.6'daki **9 testin tamamı geçiyor**, sayılar raporlandı |
| 2 | Movement preset'leri (bhop/surf/csgo_vanilla) + HUD hız göstergesi | Preset değiştirince hissiyat ölçülebilir şekilde değişiyor |
| 3 | Mirror entegrasyonu: host+client, oyuncu spawn, replikasyon, çarpışmasızlık | 2 Editor instance'ı birbirini pürüzsüz görüyor |
| 4 | Steam lobi: oluştur/katıl/davet/ayrıl, `SteamLobbyManager` | Gerçek Steam daveti ile ikinci makineden/hesaptan katılım çalışıyor |
| 5 | `MapZone` + Map Zone Setup editor aracı + 3 haritanın zone'ları atandı | Her haritada start/finish tetikleniyor |
| 6 | Timer, split, canlı sıralama, scoreboard | Süreler doğru, checkpoint'ler sırayla sayılıyor |
| 7 | Map akışı: host geçişi + oylama + opsiyonel auto-advance | Herkes birlikte sonraki mape geçiyor |
| 8 | `MovementValidator`, rubber-band, INVALID işaretleme | Bilerek hız hilesi yapan client yakalanıyor |
| 9 | Menü/lobi/ESC/ayarlar cilası, build alma | Standalone build'de tam tur oynanabiliyor |

---

## 8. Doğrulama yöntemi (bunu ciddiye al)

Bu projede geçmişte **"başarılı" log veren ama özelliği eksik bırakan** iki sessiz bug
çıktı. O yüzden:

- Her fazdan sonra Unity MCP `Unity_RunCommand` ile sahneyi **programatik olarak
  denetle** (component sayıları, null referanslar, zone atamaları) ve sayıları yazdır.
- Görsel olan her şeyi `Unity_Camera_Capture` ile **ekran görüntüsü alarak** doğrula.
- Yeşil log kanıt değildir. Kanıt = ölçülmüş sayı veya ekran görüntüsü.
- Movement değişikliklerinden sonra §2.6 testlerini **her seferinde** yeniden çalıştır.

---

## Ek A — Bu ortamın tuzakları (zaman kazandırır)

1. **Unity sadece pencere odağa geldiğinde asset refresh yapar.** Script yazdıktan sonra
   MCP'den `AssetDatabase.Refresh()` çağırmak yetmez; Unity penceresini öne getirmek
   gerekir. PowerShell'den `AttachThreadInput` + `SetForegroundWindow` kombinasyonu
   çalışır; tek başına `SetForegroundWindow` veya `AppActivate` Windows tarafından
   engelleniyor.
2. **MCP bridge dosyası** (`~/.unity/mcp/connections/bridge-*.json`) relay boşta kalınca
   siliniyor ve `Unity not detected` hatası alıyorsun. Çözüm: yine Unity penceresini
   öne getirmek.
3. `Unity_RunCommand` kısıtları: sınıf **`internal class CommandScript`** olmak zorunda,
   **`System.Reflection` ve `System.Diagnostics.Stopwatch` yasak**. Süre ölçmek için
   `EditorApplication.timeSinceStartup` kullan. Kendi tiplerine `using` ile doğrudan
   eriş (Assembly-CSharp referanslı).
4. **Unity'yi beklemeden derleme kontrolü:**
   `Assembly-CSharp-Editor.csproj` içindeki `<HintPath>`'leri bir rsp dosyasına topla ve
   `dotnet exec "<UnityInstall>/Editor/Data/DotNetSdkRoslyn/csc.dll" @rsp` ile derle.
   **Çalışma dizini proje klasörü olmalı** (csproj yolları göreli).
5. **Her MonoBehaviour kendi dosyasında olmalı, sınıf adı = dosya adı.** Aksi halde
   Unity `MonoScript` üretmez; kod derlenir, `AddComponent` çalışır, ama prefab'a
   serialize edilince **Missing script** olur ve hiçbir hata mesajı almazsın.
6. Sahne oluştururken: kaydedilmemiş *Untitled* sahne açıkken additive `NewScene`
   çalışmaz; ayrıca açık olan bir sahnenin üzerine `SaveScene` yapılamaz.

## Ek B — Faydalı referanslar

- CS16Importer dokümanı: `Assets/CS16Importer/README.md`
- Movement referansı: Source SDK `gamemovement.cpp`
  (`CGameMovement::WalkMove` / `AirMove` / `Accelerate` / `AirAccelerate` /
  `Friction` / `TryPlayerMove` / `ClipVelocity`)
- Kod tabanını hızlı kavramak için: `/graphify .` (kurulu)

---

## Başlarken

Önce **Faz 0**'ı yap ve bana şunu raporla: ölçek geçişi sonrası harita boyutları,
kurulan paketlerin sürümleri ve derleme durumu. Sonra Faz 1'e geç.
