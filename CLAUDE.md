# bhop — CS:GO movement'lı online bhop/surf oyunu

Unity projesi: `C:\PROJE\bhop\My project` (Unity 6000.4.11f1, URP 17.4, Input System 1.19).
Proje spec'i: [PROMPT-bhop-online.md](PROMPT-bhop-online.md) — verilmiş kararlar, movement
sabitleri, faz planı orada.

## "Unity MCP" ne demek

Kullanıcı **"Unity MCP"** dediğinde **her zaman** [IvanMurzak/Unity-MCP](https://github.com/IvanMurzak/Unity-MCP)
kastediliyor. Bu projedeki `.mcp.json`'da server adı **`ai-game-developer`**, tool prefix'i
`mcp__ai-game-developer__*`. Ücretsiz olduğu için bu seçildi.

`mcp__unity-mcp__*` prefix'li araçlar **Unity'nin kendi resmî AI Assistant MCP'sidir** ve
ücretlidir — kullanıcı bunu istemiyor. Bir işi Unity Editor içinde yaptırman gerekirse
`ai-game-developer` araçlarını kullan.

`.mcp.json` hem proje kökünde (`C:\PROJE\bhop\.mcp.json`) hem de
`C:\PROJE\bhop\My project\.mcp.json` içinde duruyor; Claude Code hangi dizinden
başlatıldıysa oradakini okur. Yeni eklenen bir MCP server'ın görünmesi için Claude Code'un
yeniden başlatılması gerekir.

## Ortam tuzakları

- Unity yalnızca Editor penceresi **OS focus aldığında** asset refresh / recompile yapar.
  MCP'den `AssetDatabase.Refresh()` yetmez. PowerShell'den `AttachThreadInput` +
  `SetForegroundWindow` çalışıyor; tek başına `SetForegroundWindow` / `AppActivate` engelleniyor.
- Her `MonoBehaviour` kendi dosyasında, **sınıf adı = dosya adı**. Aksi halde Unity
  `MonoScript` üretmez: kod derlenir, `AddComponent` çalışır, ama prefab'a serialize edilince
  sessizce **Missing script** olur.
- Editor'ü beklemeden derleme kontrolü: `Assembly-CSharp-Editor.csproj` içindeki
  `<HintPath>`'leri bir `.rsp`'ye topla, `dotnet exec "<UnityInstall>/Editor/Data/DotNetSdkRoslyn/csc.dll" @rsp`
  ile derle. Çalışma dizini **proje klasörü** olmalı (csproj yolları göreli).
- `Physics.ComputePenetration(colliderA, positionA, ...)` içindeki `positionA` **transform
  pozisyonudur**; collider'ın kendi `center` offset'i bunun üzerine eklenir. Kutu merkezini
  geçersen hull sessizce `center.y` kadar kayar ve depenetration hiçbir şey yapmaz —
  hata da vermez.
- **PhysX sweep sorguları (`BoxCast`), başlangıçta temas hâlindeki collider'ı yok sayar.**
  Yüzeye yaslanmış hull (özellikle surf rampası) hiçbir çarpışma bildirmez ve oyuncu
  içinden geçer. Çözüm: süpürmeyi hareket yönünün ~0.5 unit gerisinden başlat, mesafeyi
  aynı kadar artır, dönen `hit.distance`'tan geri çıkar (`PlayerHull.SweepBackoff`).
- Bir `script-execute` çağrısında **sahne kurup aynı çağrıda fizik sorgusu yapma** —
  yeni collider'lar PhysX sahnesine o frame içinde işlenmiyor, sorgular sessizce yanlış
  sonuç veriyor. Kurulum ve ölçüm ayrı çağrılarda olmalı.
- **`EditorSceneManager.OpenScene`, kullanılmayan asset'leri boşaltır.** Sahneden önce
  yüklenmiş bir `ScriptableObject`'i yerel değişkende tutuyorsan sahte-null'a düşer:
  `asset == null` → **true**, ama `ReferenceEquals(asset, null)` → **false** ve managed
  alanları (string, int) hâlâ okunabilir. Yani `map.Label` çalışmaya devam ederken
  `if (map == null) return false;` sessizce devreye girer. Sahne açtıktan **sonra**
  `AssetDatabase.LoadAssetAtPath` ile yeniden yükle.
- **Play mode'da pencere odakta değilken player loop, `runInBackground` kapalıysa İLERLEMEZ.**
  `Time.frameCount` sabit kalır: `Update`, `LateUpdate`, `FixedUpdate` çalışmaz, trigger
  olayları tetiklenmez. Belirtileri yanıltıcıdır — "kamera konumlanmamış" ekran görüntüleri
  ve "teleport çalışmıyor" aslında hep budur.
  `BhopBootstrap` artık `Application.runInBackground = true` yazıyor ve bu **Editor'de de
  geçerli**: ölçüldü, Unity odakta değilken 4,1 saniyede 612 frame ilerledi. Yani MCP'den
  play mode testi yapılabilir — sadece bootstrap'ın çalıştığı (rotasyondaki) bir sahnede.
  Bunun geçerli olmadığı yerlerde (bootstrap'sız test sahneleri) testi frame'e bağlamadan
  sür: fizik için `Physics.simulationMode = SimulationMode.Script` + `Physics.Simulate(dt)`,
  oyun mantığı için bileşenlere `Tick()` metodu koy (`PlayerCheckpoints.Tick`,
  `PlayerRespawnGuard.Tick`, `SourcePlayerMovement.AdvanceTime`).
- Unity edit mode'da `OnEnable`/`OnDisable` **çağrılmaz**. Kendini statik bir listeye kaydeden
  bileşenler (`MapLadder`) editor testlerinde boş liste görür — `[ExecuteAlways]` gerekir.
- **Mirror'ın `NetworkTransform.RpcTeleport`'u ışınlanmayı SAHİBİNE de geri yollar**
  (Mirror kaynağındaki TODO da bunu itiraf ediyor). Sahibi o arada hareket etmiş olduğu için
  echo onu geri çeker; `SourcePlayerMovement.AdoptExternalMove` bunu "dışarıdan taşındı"
  sayıp yeni bir ışınlanma olarak yayınlar → saniyede onlarca kez spawn'a fırlayan sonsuz
  döngü. Hiç hata vermez, sadece oyuncu titrer ve karşı taraf onu spawn'da donmuş görür.
  Çözüm `BhopNetworkTransform`: `OnTeleport` override edilip `IsClientWithAuthority` ise
  yalnızca `ResetState()` çağrılıyor, pozisyon yazılmıyor.

## Mevcut kod

- `Assets/CS16Importer/` — çalışan GoldSrc BSP v30 → Unity importer (geometri, texture,
  lightmap, collider, entity, spawn, teleport). **Yeniden yazma, kullan.**
  Dokümanı: `Assets/CS16Importer/README.md`.
- Import edilmiş haritalar: `Assets/Scenes/CS16/{bhop_minecraft_Dario000, bhop_pasable,
  bhop_ytt_neon_light}.unity`

## Prefab kuralı

Oyuncunun (PlayerController vb.) ve UI'ın **tüm prefab'ları** `Assets/BhopGame/Prefabs/`
altında olmalı — `Player/` ve `UI/` alt klasörleri. Sebep: kullanıcı Claude'u çalıştırmadan,
Editor'den elle değer değiştirebilmek istiyor. Bir şeyi koda gömme; prefab'a serialize
edilebilir alan olarak koy ki Inspector'dan ayarlanabilsin. Runtime'da `AddComponent` ile
oyuncu kurma — prefab'ı instantiate et.

## Assembly kuralı

`CS16Importer`'ın asmdef'i **yok**, Assembly-CSharp içinde derleniyor. `BhopGame`'e de
asmdef verilmedi: verilseydi CS16Importer tiplerini göremezdi (asmdef'li bir assembly
Assembly-CSharp'a referans veremez). Mirror, Steamworks.NET ve FizzySteamworks'ün üçü de
`autoReferenced: true` olduğu için Assembly-CSharp onları zaten görüyor. Derleme süresi
sorun olursa önce CS16Importer'a asmdef vermek gerekir, sonra BhopGame'e.

## Movement notu — airaccelerate doygunluğu

`AirAccelerate()` içinde `accelSpeed = airaccel * wishSpeed * dt`, eklenen hız ise
`min(accelSpeed, 30 - current)`. Klavyede `wishSpeed` her zaman 250 ya da 0 olduğu için
`accelSpeed`, **airaccel ≈ 15.4**'te 30'luk cap'i aşar. Bunun üstündeki her değer aynı
sonucu verir: `sv_airaccelerate 100` ile `150` arasında **ölçülebilir hiçbir fark yoktur**
(ölçüldü: her ikisi de 10 zıplamada 920 u/s). Preset'leri airaccelerate ile ayırmaya
çalışma; gerçek fark `csgo_vanilla`'daki 12 gibi eşiğin altındaki değerlerde ve
`AutoHop` bayrağında ortaya çıkar. Ölçmek için: `Tools → Bhop → Compare Movement Presets`.

## Ağ katmanı (Faz 3)

`Assets/BhopGame/Runtime/Net/` — Mirror 96.11.0, KCP transport, client-auth (spec §4.2).

- `IPlayerStateSync` / `MirrorTransformSync` — replikasyon arayüz arkasında. Oyunun geri
  kalanı `NetworkTransform`'u **doğrudan görmez**; Faz 2'de kendi snapshot interpolation'ımız
  gelince yalnızca bu iki dosya değişecek.
- `BhopNetworkTransform` — `NetworkTransformUnreliable` + yukarıdaki teleport echo düzeltmesi.
- `NetworkPlayer` — yetki kapısı. Aynı prefab hem senin oyuncun hem uzaktakiler için
  kullanılıyor; fark yalnızca `isOwned`. Uzak kopyada girdi/kamera/AudioListener/checkpoint
  kapalı, gövde açık; yerelde tersi.
- `BhopNetworkManager` — spawn çözümü **tek oyunculuyla aynı** `PlayerSpawnService`'ten geçer.
  `TryChangeScene` sunucudaysa `ServerChangeScene` yapar (F1 online'da da çalışır, sadece
  host tetikleyebilir).
- `SteamRuntime` / `SteamLobbyManager` — Steam lobisi + overlay daveti (spec §4.3, Faz 6'dan
  öne alındı). Steamworks.NET'in UPM paketinde hazır `SteamManager` **yok**, init/RunCallbacks/
  Shutdown döngüsü `SteamRuntime`'da.
- Transport `BhopNetworkManager.SelectTransport()` içinde seçilir, **`base.Awake()`'ten önce**
  (Mirror orada `Transport.active`'i okuyor). Auto = Steam varsa FizzySteamworks, yoksa KCP.
  `-bhopTransport steam|direct` ile zorlanır. Batchmode'da ve `direct`'te Steam'e hiç
  dokunulmaz — aynı hesapla iki Steam client'ı açılamayacağı için otomatik test IP kullanır.
- `BhopNetHud` — geçici panel. Butonlara ek olarak **F5** Steam'de oyun kur, **F6** davet et,
  **F7** ayrıl, **F9** paneli gizle. Klavye `Keyboard.current` ile okunuyor: proje yeni Input
  System'e ayarlı (`activeInputHandler: 1`), eski `UnityEngine.Input` bu modda istisna atar.

## Oyuncu ayrımı ve takım spawn'ı

- `PlayerColorPalette` (8 renk) + `PlayerAppearance`. Renk `MaterialPropertyBlock` ile
  veriliyor — `renderer.material` her oyuncu için materyal kopyası üretip batch'i bozardı.
  Renk index'i sunucudan `SyncVar` ile geliyor, herkes aynı rengi görür.
- Slot dağıtımı `numPlayers` ile **yapılmaz**: biri ayrılınca sayı düşer ve yeni gelen,
  hâlâ oyunda olan birinin rengini/base'ini alır. `BhopNetworkManager._slots` en küçük
  boş slotu verir.
- `PlayerSpawnService.ResolveForSlot`: haritada hem T hem CT spawn'ı varsa oyuncular
  sırayla farklı baselere dağıtılır (1. T, 2. CT, 3. T ...), aynı takımdakiler de farklı
  noktalara. Tek takımlı bhop haritalarında kendiliğinden devre dışı kalır — herkes
  parkurun başında başlar. Ölçmek için: `Tools → Bhop → Validate Team Spawns`.
- Harita sırası: **dust2 (lobi) → bhop_minecraft → bhop_pasable → bhop_neon_light → mirage**.
  dust2 Build Settings'te 0. sahne, yani build edilmiş oyun her açılışta oradan başlar.

Prefab'lar: `Prefabs/Player/NetworkPlayer.prefab` (Player.prefab'ın **variant**'ı — movement
ayarları tek yerden değişsin diye) ve `Prefabs/Net/BhopNetworkManager.prefab`
(`BhopBootstrapConfig.NetworkManagerPrefab` buna bakıyor).

Test: `Tools → Bhop → Audit Network Setup` (yapı denetimi, play mode gerekmez) ve
`Build Network Test Scene` + `Build Network Test Player` → `Tools/run-nettest.ps1`
(`NetTestHarness`, `-bhopRole host|client`); ölçüm `%TEMP%\bhop-nettest\out` altına yazılır.

## Doğrulama kuralı

Yeşil log kanıt değildir. Kanıt = ölçülmüş sayı veya ekran görüntüsü. Her fazdan sonra
sahneyi programatik denetle (component sayıları, null referanslar, zone atamaları) ve
sayıları yazdır.

## Kod tabanı haritası

`graphify-out/` altında bilgi grafiği var. Mimari / dosya ilişkisi sorularında önce
`graphify query "<soru>"` çalıştır.

## Faz 10 — silah, dövüş, harita etkileşimi, otomatik importer

Plan: [PLAN-faz10-silah-importer.md](../PLAN-faz10-silah-importer.md)

### Hareket hissi düzeltmeleri (ölçüldü)

- **FOV artık "Hor+"** (`PlayerCamera.HorizontalPlus`). 90° yatay FOV **4:3 için**
  geçerlidir; geniş ekranda dikey açı sabit kalır, yanlara görüş eklenir — CS'in yaptığı.
  Ölçüm (16:9): eski dikey 58,72° / yatay 90°, yeni dikey **73,74°** / yatay **106,26°**
  (+%18,1 görüş). "Oyuncunun boyu CS'e göre uzun" şikâyetinin tek sebebi buydu; hull
  32×72 zaten CS ile birebirdi.
- **`csgo_vanilla` zıplaması 301.993 → 268.3282** (57 → 45 unit), yani CS 1.6 değeri.
  dust2 ve mirage `bhop` preset'i kullanıyordu, ikisi de `csgo_vanilla`'ya alındı.
  bhop haritaları `bhop` preset'inde kaldı — bhop hissi kasıtlı olarak değişmedi.
- **Basamak yumuşatma** (`MoveState.LastStepChange` → `PlayerCamera.StepSmoothSpeed`).
  Ölçüm: 18 unit'lik basamakta `StepMove` tek tick'te (7,8 ms) **17,93 unit** yükseltiyor —
  ışınlanma hissinin kaynağı. Göz aynı miktarda geride bırakılıp 220 u/s ile yetişiyor,
  geçiş **82 ms**. Merdiven, rampa ve inen basamaklar da aynı yoldan geçer.
  Zıplama/düşüş/func_ladder bu hesaba GİRMEZ — orada dikey hareket gerçektir.

### trigger_push (speed boost)

`MapPush` + `IPushProbe` + `MoveState.BaseVelocity`. GoldSrc semantiği: itme hıza
eklenmez, **basevelocity** olarak verilir — hacim içindeyken taşır, çıkınca üstte kalmaz.
Hıza eklemek her tick birikip oyuncuyu haritadan fırlatırdı.
Ölçüm (bhop_ytt_neon_light): 2 hacim, 400 u/s; içeride 400, dışarıda 0; 1 sn'de 97 unit
taşıma; çıkışta kalan hız 0,0. surf_ski_2'de 7 hacim var.

### Harita entity'leri tek yerden bağlanıyor

`MapEntityBinder.BindAll()` — `BSPEntityInfo`'nun classname'ine bakıp bileşen takar:
`func_ladder`→`MapLadder`, `trigger_push`→`MapPush`, `func_breakable`→`MapBreakable`,
`func_door`/`func_door_rotating`→`MapDoor`, `func_button`→`MapButton`.
Yeni entity desteği için **sadece buraya bir satır** eklenir.
`MapEntityBinder.Census()` haritada ne olduğunu sayıyla döker.

Kırılabilirler ateş edilince **anında** yok olur (animasyon yok — kullanıcının isteği).
`Destroy` değil `enabled=false`: round başında `Restore()` ile geri gelebilsinler.

### Silah — çift revolver

`Assets/BhopGame/Runtime/Weapons/`. Ayarların hepsi
`Settings/Weapons/Revolver.asset` içinde (Inspector'dan değiştirilebilir).

- Gövde 25, kafa 75, can 100, şarjör 12, atış aralığı 0,35 sn.
- Yayılım: çömelip **durunca 0°** (dümdüz gider), ayakta az, koşarken orta,
  havada (bhop) en fazla ama tavanlı. Nişangah bu değerle açılıp kapanır.
- Sunucu yetkili: client "şuradan şu yöne baktım" der, isabeti sunucu kendi
  raycast'iyle bulur. Ağ yokken (tek başına Play) aynı iş yerelde yapılır.
- `TraceIgnoringSelf`: kamera kendi hull'umuzun içinde olduğu için düz bir Raycast
  her zaman **önce kendi hitbox'ımızı** bulurdu. Kendi çocuklarımız atlanıyor.
- Hitbox'lar temel `Player.prefab`'ta (kafa y=63 22×18×22, gövde y=27 32×54×32),
  Player katmanında — movement bu katmanı zaten yok sayıyor.
- `RevolverAnimator` kemikleri **koddan** sürer (AnimationClip yok), böylece her süre
  ve açı Inspector'dan ayarlanabiliyor. Rig'de 5 hazne var (bullet1..bullet5),
  silindir adımı 72°. Reload: kır → mermileri dök → tek tek tak → kapat + silindir
  turu → elde spin.

**Prefab ayrımı (önemli):** `PlayerHealth` ve `DualRevolver` birer `NetworkBehaviour`,
`NetworkIdentity` isterler — o da yalnızca **`NetworkPlayer.prefab`** variant'ında var.
Temel `Player.prefab`'a konursa Unity her kayıtta "requires a NetworkIdentity" hatası
verir. Bu yüzden: **görsel/fiziksel her şey temel prefab'ta, ağ mantığı variant'ta.**

### Otomatik harita importer

`Tools → Bhop → Haritalar → Tum Haritalari Otomatik Kur` (`AutoMapImporter`).
Arşivi açar → .bsp bulur → sürümü okur → **Scale=1 ile** import eder → `MapDefinition`
yazar → Build Settings'e ve `MapRotation`'a ekler → sayıyla raporlar.

- **Scale=1 zorunlu.** `BspImportOptions.Scale` varsayılanı 0,0254'tür; surf_ski_2'nin
  "çok küçük" görünmesinin sebebi buydu. Yeniden import sonrası: 10277 üçgen,
  47 materyal, 9 T + 9 CT spawn, 6 merdiven, 7 itme, 3 kırılabilir, 2 kapı, 1 düğme.
- `.zip` kendiliğinden açılır. **`.rar` için 7-Zip kurulu olmalı** — Windows'ta rar
  açan yerleşik araç yok, kuruluysa otomatik bulunur.
- .bsp'ler **isme göre** tekilleştirilir; aynı harita hem `cstrike/maps` hem
  `_extracted/` altında olabiliyor.
- **CS:Source haritaları çalışmaz**: `de_forest`, `de_vegas_css`, `de_thematrix_11`,
  `de_survivor_css` → hepsi **BSP v20 (VBSP)**. Mevcut importer GoldSrc **v30** okur.
  Farklı lump yapısı, LZMA sıkıştırma, VTF/VMT texture, MDL prop, displacement.
  Şu an temiz şekilde tespit edilip atlanıyor.

### dust2 skybox

Import sırasında 6 yüzlü skybox eşlenemeyip **gradient**'e düşmüştü. Dokular projede
zaten vardı (`Maps/cstrike/gfx/env/csgo_dust*.tga`); 6/6 yüz bağlanıp
`Skybox/6 Sided` materyali kuruldu, `wrapMode=Clamp` (yoksa dikişler görünür).

### UI

- Sol üstteki lobi paneli artık **varsayılan gizli**, F9 açar/kapatır.
- **TAB** → skor tablosu: oyuncular, renk kutucukları, öldürme/ölüm.
- Nisangah dinamik (yayılımla açılır), sol altta can, sağ altta mermi.
- Post-processing: bloom 0,55 / motion blur 0,22 / vignette 0,22 / ACES tonemap.
  Motion blur bilerek düşük — bhop'ta okunabilirlik hızdan önemli.

## Faz 10 — ikinci tur düzeltmeler

### Yeni ortam tuzakları

- **`RenderSettings`'i koddan değiştirmek sahneyi kirli işaretlemez.** `SaveOpenScenes()`
  yalnızca kirli sahneleri yazar, dolayısıyla skybox ataması Editor'de doğru görünüp
  oyunda eski hâlinde kalır. `EditorSceneManager.MarkSceneDirty(scene)` + `SaveScene(scene)`
  şart. (dust2 gökyüzü iki kez "düzeldi" sanıldı, ikisinde de diske yazılmamıştı.)
- **Bir prefab kaydedildikten sonra C# tarafındaki alan varsayılanını değiştirmek
  serileştirilmiş değeri DEĞİŞTİRMEZ.** Yeni varsayılan sadece o alanı hiç içermeyen
  nesnelere uygulanır. Kurulum aracı bu tür değerleri (silah açısı, ölçek, eksenler)
  **açıkça yazmalı** — yoksa "kodu değiştirdim ama oyunda aynı" durumu oluşur.
- **`BhopBootstrap` yalnızca AÇILIŞ sahnesinde çalışır** (`RuntimeInitializeOnLoadMethod`)
  ve rotasyonda olmayan sahnelerde erken döner. Ana menü rotasyonda olmadığı için
  menüden haritaya geçince `MapFlowController` yoktu → oyuncu spawn olmuyordu.
  Çözüm: `BhopBootstrap.EnsureReady()` — sahne yüklemeden **önce** çağrılır.

### Silah modeli notları (ölçüldü)

Model yerel uzayda **düz**: bounds 0,423 × 0,419 × **0,043**. Yani namlu X ekseninde,
Z ekseni silahın kalınlığı. Bundan çıkanlar:

- Namlu modelin **-X**'ine bakıyor → ileri çevirmek için `RestEuler = (0, 90, 0)`.
- Silindir **kendi ekseni** = X (`CylinderAxis`). Z verilirse silindir takla atıyor gibi döner.
- Kırılma menteşesi namluya dik olmalı = **Z** (`BreakOpenAxis`) → namlunun önü aşağı iner.
- Silindirin yana savrulması = **Y** (`CylinderSwingAxis`).
- Namlu ucu (mermi izinin çıktığı yer): yerel `(-0.23, 0.09, 0)`.
- Rig'de **5 hazne** var (bullet1..bullet5), 6 değil. Şarjör 5+5 = **10**,
  silindir adımı **72°**. `WeaponConfig.MagazineSize` bunu belirler.

### Kontroller

- **Sol tık = sol revolver, sağ tık = sağ revolver.** İkisi bağımsız: ayrı mermi,
  ayrı atış bekleme süresi, aynı anda ateşlenebilir. Mermi izi de o elin namlusundan çıkar.
- **R** doldurur (silahlı haritalarda), **E** kapı/düğme, **TAB** skor tablosu,
  **F9** lobi paneli, **ESC** duraklatma menüsü.

### Menü (Faz 9)

`Assets/Scenes/MainMenu.unity` — Build Settings'te **0. sahne**, oyun buradan açılır.
`MainMenuUI` (OYNA / OYUN KUR / ARKADASA KATIL / AYARLAR / ÇIKIŞ),
`PauseMenuUI` (ESC), `GameSettings` (PlayerPrefs: hassasiyet, FOV, ses).
ESC menüsü **oyunu durdurmaz** — çevrimiçi oyunda tek kişinin zamanı durdurması anlamsız.

### Gökyüzü

`Tools → Bhop → Haritalar → Gokyuzlerini Duzelt` (`SkyboxFixer`). Her haritanın
worldspawn'daki `skyname` anahtarını okuyup `gfx/env/<skyname>{ft,bk,lf,rt,up,dn}.tga`
dosyalarından 6 yüzlü materyal kurar. Ölçülen durum:

| harita | skyname | sonuç |
|---|---|---|
| dust2 | `trainyard` | dokular YOK → `csgo_dust` kullanıldı |
| mirage | `csgo_dust` | kendi gökyüzü |
| bhop_pasable | `jhnebula3` | kendi gökyüzü |
| surf_ski_2 | `office` | dokular YOK → `csgo_dust` kullanıldı |
| bhop_minecraft, neon | (yok) | gradient |

Eksik setleri tamamlamak için ilgili 6 `.tga`'yı `Assets/Maps/cstrike/gfx/env/`
içine koymak yeterli; araç tekrar çalıştırılınca kendiliğinden bağlar.

### Arşiv açma

`.rar` için sırayla **WinRAR'ın UnRAR.exe**'si, WinRAR.exe, sonra 7-Zip aranır.
Her birinin komut sözdizimi farklı (`RarArguments`), karıştırılırsa arşiv sessizce açılmaz.

## Faz 10 — üçüncü tur: silah rig'i ölçüldü

### Kemik eksenleri TAHMİN EDİLMEZ, ÖLÇÜLÜR

Model Blender'dan geldiği için kemikler döndürülmüş durumda. `cylinder` kemiği 90°
dönük, dolayısıyla silindirin gerçek dönme ekseni **kemik yerelinde -Y**.
İki tur boyunca X ve Z denendi, ikisinde de silindir kendi etrafında değil silahın
etrafında savruldu.

**Kesin test** (`ChamberTest`): silindiri bir adım (360/hazne) döndür, her merminin
komşu haznenin eski konumuna ne kadar yaklaştığını ölç. Doğru eksende hata sıfıra iner:

| eksen | mermi başına hata |
|---|---|
| **-Y** | **0,01 unit** ✅ |
| X | 1,81 unit |
| Z | 1,85 unit |

Ölçülen tüm eksenler (kemik yerelinde):
- silindirin dönmesi → **-Y**
- horoz, tetik, kırılma menteşesi, elde çevirme → **Z** (silahın düzlemi XY)
- silindirin yana savrulması → **Y**
- namlu ucu → yerel `(-0.23, 0.09, 0)`

### Silah yerleşimi artık PREFAB'dan

`WeaponView` silahın konum/dönüş/**ölçeğini** artık her karede ezmiyor. Awake'te
prefab'daki transform "dinlenme pozu" olarak okunuyor; geri tepme ve salınım bunun
**üzerine** ekleniyor. `localScale`'e hiç dokunulmuyor.

Yani `Player.prefab → Camera → Weapons → RevolverLeft / RevolverRight` nesnelerini
Inspector'dan nasıl ayarlarsan oyunda aynen öyle görünür. Kurulum aracı sadece
**yeni** silah oluştururken varsayılan verir; mevcut olana dokunmaz.
Varsayılana dönmek için: `Tools → Bhop → Dovus Sistemini Kur (silah yerlesimini sifirla)`.

### Antrenman kuklaları

`TargetDummy` + `IDamageable`. Silah artık "kime vurdum" diye düşünmüyor — oyuncu da
kukla da aynı arayüzü uyguluyor, `PlayerHitbox.Target` hangisiyse ona gidiyor.
Kuklalar **tamamen yerel** (ağ yok): antrenman hedefi için doğrusu bu.

`Tools → Bhop → Dust2'ye Kukla Koy` — dust2 CT tarafına 6 kukla koyar. Kuklalar
CT spawn noktalarının üzerine kuruluyor; hesaplanmış bir hatta dizmek denendi ama
noktaların bir kısmı duvarın içine düşüyordu. Ölçüldü: gövde 25 → can 75,
kafa 75 → can 0 ve devriliyor, 3 sn sonra kalkıyor.

### Nişangah ve isabet işareti

RDR2/GTA5 tarzı: ince beyaz çizgiler + arkalarında koyu gölge (tek renkli nişangah
açık zeminde kayboluyor). Yayılımla açılıp kapanıyor.

İsabet çarpısı: gövdeden **beyaz**, kafadan **kırmızı**, sönerek kayboluyor.
Sunucunun onayı **beklenmiyor** — yerel raycast ne dediyse o. 100 ms sonra gelen bir
isabet işareti oyunu lastikli hissettirir.

## Faz 10 — dördüncü tur

### `_currentIndex = -1` + `Wrap` = son harita (sessiz hata)

`MapFlowController._currentIndex` başlangıçta **-1**. `MapRotation.Wrap(-1)` ise
`((-1 % 6) + 6) % 6 = 5` döndürüyor, yani **listenin son haritası**. Sonuçları:

- `CurrentMap` menüdeyken "surf_ski_2 oynuyoruz" diyordu.
- Taze bir controller'da `Previous()` ilk basışta listenin sonuna atlıyordu.

Düzeltildi: `CurrentMap` index &lt; 0 iken **null** döner (`InRotationScene` bunu söyler),
`Next()`/`Previous()` -1'i "ilk haritadan başla" olarak yorumlar.

### F1/F3 ana menüde de çalışıyordu

`MapFlowController` `DontDestroyOnLoad` ve artık `EnsureReady()` ile menüde de
kuruluyor. Menüdeyken F1/F3'e basmak sessizce bir harita yükleyip oyuncuyu menüden
atıyordu. Artık `InRotationScene` false iken tuşlar hiç dinlenmiyor.

**Steam lobisinin "çalışmama" sebebi buydu**: lobi gerçekten kuruluyordu
(ölçüldü: lobi ID, host+client aktif, oyuncu doğdu) ama harita altından kayıyordu
ve menüdeki durum mesajı sahne değişince kaybolduğu için hiçbir geri bildirim yoktu.

Doğrulandı: menü → OYUN KUR → sahne `css_dust2se_go`, MapFlow index **0**,
server+client açık, 1 bağlantı, lobi ID `109775242457778344`, oyuncu T spawn'ında,
6 kukla ayakta.

### Lobi durumu artık oyun içinde görünüyor

`CombatHud` `SteamLobbyManager.StatusChanged`'e abone; lobi açılınca ekranın üstünde
birkaç saniye "lobi açık (ID) — arkadaşlarını davet edebilirsin" yazıyor.

### Nişangah rengi (yine aynı tuzak)

Prefab'da yeşil olarak serileştirilmişti; koddaki varsayılanı beyaza çevirmek
hiçbir şey yapmadı. `CombatSetup` artık nişangah renklerini **açıkça yazıyor**.
Diskten doğrulandı: `RGBA(1, 1, 1, 0.92)`.

## Faz 10 — beşinci tur: animasyon ağırlığı

### Mermiler yukarı düşüyordu

Sabit bir **yerel** eksen (`Vector3.up`) boyunca atılıyorlardı. Reload'da silah
namlusu aşağı çevrildiği için o yerel eksen dünyada **yukarıyı** gösteriyordu.

Düzeltme: düşme yönü her karede dünya aşağısından hesaplanıyor —
`parent.InverseTransformDirection(Vector3.down)`. Silah nasıl dönerse dönsün
mermiler gerçekten aşağı düşer. Üstüne t² ivmelenme (yerçekimi) ve hafif yana dağılma.

Ölçüldü (dünya Y, düşüş):

| k | düşüş |
|---|---|
| 0,2 | +2,5 (hazneden sıyrılma) |
| 0,4 | −3,4 |
| 0,6 | −17,7 |
| 0,8 | −37,6 |
| 1,0 | −63,3 unit |

**Ölçek tuzağı:** kemik zincirinde ölçek çarpılıyor — 1 yerel birim ≈ **635 dünya
unit'i**. `BulletDropDistance = 0.9` verildiğinde mermiler 572 unit (≈14 metre)
aşağı uçuyordu. Doğrusu **0.11** (~63 unit).

### "Banana shooter" hissi nereden geliyordu

Ağırlık hissi **açının büyüklüğünden değil, dönüşün süresinden** gelir. Büyük açı +
hızlı geri dönüş = çizgi film. Değişenler:

| | önce | sonra |
|---|---|---|
| geri tepme (yukarı) | 55° | **30°** |
| geri tepme (geri) | 14 | **11** |
| yana savrulma | 14° | **7°** |
| sönüm | doğrusal (`MoveTowards`) | **üssel** (önce hızlı, sonra ağır ağır oturur) |
| ateş animasyonu | 0,18 sn | **0,26 sn** |
| horoz açısı | 42° | **26°** |
| reload toplam | 2,60 sn | **4,00 sn** |
| elde dönme | 2 tur | **1 tur**, sonda yavaşlayarak |

Horoz artık "zıp-zıp" gitmiyor: yavaşlayarak kurulur (`EaseOut`), bir an kurulu
kalır, sonra tek hamlede çarpar (`EaseIn`). Mermiler hazneye otururken de yavaşlar.

## Silah pivot yapısı — eksenlerle boğuşmayı bitiren şey

Model Blender'dan dönük geliyor (namlu kendi **-X**'ine bakıyor). Her yeni özellikte
"hangi eksen?" diye tahmin etmek üç tur boyunca hata üretti: silindir yanlış eksende
döndü, mermiler yukarı düştü, sonra namludan çıkıp silahın içinden geçti.

Çözüm: prefab'da **kanonik bir pivot**.

```
Camera
  Weapons                (WeaponView)
    RevolverLeft         <- PIVOT: +Z = namlu yönü, +Y yukarı, +X sağa
      Model              <- FBX; modelin dönüklüğünü düzelten (0,90,0) SADECE burada
      Muzzle             <- pivotun +Z'sinde, namlunun ucunda
```

Kazanç:
- Geri tepme, sallanma, ışın yönü artık düz `Vector3.forward/up/right` ile yazılıyor.
- Silah boyutu/konumu **pivottan** ayarlanıyor — kullanıcı Inspector'da tek nesneyle
  uğraşıyor, modelin iç dönüşüne dokunmadan.
- Modelin dönüklüğü tek bir yerde; model değişirse orayı düzeltmek yetiyor.

### Yön hesapları sabit eksenden çıkarıldı

Mermilerin hazneden çıkış yönü artık **namludan silindire doğru** olan gerçek dünya
yönünden hesaplanıyor (`RevolverAnimator.WorldEjectDirection`), sabit bir yerel
eksenden değil. Düşme yönü de her karede dünya aşağısından alınıyor.

Doğrulandı (sol silah, eject boyunca):

| k | namluya uzaklık | dünya Y değişimi |
|---|---|---|
| 0,2 | 39,8 | −4,1 |
| 0,6 | 53,2 | −27,5 |
| 1,0 | **87,9** | **−73,1** |

Uzaklık artıyor → mermi **arkadan** çıkıyor. Y hızlanarak azalıyor → gerçekten düşüyor.

**Kural:** bu rig'de bir parçayı döndürmen gerekiyorsa ekseni tahmin etme —
ya pivot uzayında çalış, ya da yönü sahnedeki iki noktadan (ör. namlu ve silindir)
hesapla. Kemik-yerel eksen sabitleri sadece kemiğin KENDI dönüşü için kullanılıyor
ve onlar da ölçülerek bulundu (silindir -Y, horoz/tetik/kırılma Z).

## Faz 11 — deathmatch, hareket düzeltmeleri, dağıtılabilir build

Plan: [PLAN-faz11-deathmatch.md](../PLAN-faz11-deathmatch.md)

### Kurulum araçları kullanıcının prefab ayarını EZMEZ (altın kural)

`CombatSetup.BuildWeaponRig()` her çalıştığında `holder.localPosition = Vector3.zero`
yazıyordu. Kullanıcı `Camera → Weapons` nesnesini **Y=5, Z=15** yapmıştı; araç her
seferinde sıfırlıyordu ve "prefabı ben değiştirdiysem kalsın öyle" şikâyeti bundandı.

Artık **yalnızca yeni oluşturulan** nesneye varsayılan yazılıyor (`Weapons`, `Muzzle`);
var olanın transform'una hiç dokunulmuyor. Varsayılana dönmek için
`Tools → Bhop → Dovus Sistemini Kur (silah yerlesimini sifirla)`.
Diskten doğrulandı: `Player.prefab → Camera → Weapons = (0, 5, 15)`, variant da aynı.

### Surf / slope — ÖLÇÜLDÜ, kod doğruydu, eşik meselesiydi

`Tools → Bhop → Surf Rampalarini Olc` (`SurfTestRunner`). 40°–65° arası 8 rampa,
surf preset'i, her rampada 4 sn (512 tick):

| açı | normal.y | zemin sayılıyor? | pasif kayma | strafe sonrası | kazanç |
|---|---|---|---|---|---|
| 40 | 0,766 | **EVET** | 0,0 | 250,0 | **0,0** |
| 44 | 0,719 | **EVET** | 0,0 | 250,0 | **0,0** |
| 45 | 0,707 | **EVET** | 0,0 | 250,0 | **0,0** |
| 46 | 0,695 | hayır | 2457,9 | 2670,2 | +2420,2 |
| 50 | 0,643 | hayır | 2584,1 | 2783,6 | +2533,6 |
| 55 | 0,574 | hayır | 2740,0 | 2923,9 | +2673,9 |
| 60 | 0,500 | hayır | 2866,5 | 3019,8 | +2769,8 |
| 65 | 0,423 | hayır | 2985,6 | 3083,6 | +2833,6 |

Sonuç: `MovementTick` **doğru**. Tek belirleyici `GroundNormalThreshold` (0,7 = 45,57°).
Eşiğin üstünde kalan rampa "yürünebilir zemin" sayılıp `WalkMove` + friction'a giriyor,
oyuncu **duruyor** — "yukarı bakınca karakter direkt duruyor" şikâyetinin tamamı bu.
Eşiğin altında surf kusursuz çalışıyor.

`surf` preset'inin eşiği **0,7 → 0,75** yapıldı (41,41°'ye kadar rampalar surf edilebilir).
`csgo_vanilla` ve `bhop` 0,7'de bırakıldı — dust2/mirage'daki gerçek eğimler yürünebilir kalmalı.

**Bakış açısı hiçbir rolü yok:** `MoveInput.ForwardDir` yalnızca yaw'dan üretiliyor
(Source `PM_AirMove`'daki `forward[2]=0` ile birebir). Yukarı bakmak `wishDir`'i değiştirmez.

### İki yeni ortam tuzağı (ikisi de sessiz, ikisi de bu fazda ısırdı)

- **`Physics.SyncTransforms()` çağırmayan bir edit-mode ölçümü sessizce ıskalar.**
  Sahne yeni kurulduysa PhysX collider'ların döndürülmüş hâlini henüz görmez.
  İlk surf ölçümü bu yüzden **tam serbest düşüş** verdi (4 sn'de 3200 u/s, 6400 unit
  düşüş — `g·t` ve `½g·t²` ile birebir) ve "surf hiç çalışmıyor" gibi göründü.
- **Rampaya yaslanmış hull'da `BoxCast` boş döner.** Hull kutusu rampaya *yandan*
  girer (yokuş yukarı köşe içeride kalır), PhysX bunu "initial overlap" sayar.
  `SweepBackoff = 0,5` bunu çözmez — o yalnızca hareket yönündeki teması çözer.
  Ölçüldü: gömülü başlangıçta `BoxCast=False`, `CheckBox=True`; `Depenetrate()`
  hull'u normal boyunca dışarı itiyor (dY 4,9–6,0, dX 4,7–10,5) ve bir tick sonra
  `Grounded`/`GroundNormal` doğru çıkıyor. Yani **`Depenetrate` bu durumu kurtarıyor**,
  ama ölçüm yaparken spawn'ı yüzeyden ≥80 unit uzağa koymak gerekir; yoksa ölçülen şey
  surf değil depenetration olur.

### trigger_push artık FIRLATIYOR

`MapPush.PushMode`: **`Launch` (varsayılan)** hıza bir kez eklenir ve **üstte kalır**;
`Carry` eski GoldSrc basevelocity davranışı (konveyör). `LaunchMultiplier` (varsayılan 2)
haritanın kendi `speed` değerini çarpar. Aynı hacim `LaunchRetriggerDelay` (0,35 sn)
boyunca tekrar tetiklenmez — yoksa her tick impuls eklenip oyuncu haritadan çıkardı.

Ölçüldü (speed 400, çarpan 2 → impuls 800 u/s):

| senaryo | girmeden önce | hacim içi en yüksek | çıkarken | çıktıktan 1 sn sonra | kalan kazanç |
|---|---|---|---|---|---|
| bhop (space basılı) | 36,0 | 836,0 | 836,0 | **836,0** | **+800,0** |
| yerde koşarak | 250,0 | 1050,0 | 250,0 | 250,0 | +0,0 |

Yerdeki satır **hata değil**: yerde `Accelerate` + friction hızı `RunSpeed`'e (250) geri
çeker — Source'un kendi davranışı. Fırlatma pedleri havada/bhop'larken işe yarar.

### Zıplama / iniş kamera sallanması

`SourcePlayerMovement.JumpedLastFrame` ve `LandingImpactLastFrame` →
`PlayerCamera.UpdateJumpBob()`. Basamak yumuşatmasından **ayrı kanal**: orada amaç
gerçek olmayan bir ışınlanmayı gizlemek, burada gerçek olan bir hareketi hissettirmek.
Sönüm kritik sönümlü yay (`JumpKick`, `LandDip`, `LandDipReferenceSpeed`, `BobRecovery`
— hepsi Inspector'da). İniş çökmesi düşüş hızıyla ölçekleniyor ve tavanlı.

### Can yenilenmesi ve T ile sıkışmadan kurtulma

- `PlayerHealth.RegenDelaySeconds` (5) / `RegenPerSecond` (10). Sunucu yetkili.
  `Regenerating` **SyncVar değil** — client canın *artmasından* anlıyor; saniyede
  onlarca kez değişen bir bool'u ağa koymak boşuna trafik olurdu.
- **T** = `PlayerStuckRespawn`. Ağda `CmdRequestUnstuck()` ile sunucudan spawn ister
  (konum yetkisi sunucuda kalır), tek başına Play'de aynı işi yerelde yapar.
  **Ölüm sayılmaz** (`Deaths` artmaz) ve spawn koruması yeniden başlamaz — istismar yok.
  R doldurma olarak kaldı.

### surf_ski_2 kaldırıldı

İçe aktarılmış Unity varlıkları silindi (**122 → 8 dosya**; kalan 8'i kaynak `.bsp`/`.zip`).
Kaynak arşiv **silinmedi** — geri dönüşü yok; bunun yerine
`AutoMapImporter.ExcludedMaps` listesine kondu, yani otomatik importer bir daha
içeri almaz. Listeden çıkarılırsa harita geri gelir.

### Sahne sırası (deathmatch'e göre)

**MainMenu (0) → css_dust2se_go → de_mirage_cs2 → bhop_minecraft_Dario000 →
bhop_pasable → bhop_ytt_neon_light.** Silahlı haritalar başa alındı.
`MovementTest` listede ama **enabled: 0** — editor testleri sahneyi yoldan açıyor,
build'e girmesi gerekmiyor.

### Free-for-all deathmatch

`MapDefinition.GameMode`: **`Parkour`** (bhop haritaları — silah yok, herkes parkurun
başında) / **`Deathmatch`** (dust2, mirage — FFA). `Tools → Bhop → Harita Modlarini Ayarla`
yazar. Ölçüldü: 5 harita → 2 Deathmatch, 3 Parkour.

**FFA spawn:** deathmatch'te takım yolu hiç çalışmıyor (`UseTeamSpawns` okunmuyor bile).
Tüm spawn noktaları tek havuz; seçilen nokta *en yakın rakip mesafesi en büyük* olan.
Ortalama değil **minimum** kullanılıyor — bir köşe herkese uzak ama bir kişiye bitişik olabilir.

Ölçüldü (`Tools → Bhop → FFA Spawn Dagilimini Olc`, 8 oyuncu, en kısa ikili mesafe):

| harita | spawn noktası | FFA | eski takım dağıtımı |
|---|---|---|---|
| dust2 | 32 | **225 unit** | 95 unit |
| mirage | 32 | **183 unit** | 91 unit |

Yeniden doğuş da (`PlayerHealth.TryPickRandomSpawn`) deathmatch'te aynı dağıtımdan
geçiyor — saf rastgele doğuş rakibin dibine düşürebiliyordu.

**Kill feed** (`KillFeed` + `KillFeedUI`, sağ üst): sunucu `RpcKilled` ile açıkça
bildiriyor. `KillFeed` bir yedek olarak `Kills`/`Deaths` SyncVar deltasını da izleyebiliyor
ama ilk açık bildirimde bu kendiliğinden kapanıyor (`ExplicitMode`) — çift satır yazılmaz.
SyncVar tahmini tek başına bırakılsaydı aynı pakette gelen iki ölümde katil/kurban
eşleşmesi ters düşebilirdi.

### Dağıtılabilir build

`Tools → Bhop → Build Al (C:\bhopgamedata)` (`GameBuilder`). Hedef klasörü **silmez**,
üzerine yazar ve kaç dosyanın ezileceğini önce raporlar.

Ölçüldü (2026-08-23): `result=Succeeded`, 6 sahne, **0 hata / 0 uyarı**, 9,9 sn,
`bhop.exe` 0,64 MB, `UnityPlayer.dll` 35,22 MB, `steam_appid.txt` 3 byte = `480`,
`steam_api64.dll` 0,30 MB (Unity kendisi kopyalamış), `OKU-BENI.txt` 882 byte,
klasör toplamı **268 dosya / 186,2 MB**.

Unity'nin bıraktığı `*_BurstDebugInformation_DoNotShip` klasörü (1 dosya, 0,6 MB)
elle silindi — adı gereği dağıtılmamalı. Build tekrarlanırsa yeniden oluşur.

Arkadaşın klasörü alıp Steam → Oyun Ekle → **Steam dışı bir oyun ekle** → `bhop.exe`
demesi yeterli; oyun Steam kütüphanesinden başlatılmalı (masaüstü kısayolundan değil),
yoksa overlay ve davet çalışmaz.

## Faz 11 — altıncı tur: online sistemi

### Hayalet oyuncu — tek hata, altı belirti

`BhopBootstrapConfig.PlayerPrefab` = **`NetworkPlayer.prefab`**, yani `NetworkIdentity`'si
olan variant. `MapFlowController.ReleaseOfflinePlayer()` ise hayaleti
"`NetworkIdentity`'si var mı" diye ayırt etmeye çalışıyordu → çevrimdışı spawn edilen
oyuncu da bu testi geçiyor, **silinmiyordu**.

Sonuç: host başlayınca sahnede biri hayalet biri gerçek **iki oyuncu**. İkisi de
`Keyboard.current` okuyor. Belirtileri:

| belirti | sebebi |
|---|---|
| "görünmez bir kopyam var, sadece silahları görünüyor" | hayalet kendini yerel sanıp `HideOwnVisual` ile gövdesini gizliyor |
| "ne yaparsam aynısını yapıyor, paralel hareket ediyor" | ikisi de aynı klavyeyi okuyor |
| "sol tık yapınca o da ateş ediyor" | aynı |
| "isabet işareti ben vurunca değil o vurunca çıkıyor" | hayalet `NetworkPlayer.Local`'i önce kapıyor, `CombatHud` ona bağlanıyor |
| "can barı yok" | HUD ölü/yanlış oyuncuya bakıyor |

Doğru ölçüt **"ağ tarafından spawn edildi mi"** = `identity.netId != 0`.
`NetworkPlayer.Update` içinde ikinci bir savunma hattı da var: ağ açıldığında
`netId == 0` olan çevrimdışı sahip kendini yok ediyor.

Ölçüldü (dust2, play mode): `PlayerController = 1`, `CombatMode = True`,
`NetworkPlayer.Local` gerçek oyuncu, `CombatHud = 1`, aktif kamera 1.

### Client haritayı hiç kurmuyordu

Host haritayı **düz `SceneManager.LoadScene` ile** yükleyip sonra sunucuyu başlatıyordu.
Mirror'ın `networkSceneName`'i hiç kurulmadığı için sonradan katılan client'a hangi
haritada olunduğu **söylenmiyordu**. Belirtileri:

- Client "sunucuya bağlanılıyor"da asılı kalıyor, ancak host harita değiştirince
  (`ServerChangeScene` çalışınca) içeri girebiliyor.
- Girince haritası hiç kurulmadığı için: HUD yok, merdivenler çalışmıyor, harita
  entity'leri bağlanmamış.

Düzeltme: `HostLobby(targetScene)` → önce `StartHost()`, sonra `ServerChangeScene`.
Ayrıca `BhopNetworkManager.OnClientSceneChanged()` → `MapFlowController.BootstrapCurrentScene()`.

### Client hiçbir haritada ateş edemiyordu

`PlayerController.CombatMode` prefab'da **`0`** ve `MapFlowController.AdoptPlayer()`
`ApplyCombatMode`'u **hiç çağırmıyordu**. Ağ oyuncusu sahne kurulduktan *sonra*
doğduğu için `SetUpScene`'deki çağrı `_player == null` iken boşa gidiyordu.
Yani client'ta silah kapısı hiç açılmıyor (ateş edilemiyor) ve bhop haritasında
kapanmıyordu (silah görünüyor) — **aynı eksik satırın iki yüzü**.

### Bağlantı kopması artık ele alınıyor

`BhopNetworkManager`'da `OnClientDisconnect` / `OnStopClient` **hiç yoktu**: sunucu
kapanınca client olduğu yerde kalakalıyordu. Artık `ReturnToMainMenu()` çalışıyor,
`MapFlowController.ResetForDisconnect()` HUD bağlantısını kesiyor.
`SteamLobbyManager.Leave()` durumu tam sıfırlıyor — ayrıldıktan sonra ikinci bir
lobiye girilebilmesi için.

### Çömelme replike ediliyor

`NetworkTransform` yalnızca konum/dönüş taşır, hull boyutunu taşımaz — karşı taraf
çömelen oyuncuyu hep ayakta görüyordu. `NetworkPlayer.Ducking` `SyncVar` oldu;
sahibi **yalnızca durum değiştiğinde** `CmdSetDucking` yolluyor (ek trafik ≈ 0).
Gövde ölçüldü: `Visual` = konum (0, 36, 0), ölçek (32, 72, 32) — birim küp, ayaklar
kökte. Çömelince yükseklik 72 → 54 ve merkez 36 → 27, **aynı oranda**.

### Decal'lar

`Tools → Bhop → Isabet Izlerini Kur (kursun deligi + kan)` (`DecalSetup`).

- **Kurşun deliği artık tam siyah**: renk `(0.05, 0.05, 0.06)` → `(0, 0, 0)`,
  kenar sönmesi 0.55 → 0.72 (daha dolgun). Ortalama alfa **0,064**, çap 6 unit.
- **Kan izi yeni** (`BloodSplat`): `(0.42, 0.02, 0.02)`, merkez leke + 14 damla,
  ortalama alfa **0,046**, çap 11 unit, her isabette rastgele döndürülüp ölçekleniyor.
- Oyuncuya isabette **duvar deliği değil kan** çıkıyor — `RpcShotFired` artık
  `hitPlayer` bayrağı taşıyor, yani uzak client'lar da doğrusunu çiziyor.

Decal'lar `NetworkPlayer.prefab`'a bağlı (`DualRevolver` yalnızca orada — prefab
ayrımı kuralı).

### Oyuncular birbirini vuramıyordu — hareket hull'u ışını yiyordu

`Player.prefab` kökündeki hareket hull'u (`BoxCollider` 32×72×32, merkez (0,36,0),
**Player katmanında**, trigger değil) her iki hitbox'ı da tamamen içine alıyor
(kafa 22 geniş, hull 32 geniş). `DualRevolver.HitMask = -1` bu katmanı içerdiği için
ışın **her zaman önce hull'a** çarpıyordu; hull'un üzerinde `PlayerHitbox` olmadığı için
`GetComponentInParent<PlayerHitbox>()` **null** dönüyor, kod "duvara çarptı" sayıyordu.
Sonuç: ne hasar, ne isabet işareti, ne kafa/gövde ayrımı.

Çözüm: `DualRevolver.IsMovementHull()` — atış raycast'i hull'u atlıyor.
Çarpışma için hull açık kalıyor. Yan etki (CS'e benzer, kabul edildi): omuz hizasında
(y 54–72, |x| > 11) dar bir boşluk var, oradan geçen mermi ıskalıyor.

**Ölçüldü** (dust2 play mode, kuklalara gerçek raycast):

| bölge | çarpan collider | hasar | can |
|---|---|---|---|
| gövde | `BodyHitbox` | 25 | 100 → **75** |
| kafa | `HeadHitbox` | 75 | 100 → **25** |

14 hitbox'ın **14'ü** `Target`'ını çözüyor. `NetVisibilityAudit`'in edit mode'da verdiği
"Target YOK" uyarısı **yanlış alarm** — `Target` `Awake`'te çözülüyor, prefab okumasında
görünmüyor.

### Çömelince hitbox da küçülüyor

`PlayerHitbox.ApplyDuckToHierarchy(root, ducking)` — `NetworkPlayer.ApplyDuckVisual`
çağırıyor. Oran 0,75 (54/72). Ölçüldü: kafa `22×18×22 @ y=63` → `22×13,5×22 @ y=47,25`
(tepe **54,0** = tam çömelmiş hull yüksekliği), gövde `32×54×32 @ y=27` →
`32×40,5×32 @ y=20,25`. Yoksa çömelen oyuncunun kafası ayakta hizasında vurulabiliyordu.

### Deathmatch'te checkpoint ışınlaması kapatıldı

`PlayerRespawnGuard` kural 2: "son checkpoint'in 192 unit altında, yerde ve yavaşsan
1,2 sn sonra geri gönder". Parkurda doğru, **dust2/mirage'da felaket**: yüksek bir yerden
inip nişan alırken bekleyen oyuncu kendiliğinden yukarı ışınlanıyordu — "bir anda geri
ışınlanıyorum" şikâyetinin sebebi. `ApplyCombatMode` artık deathmatch'te
`PlayerCheckpoints.AutoRecord/AllowHotkeys` ve `PlayerRespawnGuard.DetectStuck`
kapatıyor. Haritadan **düşme** kuralı (KillY) her modda açık kalıyor.

`BhopNetworkTransform.onlySyncOnChange` **1 → 0**: paket kaybında uzak oyuncunun
konumu bayatlamasın diye (2-8 kişilik oyunda bant genişliği maliyeti önemsiz).

### Post-processing görünmüyordu — zincir sağlamdı, DEĞERLER görünmezdi

Ölçüldü: `Volume` `Player.prefab → Camera` üzerinde (sahnede değil — doğrusu bu, efektler
oyuncuyla birlikte haritaya gidiyor), `m_RenderPostProcessing: 1`, maske Default'u
kapsıyor, `PC_Renderer.postProcessData` atanmış. Yani hiçbir şey kopuk değildi.

Gerçek sebep:
- **`Bloom.threshold = 1.0`** — lightmap'li GoldSrc haritalarında hiçbir piksel 1'i
  aşmadığı için bloom **hiç tetiklenmiyordu**. En büyük tek sebep.
- `m_ColorGradingMode: 0` (**LDR**) — 1 üstü kırpılıyor, bloom'un taşma hissi ölüyor.
- `MotionBlur` 0,22 / clamp 0,05 — fark edilmeyecek kadar düşük.
- `Tonemapping = Neutral`, CLAUDE.md'de yazan ACES değil.

`Tools → Bhop → Post Processing Degerlerini Gorunur Yap` ile ezildi:
bloom threshold 1 → **0,75**, intensity 0,55 → **0,8**, scatter → 0,7;
motion blur 0,22 → **0,45**, clamp → 0,08; vignette 0,12 → **0,22**;
tonemapping Neutral → **ACES**. Ayrıca `PC_RPAsset.m_ColorGradingMode` **0 → 1 (HDR)**.

Denetim için: `Tools → Bhop → Post Processing'i Kur ve Dogrula` (yalnızca **bozuk**
olanı onarır, şiddetlere dokunmaz).

### HUD can barı

Chip damage (soluk gecikmeli bar), yeşil→sarı→kırmızı geçiş, `Regenerating` iken
farklı renkte akış, düşük canda nabız, `Protected` iken mavi çizgi, gölgeli yazı.
Gamefeel: rakibi vurunca nişangah tepkisi, öldürme onayı, hızla açılan FOV
(`PlayerCamera.SpeedFov`, `HorizontalFov`'a **yazmıyor** — ayrı tutulup toplanıyor).

## Faz 12 — iki-editör test sistemi, client düzeltmeleri, ölüm efektleri

### ParrelSync değil, MPPM

`com.unity.multiplayer.playmode` **2.0.2** kuruldu. ParrelSync 2021'den beri
bakımsız ve Unity 6 desteği yok. MPPM 2.0'da paketin içinde **kod yok** —
API motora gömülü: `Unity.Multiplayer.PlayMode.CurrentPlayer` (`IsMainEditor`,
`ReadOnlyTags()`) `UnityEngine.MultiplayerModule` içinde, yani Assembly-CSharp'tan
ayrı bir asmdef referansı olmadan okunuyor.

Kullanım: `Window → Multiplayer → Multiplayer Play Mode` → sanal oyuncu aç.
Sanal oyuncu **kendiliğinden** 127.0.0.1'e bağlanır (10 dk yeniden dener);
ana editörde menüden **LAN / IP → OYUN KUR (LAN)**.

- `MppmRole` — rol tespiti (etiket `Host`/`Client` ezer, varsayılan sanal=client).
- `LanSession` / `LanSessionRunner` — Steam'siz host/join, yeniden deneme döngüsü.
- `AutoNetStart` — **iki aşamalı**: `BeforeSceneLoad` yalnızca rolü belirleyip
  `ForceDirectTransport` bayrağını koyar, `AfterSceneLoad` bağlantıyı kurar.
  Bayrak geç konursa NetworkManager araya girip `Awake`'inde Steam'i açıyor
  (ölçüldü: client logu `[Net] transport = FizzySteamworks` ile başlıyordu).
- `MainMenuUI` → **LAN / IP** sayfası (adres kutusu, KATIL, iptal).

Build alırken hiçbir şey değişmez: `PreferredTransport = Auto` ve Steam varsa
FizzySteamworks seçilir. `SteamLobbyManager.HostLobby` `ForceDirectTransport`'u
sıfırlayıp transportu yeniden seçtiriyor.

### `Transport.active` — sessiz ve yıkıcı

`SelectTransport` yalnızca `nm.transport` alanını yazıyordu. **Mirror her yerde
statik `Transport.active`'i okuyor** ve onu SADECE `NetworkManager.Awake()` bir
kez yazıyor. `Awake`'ten sonra yeniden seçim yapınca alan ile gerçek ayrılıyor:

```
[Net] transport = KcpTransport  (IP/LAN)     <- bizim log
Starting server [SteamSockets].              <- Mirror'ın gerçekte yaptığı
```

Hiçbir hata yok, iki taraf da kendi içinde tutarlı görünüyor.
`SelectTransport` artık `Transport.active = chosen` de yazıyor.

### Menüden lobi hiç kurulamıyordu

`MainMenuUI.HostSteam()` `SteamLobbyManager.Instance == null` kontrolünü,
o bileşeni yaratan `BhopBootstrap.EnsureReady()`'den **önce** yapıyordu.
Erken dönüş `EnsureReady`'yi hiç çalıştırmadığı için ilk tık da ikinci tık da
"Steam lobi yoneticisi yok" diyordu. MainMenu sahnesinde **yalnızca `MainMenuUI`**
var (GUID taramasıyla doğrulandı); `SteamLobbyManager` NM prefab'ının üzerinde.

### Menüye dönüş — iki ayrı hata

1. **Çift sahne yüklemesi.** Kopma iki olay üretiyor (`OnClientDisconnect` +
   `OnStopClient`). `LoadScene` karenin SONUNDA çalıştığı için ikinci çağrıda
   aktif sahne hâlâ eski harita — "zaten menüdeyiz" kontrolü tutmuyor.
   `_menuRequested` mandalı eklendi.
2. **Yinelenen NetworkManager.** `EnsureNetworkManager` yalnızca
   `NetworkManager.singleton`'a bakıyordu; Mirror onu kapanışta temizleyebiliyor,
   nesne `DontDestroyOnLoad` olarak sahnede DURUYOR ama alan null. Sonuç:
   `Multiple NetworkManagers detected`, yeni kopya yok ediliyor ve onun
   üzerindeki `SteamLobbyManager.OnDisable` `Instance`'ı sıfırlayabiliyor →
   menüye dönen oyuncu bir daha lobi kuramıyor. Artık sahneye de bakılıyor.

Bağlanamama ile kopma da ayrıldı: `LanSessionRunner.Retrying` iken
`OnClientDisconnect` menüye dönmüyor — dönseydi yeniden deneme döngüsünü
iptal ederdi (ölçüldü: client "deneme 1"den sonra susuyordu).

### HUD menüde çizmeye devam ediyordu

HUD prefab'ı `DontDestroyOnLoad`; menüye dönünce kimse susturmuyordu.
En görünür belirtisi **menünün ortasında asılı kalan nişangah**, yanında
çalışmaya devam eden can barı, TAB skor tablosu, kill feed ve ESC menüsü.
Tek kapı: `HudGate.InGame` (menü sahnesinde DEĞİL **ve** harita akışı bir haritada).

### Steam kullanıcı adları

`NetworkPlayer.DisplayName` SyncVar. Adı **sahibi** bildiriyor
(`OnStartAuthority` → `CmdSetName`), sunucu temizleyip (satır sonu, 24 karakter)
yazıyor. Steam kapalıysa Windows kullanıcı adına düşer.
Aynı ad iki kez gelirse sunucu `" (2)"` ekliyor — Steam aynı adı engellemiyor ve
"whitefox whitefox'u öldürdü" kimin kimi vurduğunu söylemiyordu.
Ölçüldü: `whitefox` / `whitefox (2)`.

### Kill feed

- **Genişlik metne göre hesaplanıyor.** Kutu sabit 420 px'ti ve metin sağdan
  sola yazıldığı için uzun Steam adlarında kutunun solundan taşıyordu.
- **Çift satır düzeltildi.** `ExplicitMode` tek başına yetmiyor: sunucu
  `Kills`/`Deaths` SyncVar'larını yazdıktan sonra `RpcKilled` yolluyor, ama
  HOST'ta `KillFeed.Poll` aynı karede Rpc'den ÖNCE çalışabiliyor. `Push` artık
  `DuplicateWindow` (1 sn) içinde aynı kurban+katil satırını yazmıyor.
  Ölçüldü: tek ölüm için iki özdeş satır, ikisi de 36,3 sn yaşında.

### Kapılar — `BatchingStatic`

`E`'ye basınca sadece collider açılıyor, texture yerinde kalıyordu. Sebep:
importer her brush entity'sini worldspawn gibi **`BatchingStatic`** işaretliyor.
Static batching mesh'i birleşik bir mesh'e gömüp **dünya uzayına sabitler**;
`transform.position` değişince çizilen görüntü kıpırdamaz, `Collider` ise takip
eder. Hiçbir hata, hiçbir log yok.

`MovableEntityStaticFixer` (`Tools → Bhop → Haritalar → Hareketli Entity'leri
Static'ten Cikar`): 8 sahnede **996/996** entity düzeltildi, ikinci çalıştırma 0
(idempotent). fu_plainhop'ta play mode doğrulaması: 189 kapının **189'u** batch
dışında, dünya geometrisinin 21 renderer'ı hâlâ batch'te (performans korundu).
`AutoMapImporter` artık her import sonrası bunu kendisi çalıştırıyor.

### WAD kütüphanesi — eksik texture'lar

`WadLibrary` orijinal CS 1.6 kurulumunu buluyor
(`C:\Program Files (x86)\Steam\steamapps\common\Half-Life`, 33 arşiv) ve
importer'a **arama yolu** olarak veriyor. Kopyalanmıyor — ~42 MB Valve içeriği
repoya girmesin. Başka makinede yol farklıysa:
`Tools → Bhop → Haritalar → WAD Klasorunu Sec`.

`MissingTextureReport` yeniden import etmeden karşılaştırma yapıyor:

| harita | projeyle | + oyun WAD'ları |
|---|---|---|
| surf_ski_2 | 51 | 0 |
| dm_flycraft_final | 6 | **0** (yeniden import edildi, 38/38 texture) |
| bhop_pasable | 2 | 0 |
| **toplam** | **64** | **5** |

Kalan 5, CS:Source BSP v20 haritaları — hiç okunamıyorlar, texture sorunu değil.
**dust2'deki 12 "dokusuz" renderer yanlış alarmdı**: 6 antrenman kuklası × (kafa+gövde).

### Harita parlaklığı

`MapBrightnessTool`. Ölçüm yöntemi iki kez yanlıştı, ikisi de kaydedildi:

- **Soğuk ölçüm.** Sahne yeni açıldığında skybox/texture henüz GPU'da değil,
  ilk render'lar koyu çıkıyor. Ölçüldü: aynı sahne soğuk **0,051**, ısınmış
  **0,340** — 6,7 kat. `WarmupRenders = 4` (sayılmayan ısınma kareleri).
- **Kamera eğimi 10°.** Kadrajın çoğunu gökyüzü dolduruyordu ve gökyüzü
  `_LightmapScale`'den etkilenmiyor. Ölçüldü: bhop_pasable'da çarpan 2→7,79 ve
  taban 0→0,45 yapıldığında luma 0,301'den 0,295'e "düştü" — ölçüm tamamen
  gökyüzüne kilitliydi. `ProbePitch = 25°`.

Shader'a **`_LightmapFloor`** eklendi. İlk hâli `albedo * (lm*scale + floor)`
idi ve işe yaramadı: bhop_ray'in texture'ları doğası gereği karanlık (ortalama
albedo **0,101**, dust2'de **0,468**), siyah albedo siyah kalıyor. Doğrusu
albedo'dan **sonra** eklemek: `albedo * lm * scale + floor`.

Kural tek yönlü: `TargetLuma = 0.18` bir **hedef değil taban** — altındakiler
kaldırılır, üstündekilere dokunulmaz (dust2 0,20 iken minecraft 0,49; hepsini
tek değere zorlamak birini yakar).

| harita | önce | çarpan | taban | sonra |
|---|---|---|---|---|
| bhop_ytt_neon_light | 0,013 | 8,00 | 0,08 | **0,334** |
| dm_trainfactory | 0,112 | 3,20 | 0,04 | 0,263 |
| dm_flycraft_final | 0,155 | 2,33 | 0,06 | 0,289 |
| bhop_pasable | 0,129 | 2,79 | 0,02 | 0,226 |
| fu_bawhop | 0,178 | 2,00 | 0,00 | 0,217 |
| dm_arena_sw | 0,150 | 2,41 | 0,00 | 0,203 |
| bhop_ray | 0,096 | 3,74 | 0,16 | 0,165 |
| dust2 / mirage / minecraft / hammertime / plainhop | — | — | — | dokunulmadı |

`Parlakligi Sifirla` komutu import varsayılanına (çarpan 2, taban 0) döndürür.
Ölçüm turlar arasında ±%30 oynayabiliyor (asset yeniden yükleme); **aynı tur
içindeki önce/sonra** karşılaştırması geçerli olan.

### Çift taraflı render

Opak BSP shader'ı `_Cull = 2 (Back)` ile geliyordu; ince brush'ların arkası
görünmüyordu. `MapCullingTool` → **664/714 materyal** `Cull Off` yapıldı
(saydam shader zaten 0'daydı). Geri alma komutu var.

### Ölüm: kamera ragdoll + silah düşürme

"OLDUN" yazısı kaldırıldı. `PlayerDeathEffects` (temel `Player.prefab`'ta):
kamera gövdeden koparılıp fiziğe bırakılıyor, üçüncü şahıs silahlarının
**görsel kopyası** yere fırlatılıyor, dirilince hepsi eski yerine dönüyor.
`PlayerHealth.Dead` artık hook'lu (`Died` / `Respawned` olayları).
**Ağ trafiği sıfır** — olay zaten replike olan SyncVar'dan geliyor, her makine
kendi görselini kendi üretiyor.

İki tuzak ölçülerek bulundu:

- **`PlayerCamera` kamerayı geri yazıyor.** `SetParent(null)` yetmiyor; bileşen
  her `LateUpdate`'te kamerayı göz hizasına koyuyor. Ölçüldü: ölümden sonra
  `kameraPos` hep `govdePos + 64` kaldı. Ölürken `enabled = false`.
- **`Physics.IgnoreCollision` sweep sorgularını ETKİLEMEZ.** Yalnızca temas
  çözümünü kapatır. Oyuncunun dibinde doğan düşen silah, `PlayerHull`'un
  `BoxCast`'ine duvar gibi görünüyordu: oyuncu ölür ölmez kayıp zeminden geçiyor,
  killY'nin altına düşüyor, respawn guard onu spawn'a atıyor ve döngü ~0,45 sn'de
  bir tekrarlıyordu. Çözüm katman: düşen silahlar ve ragdoll kamera oyuncu
  katmanına alınıyor (movement o katmanı zaten yok sayıyor).

Ölçülen son hâl: t=0 kamera koptu, t=1,2 yere indi, t=4,4 durgun,
t=4,8 gövdeye geri döndü ve düşen silahlar temizlendi. Gövde hiç kıpırdamadı.

### `Mathf.SmoothStep` GLSL'deki `smoothstep` DEĞİLDİR

`Mathf.SmoothStep(from, to, t)` from ile to **arasında** interpolasyon yapar ve
sonucu `[from, to]` aralığında döner — kenar fonksiyonu değil. Bu yüzden
`1f - Mathf.SmoothStep(0.72f, 1f, d)` en fazla **0,28** dönebiliyordu ve kurşun
deliği hiçbir zaman siyah olmuyordu.

Hatanın kanıtı: iç yarıçapı 0,72'den 0,90'a çıkarmak ortalama alfayı
0,064'ten **0,023'e DÜŞÜRDÜ** (ters yön). `DecalSetup.Falloff()` ile:

| doku | önce | sonra |
|---|---|---|
| kurşun deliği | 0,064 | **0,605** (9,5×) |
| kan izi | 0,046 | **0,202** (4,4×) |

### Dövüş hissi (asset'e açıkça yazıldı)

`CombatFeelSetup` — kod varsayılanını değiştirmek serialize edilmiş asset'i
etkilemediği için değerler `Revolver.asset`'e açıkça yazılıyor:

| | önce | sonra |
|---|---|---|
| kafa hasarı | 75 | **50** (kafa 2 vuruş, gövde 4) |
| iz rengi | (1,0 · 0,85 · 0,2) | **HDR (6,5 · 4,6 · 1,1)** |
| iz genişliği | 0,90 | 1,40 |
| iz ömrü | 0,07 | 0,10 |

İz materyali **katmalı (additive) unlit** yapıldı — alfa harmanlamada HDR renk
sönük kalıyor, katmalıda parlaklık toplanıp bloom'a takılıyor (eşik 0,75).

### Parçacık efektleri

`ParticleSetup` üç prefab üretiyor (`Prefabs/Effects/`), hepsi Inspector'dan
ayarlanabilir: **BloodBurst** (26 parçacık, oyuncuya isabette, HEDEFE BAĞLI),
**MuzzleFlash** (14 parçacık, HDR (6 · 4,2 · 1,4), namluya bağlı — silahla
birlikte geri tepiyor), **ImpactDust** (16 parçacık, duvarda).

Kan izi ve kan parçacığı artık **vurulanın gövde köküne** bağlanıyor
(`worldPositionStays: true`). Hitbox'a bağlanmıyor: çömelince
`PlayerHitbox.ApplyDuckToHierarchy` hitbox'ları ölçekliyor ve kan da onunla
birlikte büyüyüp küçülürdü. `RpcShotFired` artık kurban `PlayerHealth`
referansını taşıyor — sadece "bir oyuncuya vurdum" bilgisi yetmiyordu.

### İki-instance test yöntemi

Editor = host (`LanSession.Host`), build alınmış `bhop.exe` = client:

```
bhop.exe -bhopRole client -bhopAddress 127.0.0.1 -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -popupwindow
```

Client penceresi PowerShell GDI ile yakalanıyor (`scratchpad/shot.ps1`).

**`bhop.exe`'nin tarih damgasına bakma** — Unity byte-aynıysa exe'yi yeniden
yazmıyor ve build başarılı olduğu hâlde "eski" görünüyor. Güncelliği
`bhop_Data/Managed/Assembly-CSharp.dll`'den anlaşılır.

**Derleme sürerken script düzenleme** build'i sessizce iptal ediyor.

`ScoreboardUI.ForceShow` eklendi: `keybd_event` ile üretilen sentetik TAB
Unity'nin yeni Input System'ine ulaşmıyor, skor tablosunu programatik
denetlemenin yolu bu.

Ölçülen client durumu: bağlantı 1. denemede, HUD tam (can/nişangah/mermi),
ateş edebiliyor (sunucuda mermi 5|5 → 2|5), hasar alıyor (can barı 76,
yenilenme rengi camgöbeği), host çıkınca **kapanmadan** menüye dönüyor.

### Ölünce gövde yere yatıyor

`PlayerDeathEffects.TipOverBody`. Gövde birim kübün hull boyutuna ölçeklenmiş
hâli: konum (0, 36, 0), ölçek (32, 72, 32), ayaklar kökte. Yerel X ekseni
etrafında 90° çevrilince uzun kenar (72) yatay oluyor ve kutunun yüksekliği eski
DERİNLİĞİ kadar kalıyor — yani `localScale.z`. Merkez de onun yarısına inmeli,
yoksa gövde zemine gömülüyor ya da havada asılı kalıyor. Sayı sabit yazılmıyor,
ölçekten türetiliyor (`localScale.z * 0.5` = 16,0) — çömelmiş bir oyuncu ölürse
de doğru yüksekliğe oturuyor.

Her devrilmeye `BodyFallYawJitter` (±35°) rastgele sapma ekleniyor, yoksa bütün
cesetler tıpatıp aynı yöne devriliyor.

Ağ trafiği **sıfır**: olay `PlayerHealth.Dead` SyncVar hook'undan geliyor, her
makine kendi görselini kendi üretiyor. Sahibi kendi gövdesini zaten gizlediği
için devrilmeyi **yalnızca karşı taraf** görüyor — istenen buydu.

Ölçüldü (host'un gözünden uzak oyuncu): ölmeden önce dönüş (0,0,0) / y=36,0 →
t=0,01'de (66,9,351) / y=21,3 → **t=0,47'de (90,22,0) / y=16,0** (tam yatmış) →
t=5,00'de dirilip (0,0,0) / y=36,0'a döndü.

### Dışlanan haritalar

`AutoMapImporter.ExcludedMaps` içinde artık **yalnızca `surf_ski_2`** var.
`bhop_pasable` ve `bhop_ytt_neon_light` çıkarıldı: ikisi de rotasyondaydı ve
oynanıyordu, yani "dışlanmış ama oynanabilir" gibi çelişkili bir durumdaydılar
ve yeniden import edilemedikleri için eksik texture'ları düzeltilemiyordu.

### CLAUDE.md artık TEK dosya

Eskiden iki tane vardı: kökteki (bayat, 17 Ağustos, Faz 11 yok) ve
`My project/CLAUDE.md` (güncel). Claude Code hangi dizinden başlatıldıysa
oradakini okuduğu için hangi bilgiyi göreceği şansa kalmıştı.

Birleştirildi: proje dosyası kökün tam üst kümesiydi (ilk 503 satır birebir
aynı, diff ile doğrulandı), tamamı **kökteki `CLAUDE.md`**'ye taşındı ve
`My project/CLAUDE.md` silindi. Kökte durması doğrusu: Claude Code cwd'nin
**üst dizinlerindeki** CLAUDE.md'leri de yüklüyor, yani `My project` içinden
başlatılsa bile bu dosya okunuyor. Yeni not eklerken tek yer burası.

## Faz 12 — yedinci tur: Steam yolu LAN yoluyla birlestirildi

### Tek hata, LAN'da yok Steam'de var

LAN kusursuz calisirken Steam'den katilan arkadasta **ilk fazdaki butun client
hatalari** duruyordu: HUD yok, ates edilemiyor, harita entity'leri baglanmamis.
Sebep tek satirlik degil, **eksik bir sira**ydi.

| adim | `LanSession` | `SteamLobbyManager` (eski) |
|---|---|---|
| `BhopBootstrap.EnsureReady()` | var | **YOK** |
| transport yeniden secimi (`Transport.active`) | var | yalnizca host'ta |
| `StartHost` / `StartClient` | var | var |
| `ServerChangeScene` | var | host'ta var |

`EnsureReady` cagrilmadigi icin katilan oyuncuda **`MapFlowController` hic
kurulmuyordu**; HUD kapisi (`HudGate.InGame`), silah kapisi (`ApplyCombatMode`)
ve `MapEntityBinder` onun uzerinden gectigi icin hepsi sessizce atlaniyordu.

Cozum: `NetSession` — **host/client baslatmanin tek yolu**.

```
NetSession.Prepare(direct)   → ForceDirectTransport + EnsureReady + ReselectTransport
NetSession.BeginHost(direct, address, targetScene, out error)
NetSession.BeginClient(direct, address, out error)
NetSession.Stop()
```

`LanSession` ve `SteamLobbyManager` artik **ayni govdeyi** cagiriyor; aralarindaki
tek fark:

```
LAN   → direct = true,  adres = IP
Steam → direct = false, adres = host'un SteamID'si
```

Yeni bir baglanti yolu eklenirse (adanmis sunucu, davetle dogrudan katilma)
`NetSession` uzerinden gecmeli — yoksa ayni asimetri geri gelir.

### Olunce hareket kilidi

`PlayerController.Frozen` — `AcceptInput`'tan **ayri** ikinci kapi.
`PlayerDeathEffects` `PlayerHealth.Dead` hook'undan acip kapatiyor
(`FreezeMovement` / `FreezeVelocity`, ikisi de Inspector'da).

Neden ayri bayrak: `AcceptInput`'i ESC menusu (`PauseMenuUI`) ve harita secimi
(`MapSelectUI`) de yaziyor. Olurken onu kapatip dirilirken eski degerini geri
yazmak, arada ESC acilip kapanirsa kilidi **sessizce aciyordu**.

Hareket simulasyonu durdurulmuyor, yalnizca istek sifirlaniyor: yercekimi ve
surtunme calismaya devam eder, yani ceset havadaysa duser. Simulasyon tamamen
kesilse olen oyuncu havada asili kalirdi.

Olculdu (dust2, host, gercek Mirror):

| t | dead | can | Frozen | AcceptInput | hiz | govdeRot | govdeY |
|---|---|---|---|---|---|---|---|
| olum aninda | True | 0 | **True** | True | 0,0 | (0, 360, 0) | 36,0 |
| +1,0 | True | 0 | True | True | 0,0 | **(90, 352, 0)** | **16,0** |
| +3,0 | True | 0 | True | True | 0,0 | (90, 352, 0) | 16,0 |
| +4,0 (dirilis) | False | 100 | **False** | True | 0,0 | (0, 0, 0) | 36,0 |

`AcceptInput` butun olcum boyunca **True** kaldi — ayri kapinin calistiginin kaniti.

### Olcum tuzagi: spawn korumasi

`ServerTakeDamage` `Protected` iken **sessizce doner**. Yeni dogmus oyuncuya
500 hasar verip "olmedi" gormek hata degil, korumadir. `SpawnProtectionSeconds`
alanini degistirmek de yetmez — `Protected` SyncVar'i `ServerTick` icinde
`_protectionUntil` gecince temizleniyor. Olcum `!h.Protected` bekleyerek baslamali.

Ikinci tuzak: `script-execute` ile Roslyn'de derlenen kod **weave edilmemistir**.
`h.Dead = false` yazmak SyncVar hook'unu **tetiklemez** (weaver alan erisimini
property'ye cevirir, dinamik kod bundan gecmez). Olum/dirilis testi mutlaka
gercek yoldan (`ServerTakeDamage` → `ServerRespawn`) surulmeli.

### Oyun KAPALIYKEN gelen davet

Steam overlay'inden davet kabul edildiginde oyun aciksa `GameLobbyJoinRequested`
callback'i gelir. Oyun **kapaliysa** Steam onu
`bhop.exe +connect_lobby <lobbyID>` ile baslatir ve **hicbir callback gelmez** —
davet sessizce ana menude olur. Arkadasin "davete tikladim, oyun acildi ama
menude kaldim" dedigi durum budur. Menudeki "ARKADASA KATIL" butonu da bunu
cozmuyor: o yalnizca "oyun zaten acikken bir davet bekle" diyor.

`SteamLobbyManager.TryJoinFromLaunchArgs()` `OnEnable`'da komut satirini okuyup
lobiye giriyor; oradan sonrasi normal `OnLobbyEntered` yolu.

### MPPM kullanim kilavuzu

Iki editorle / editor+exe ile / gercek LAN ile test etmenin adim adim anlatimi:
[MPPM-KULLANIM.md](MPPM-KULLANIM.md).
