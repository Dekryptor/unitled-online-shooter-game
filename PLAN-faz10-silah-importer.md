# Plan — Silah, dövüş döngüsü, harita etkileşimi ve otomatik importer

Bu dosya kullanıcının 2026-08-17'de verdiği toplu görev listesinin uygulanma planıdır.
Kural: kullanıcıya soru sorulmaz, kararlar burada verilir. Her fazın sonunda **ölçülmüş
sayı** raporlanır (yeşil log kanıt değildir).

Kullanıcı kod yazmıyor ama okuyor → açıklamalar kısa ve sade olacak.
Her şey mümkün olduğunca **sahnede/Inspector'da** ayarlanabilir olacak ki yapay zeka
olmadan da değer değiştirilebilsin.

---

## A. Hareket hissi ve harita bugları (temel — önce bu)

| # | İş | Nasıl |
|---|---|---|
| A1 | `trigger_push` (speed boost) çalışmıyor | `MapPush` + `IPushProbe`; GoldSrc *basevelocity* semantiği: hız hacim içindeyken eklenir, çıkınca üstte kalmaz. bhop_ytt_neon_light'ta 2 adet var (speed 400, angles 0 270 0). |
| A2 | Merdiven/basamak ışınlanması | `StepMove` 18 unit'i tek tick'te uyguluyor. `MoveState.LastStepChange` ölçülüyor, `PlayerCamera` gözü geriden takip ettirip yumuşatıyor (Source'un `m_flStepChange` yaklaşımı). |
| A3 | Oyuncu boyu/hızı "map'e göre fazla" | Asıl sebep FOV: CS **Hor+** kullanır (4:3'teki dikey FOV sabit kalır, geniş ekranda yatay genişler). Bizde 90° yatay sabitti → 16:9'da dar → dünya büyük, oyuncu uzun görünüyor. Kamera Hor+'a çevrilir. |
| A4 | dust2/mirage yanlış preset | Her ikisi `bhop` preset'i kullanıyordu (autohop + airaccel 100). `csgo_vanilla`'ya alınır; zıplama 301.993 (57u) → **268.3282 (45u)** yani CS 1.6 değeri. bhop haritaları `bhop` preset'inde kalır. |
| A5 | dust2 skybox yanlış | Mirage'ın skybox materyali kullanılır. |

## B. Silah sistemi — çift revolver

Model: `Assets/BhopGame/Prefabs/Weapons/revolver.fbx` (riglı).
Kemikler: `body, hammer, trigger, cylinderrelease, cylinderarm, cylinderclear,
breakaction, breakactionrelease, bullet1..bullet6`.

**Tasarım kararları**
- El modeli yok → iki revolver havada durur ("ULTRAKILL ağır tabanca" hissi).
- Toplam **12 mermi** (her elde 6). Ateş sırayla: sol, sağ, sol, sağ...
- Hasar: gövde **25**, kafa **75**. Oyuncu canı **100**.
- Yayılım (spread): havadayken/koşarken sekme var ama abartısız; **çömelip
  duruyorken tam isabetli** (spread 0).
- Her atışta: ekran sarsıntısı, silah geri tepmesi (recoil), namludan **sarı ışın izi**
  (tracer), kısa flash.

**Dosyalar**
- `Weapons/WeaponConfig.cs` — ScriptableObject: hasar, atış hızı, spread eğrisi, mermi.
- `Weapons/DualRevolver.cs` — ateş/reload durum makinesi, iki eli sırayla kullanır.
- `Weapons/WeaponView.cs` — model, animasyon, recoil, muzzle flash.
- `Weapons/BulletTracer.cs` — sarı ışın (LineRenderer, ~0.06 sn sönümlenir).
- `Weapons/HitscanResolver.cs` — raycast, headshot ayrımı, duvar/kırılabilir tespiti.
- `Weapons/WeaponAnimator.cs` — kemikleri koddan sürer (aşağıya bak).

**Reload animasyonu (kullanıcının istediği sıra)**
1. `breakactionrelease` çekilir → `breakaction` kırılır (silah açılır).
2. `bullet1..6` aşağı düşer (boş kovanlar yere).
3. Yeni mermiler tek tek yerine oturur.
4. Silah kapanır, `cylinderarm` döner (silindir tur atar).
5. Silah elde bir-iki tur döner (spin).

Animasyon **koddan** sürülür (`WeaponAnimator`, kemik referansları Inspector'da).
Sebep: FBX'e Unity içinde AnimationClip yazmak MCP üzerinden kırılgan; kemik
referansları Inspector'da olursa kullanıcı süreleri kendisi değiştirebilir.

## C. Dövüş döngüsü

- `PlayerHealth.cs` — 100 can, sunucu yetkili, `SyncVar`.
- Hitbox: gövde + baş ayrı collider. Baş = hull'un üst ~16 unit'i.
- Ölüm → **rastgele** spawn noktası (haritadaki tüm spawn'lar arasından).
- **5 saniye spawn koruması** (hasar almaz; görsel olarak hafif parlar).
- `Scoreboard`: TAB basılı → lobideki oyuncular + kill sayısı.
- Sol üstteki net/lobi paneli **varsayılan gizli**, F9 ile açılır.

## D. Harita etkileşimi (CS 1.6 entity'leri)

| Entity | Davranış |
|---|---|
| `func_breakable` | Ateş edilince **anında yok olur** (kırılma animasyonu yok, küçük parça efekti var). |
| `func_door`, `func_door_rotating` | **E** ile açılır/kapanır (ve `func_button` tetiğiyle). |
| `func_button` | **E** ile basılır, hedefini tetikler. |
| `func_wall_toggle` | Görünmez duvar / açılıp kapanan duvar desteği. |
| `func_ladder` | Zaten var. |
| `trigger_push` | A1'de yapıldı. |

Ortak altyapı: `Maps/MapEntityBinder.cs` — harita yüklenince `BSPEntityInfo`
sınıf adına bakıp doğru bileşeni ekler. Tek yerden yönetilir.
`Player/PlayerInteractor.cs` — E tuşu, 80 unit ileri raycast.

## E. Otomatik harita importer

Hedef: kullanıcı bir `.rar`/`.zip`'i `Assets/Maps/` içine atınca **hiçbir şey
yapmadan** harita oyuna girsin.

`Editor/AutoMapImporter.cs` (AssetPostprocessor + `Tools → Bhop → Import All Maps`):
1. Arşivi bul → `Assets/Maps/_extracted/<isim>/` altına aç (7-Zip / tar).
2. `.bsp` bul → sürümünü oku (v30 = GoldSrc, v19-21 = Source).
3. WAD/texture yollarını arşivin içinden ve `Maps/cstrike/` altından çözer.
   **surf_ski_2'de texture yok olmasının sebebi bu** — WAD'lar zip içinde ayrı klasörde.
4. `Scale = 1` zorlanır (küçük görünme bugunun sebebi: varsayılan 0.0254).
5. Import → sahne + prefab üretilir.
6. `MapDefinition` asset'i otomatik yazılır (preset harita adına göre:
   `bhop_*`/`surf_*` → bhop/surf, diğerleri → csgo_vanilla).
7. Spawn'lar sayılır, takım spawn'ı varsa `UseTeamSpawns` açılır.
8. Sahne Build Settings'e eklenir, `MapRotation`'a eklenir.
9. Özet rapor: harita adı, üçgen, texture, spawn, entity sayıları.

## F. Görsel cila

- URP post-processing: **Bloom**, **Motion Blur**, hafif vignette, film grain kapalı.
- Kamera: ateşte sarsıntı, hızlanınca hafif FOV artışı (bhop hız hissi), iniş çökmesi.
- Crosshair: ince, dinamik (spread ile açılır).

## G. CS:Source (VBSP) desteği — riskli, en sona

`Assets/Maps/cssource maps/` altındaki haritalar **VBSP** (Source), mevcut importer
ise **GoldSrc BSP v30**. Bunlar farklı formatlar:
- Lump yapısı farklı, lump'lar LZMA sıkıştırılabiliyor.
- Texture: WAD yerine **VTF/VMT** (ayrı decoder gerekir).
- Modeller: **MDL/VVD/VTX** (statik prop'lar).
- **Displacement** yüzeyler (arazi) ayrı bir çözüm istiyor.

Plan: `Editor/VBSP/` altında aşamalı destek —
1. Header + lump okuma, LZMA açma.
2. Brush geometrisi + collider (oynanabilir gri kutu hâli).
3. Entity'ler (spawn, door, button, breakable) → mevcut bileşenlere bağlanır.
4. VTF texture decoder (DXT1/DXT5) + VMT eşleme.
5. Static prop'lar (MDL) — en son, atlanabilir.

Bu fazın 1-3 adımı bitse bile CS:Source haritaları **oynanabilir** olur.
4-5 olmadan haritalar gri görünür; bu durum açıkça raporlanacak.

---

## Sıra

A → B → C → D → F → E → G

Sebep: A oyunun hâlihazırdaki bozukluğu; B+C kullanıcının en çok istediği şey;
D haritaları "canlı" yapar; F ucuz ve görünür; E kullanıcıyı bağımsızlaştırır;
G en riskli ve en uzun iş, sona bırakılır.
