# Plan — Faz 11: Deathmatch, hareket düzeltmeleri, dağıtılabilir build

Kullanıcının 2026-08-23 tarihli görev listesi. Kural aynı: soru sorulmaz, karar burada
verilir; her maddenin sonunda **ölçülmüş sayı** raporlanır (yeşil log kanıt değildir).
Kullanıcı Inspector'dan değer değiştiriyor → **kurulum araçları kullanıcının elle
ayarladığı değerleri EZMEZ.**

---

## 0. Altın kural (bu fazın en önemli maddesi)

> **Kullanıcı bir prefab değerini elle ayarladıysa, kurulum aracı ona dokunmaz.**

Somut ihlal: `CombatSetup.BuildWeaponRig()` her çalıştığında
`holder.localPosition = Vector3.zero` yazıyordu. Kullanıcı `Weapons` nesnesini
**Y = 5, Z = 15** yapmıştı, araç her seferinde sıfırlıyordu. Aynı şey `Muzzle`
konumu ve pivot ölçeği için de geçerli.

Kural: **yalnızca yeni oluşturulan** nesneye varsayılan yazılır. Var olan nesnenin
transform'una hiç dokunulmaz. Varsayılana dönmek isteyen
`Tools → Bhop → Dovus Sistemini Kur (silah yerlesimini sifirla)` kullanır.

---

## A. Hareket — slope / surf (en teknik madde)

**Şikâyet:** surf rampasında yukarı bakınca karakter duruyor, geriye kayıyor.
Source'un en kritik özelliklerinden biri olan slope movement eksik.

Yapılacaklar:

| # | İş |
|---|---|
| A1 | `GroundNormalThreshold` ölçülecek. 45° rampanın normali `y = 0.7071`, eşik `0.7` → rampa **yürünebilir zemin** sayılıyor, `WalkMove` + friction devreye giriyor, oyuncu duruyor. Eşik ve/veya "dik yüzeyde grounded olma" mantığı Source'a göre düzeltilecek. |
| A2 | Rampada `StayOnGround` oyuncuyu yüzeye yapıştırmamalı — dik yüzeyde çağrılmayacak. |
| A3 | Havada rampaya sürtünürken hız korunmalı: `ClipVelocity` overbounce = 1.0 (doğru), ama `CategorizePosition` her tick `SurfaceFriction`'ı 0.25/1.0 arasında zıplatıyor; rampa temasında bunun etkisi ölçülecek. |
| A4 | **Ölçüm:** test sahnesinde 45° / 50° / 60° rampa kurulup 10 saniye kayma simüle edilecek; başlangıç–bitiş hızı ve yükseklik farkı tabloyla raporlanacak. Kabul kriteri: dik rampada hız **artmalı**, yatay bakış açısından bağımsız olmalı. |
| A5 | `surf_ski_2` haritası **tamamen kaldırılacak** (sahne, `MapDefinition`, `MapRotation`, Build Settings). |

## B. trigger_push (speed boost) — fırlatmalı

**Şikâyet:** anlık az hız veriyor, alandan çıkınca hız hemen eskiye dönüyor.

Şu anki davranış saf GoldSrc `basevelocity` semantiği: hacim içindeyken taşır,
çıkınca sıfırlanır. Kullanıcının istediği **fırlatma** (launch pad) davranışı.

`MapPush` iki moda ayrılacak, `MapDefinition`/bileşen üzerinden seçilebilir:

- `Carry` (mevcut) — GoldSrc uyumlu, konveyör hissi.
- `Launch` (yeni, **varsayılan**) — hacme girildiğinde bir kez `Velocity += dir * speed`
  uygulanır, hız **üstte kalır**; hacimden çıkınca kesilmez. Aynı hacim tekrar
  tetiklenmesin diye kısa bir bekleme (cooldown) tutulur.
- Push gücü çarpanı Inspector'dan (`SpeedMultiplier`, varsayılan ölçülüp belirlenecek).

**Ölçüm:** hacme girmeden önceki hız, hacimden çıkarken ve çıktıktan 1 sn sonraki hız.
Kabul kriteri: çıkıştan 1 sn sonra hız hâlâ giriş hızının belirgin üstünde.

## C. Takılma kurtarma — T tuşu

dust2 ve mirage'da oyuncu geometriye sıkışabiliyor.

- **T** = anında yeniden doğ (tüm haritalarda, silahlı/silahsız fark etmez).
- R reload olarak kalır.
- Deathmatch'te T ile doğmak **ölüm sayılır mı?** → Hayır, sayılmaz; sadece konum
  sıfırlanır (kötüye kullanım riski düşük, sıkışma daha can sıkıcı).
- Ağda: client `CmdRequestRespawn()` çağırır, sunucu spawn noktasını seçip
  `TargetRespawn` ile bildirir — konum yetkisi sunucuda kalır.

## D. Can yenilenmesi

- Hasar aldıktan **N saniye sonra** (varsayılan 5) can saniyede M (varsayılan 10)
  hızla dolar, maksimuma kadar.
- Değerler `PlayerHealth` üzerinde serileştirilmiş alanlar → Inspector'dan ayarlanır.
- Sunucu yetkili: yenilenme yalnızca sunucuda hesaplanır, `SyncVar` ile dağılır.
- HUD can barı yenilenirken hafif farklı renkte akar.

## E. Silah animasyonu

**Şikâyet:** "gereksiz lock ve hazneyi serbest bırakma rigi çok saçma dönüyor."

- `cylinderrelease` / `cylinderclear` / `cylinderarm` kemiklerinin "kilidi aç →
  hazneyi yana savur" hareketi **kaldırılacak**. Reload sadece: kır → gerekli
  mermiyi tak → kapat.
- Yana savurma açısı (`CylinderSwingAxis` üzerinden) 0'a çekilir; kemik dönüşleri
  hiç sürülmezse rig kendi bind pozunda kalır — bu "dokunma" seçeneğidir ve
  kullanıcı bunu açıkça kabul etti ("yapamıyorsan onlara elleme").
- **Kısmi reload:** şu an tüm mermiler dökülüp yeniden dolduruluyor. Yeni davranış:
  **yalnızca ateşlenen hazne sayısı kadar** mermi dökülür ve takılır. 1 el ateş
  edildiyse 1 mermi. Dolu hazneler yerinde kalır. Reload süresi mermi sayısına
  göre kısalır (sabit açılma/kapanma + mermi başına süre).
- Hangi haznenin boş olduğu `RevolverAnimator`'da takip edilir; silindir dönüşü
  ateşlenen hazneyi namluya getirdiği için bu bilgi zaten var.

## F. Kamera — zıplama sallanması

- Zıplama anında kısa, hafif bir kamera itmesi (yukarı + hafif roll).
- İniş anında düşüş hızıyla orantılı çökme (zaten kısmen var, ölçülüp ayarlanacak).
- Genlik ve süre `PlayerCamera` üzerinde serileştirilmiş → Inspector'dan kapatılabilir.
- Mevcut basamak yumuşatması (`StepSmoothSpeed`) ile çakışmamalı: zıplama gerçek
  dikey hareket olduğu için step yolundan geçmiyor, ayrı bir kanal.

## G. Free-for-all deathmatch

Tüm haritalarda **düz FFA deathmatch**:

- Takım yok. `PlayerSpawnService` takım spawn dağıtımını FFA modunda **kullanmaz**;
  T/CT ayrımı olmadan tüm spawn noktaları tek havuz.
- Ölüm → gecikmeli rastgele spawn (mevcut `PlayerHealth` mantığı) + spawn koruması.
- Skor: kill / death (mevcut `SyncVar`'lar) + TAB skor tablosu (mevcut).
- Kill feed: kim kimi öldürdü, kısa süreli ekran üstü liste.
- `GameMode` kavramı `MapDefinition`'a eklenir: `Parkour` (bhop/surf haritaları,
  silah yok) / `Deathmatch` (dust2, mirage). Böylece bhop haritaları eskisi gibi
  parkur kalır, silahlı haritalar deathmatch olur.

## H. Sahne sırası ve ana menü

- Sıra: **MainMenu (0) → css_dust2se_go → de_mirage_cs2 → bhop_minecraft →
  bhop_pasable → bhop_ytt_neon_light**. surf_ski_2 çıkarıldı.
- Deathmatch haritaları başa alındı: build edilmiş oyun menüden sonra doğrudan
  oynanabilir bir deathmatch haritasına giriyor.
- Ana menü FFA'ya göre düzenlenir: **OYNA** (tek başına dust2), **OYUN KUR**
  (deathmatch sunucusu), **ARKADAŞA KATIL**, **AYARLAR**, **ÇIKIŞ**.
- Harita seçimi menüden yapılabilir (rotasyondaki haritalar listelenir).

## I. Dağıtılabilir build — `C:\bhopgamedata`

Hedef: kullanıcı klasörü arkadaşına atsın, ikisi de **Steam → Oyun ekle →
Steam dışı bir oyun ekle** deyip girebilsin.

- `Editor/GameBuilder.cs` → `Tools → Bhop → Build Al (C:\bhopgamedata)`.
- Windows x64 standalone, sahne listesi H maddesindeki sıra.
- Klasöre yazılacaklar:
  - `bhop.exe` + `bhop_Data/` + `UnityPlayer.dll` + `MonoBleedingEdge/`
  - **`steam_appid.txt`** — Steamworks'ün init olması için exe'nin yanına
    (spacewar test app id `480`, kullanıcının kendi app id'si yoksa).
  - `steam_api64.dll` — Steamworks.NET paketinden kopyalanır (Unity bunu Plugins'ten
    zaten alır; alınmadıysa açıkça kopyalanır ve **doğrulanır**).
  - `OKU-BENI.txt` — arkadaşa 3 satırlık kurulum notu (Steam dışı oyun ekleme,
    overlay'in açık olması gerektiği, davet nasıl gelir).
- Build sonrası **doğrulama**: exe var mı, `steam_appid.txt` içeriği doğru mu,
  `steam_api64.dll` var mı, sahne sayısı kaç → sayıyla raporlanır.

---

## Faz 10'dan devreden, yapılmamış işler

| # | İş | Durum |
|---|---|---|
| J1 | **CS:Source (VBSP) harita desteği** — `de_forest`, `de_vegas_css`, `de_thematrix_11`, `de_survivor_css` BSP v20. Şu an temiz tespit edilip atlanıyor. | Yapılmadı — en riskli iş, bu fazın da sonunda |
| J2 | `func_wall_toggle` entity desteği (`MapEntityBinder`'da yok) | Yapılmadı |
| J3 | Eksik skybox setleri: dust2 `trainyard`, surf_ski_2 `office` dokuları yok, `csgo_dust`'a düşüyor | Kısmen — surf_ski_2 kalkıyor, dust2 kalıyor |
| J4 | Kendi snapshot interpolation'ımız (Faz 2) — hâlâ Mirror `NetworkTransform` | Yapılmadı, `IPlayerStateSync` arkasında hazır |
| J5 | Hız hissi için hızlanınca hafif FOV artışı (Faz 10 F maddesi) | Yapılmadı |

---

## Sıra

**0 → A → B → C → D → F → E → G → H → I → J2 → J5 → J4 → J1**

Gerekçe: 0 tekrar eden bir tahribatı durduruyor, en ucuzu. A/B/C oyunun şu anda
bozuk hissettiren kısımları. D/F ucuz ve hemen hissediliyor. E orta riskli (rig).
G/H/I kullanıcının asıl hedefi — arkadaşıyla oynayabilmek — ve birbirine bağlı,
blok hâlinde yapılır. J'ler artakalan.


---

## Durum (2026-08-23 sonu)

| # | İş | Durum |
|---|---|---|
| 0 | Kurulum aracı prefab ayarını ezmiyor | **bitti** — `Weapons = (0,5,15)` diskten doğrulandı |
| A | Surf / slope | **ölçüldü** — kod doğruymuş, `surf` eşiği 0,7 → 0,75 |
| A5 | surf_ski_2 kaldırıldı | **bitti** — 122 → 8 dosya, kaynak arşiv korundu |
| B | trigger_push fırlatma | **bitti** — bhop'larken +800 u/s kalıcı |
| C | T ile sıkışmadan kurtulma | **bitti** |
| D | Can yenilenmesi | **bitti** — 5 sn bekleme, 10/sn |
| E | Silah animasyonu (savurma kaldırıldı, kısmi reload) | **bitti** — 1 mermi 2,56 sn, 5 mermi 4,00 sn |
| F | Zıplama/iniş kamera sallanması | **bitti** |
| G | FFA deathmatch + kill feed | **bitti** — dust2 225 / mirage 183 unit ayrım |
| H | Sahne sırası + ana menü | **bitti** — 6 sahne, deathmatch başta |
| I | `C:hopgamedata` build | **bitti** — 0 hata, 268 dosya, 186,2 MB |
| J2 | `func_wall_toggle` | yapılmadı |
| J5 | Hızlanınca FOV artışı | yapılmadı |
| J4 | Kendi snapshot interpolation'ımız | yapılmadı |
| J1 | CS:Source (VBSP) harita desteği | yapılmadı |

### Yapılmayan, kasıtlı

- **Silah rig'ini "daha ağır ve gerçekçi" yapmak.** Kullanıcı "yapamıyorsan onlara elleme,
  şu an olduğu gibi kalsın" dedi. Yalnızca saçma bulduğu hazne-savurma/kilit hareketi
  kaldırıldı; geri tepme ve sönüm Faz 10'daki ölçülmüş hâlinde bırakıldı.
- **Kaynak `.bsp`/`.zip` silme.** surf_ski_2'nin arşivi duruyor; geri dönüşü olmayan bir
  silme yerine `AutoMapImporter.ExcludedMaps` listesi kullanıldı.

### Ağda gerçek iki oyunculu doğrulama YAPILMADI

Hasar, ölüm, yeniden doğuş, kill feed ve FFA spawn kodu yazıldı ve derlendi; spawn
dağılımı **ölçüldü**. Ama iki gerçek client bağlanıp birbirini vurmadı. Kanıt hâlâ
eksik olan tek yer burası — `Tools/run-nettest.ps1` ile ya da arkadaşla build'i
deneyerek kapatılmalı.
