# CS16Importer — GoldSrc (Half-Life / CS 1.6) BSP → Unity

Unity 6.4 (6000.4) + URP 17 için yazılmış, tam otomatik GoldSrc **BSP v30** harita importer'ı.

## Hızlı kullanım

1. `.bsp` dosyalarını `Assets/Maps/` (veya `Assets/CS16Importer/Maps/`) altına at.
2. **Tools → CS 1.6 Map Importer** penceresini aç.
3. Listeden haritayı seç → **Import** (veya **Hepsini seç → Seçilenleri Import Et**).

Alternatifler:
- Project penceresinde `.bsp` dosyasına sağ tık → **CS 1.6 → Bu Haritayı Import Et**
- **Tools → CS 1.6 Map Importer Ayarları → Tüm Haritaları Import Et**
- Yeni bir `.bsp` klasöre atıldığında importer otomatik olarak sorar (kapatmak için
  *Tools → CS 1.6 Map Importer Ayarları → .bsp Eklendiğinde Sor*).
- Headless (Unity Editor **kapalıyken**):

```bash
"C:/Program Files/Unity/Hub/Editor/6000.4.11f1/Editor/Unity.exe" -batchmode -quit -nographics -projectPath "C:/PROJE/bhop/My project" -executeMethod CS16Importer.EditorTools.BSPBatchImport.ImportAllFromCommandLine -logFile -
```

## Üretilen dosyalar

| Yol | İçerik |
|---|---|
| `Assets/CS16Importer/Textures/<map>/*.png` | WAD/BSP'den çıkarılan texture'lar |
| `Assets/CS16Importer/Lightmaps/<map>/*.png` | BSP LIGHTING lump'ından paketlenmiş lightmap atlas(ları) |
| `Assets/CS16Importer/Materials/<map>/*.mat` | Texture başına material + skybox material |
| `Assets/CS16Importer/Meshes/<map>.asset` | Tüm mesh'ler (görsel + collision) tek asset içinde |
| `Assets/CS16Importer/Prefabs/<map>.prefab` | `CS16_<map>` kök prefab'ı |
| `Assets/Scenes/CS16/<map>.unity` | Haritaya özel sahne (prefab + kamera + skybox) |

## Prefab hiyerarşisi

```
CS16_<map>                (BSPMapRoot — import istatistikleri)
├── Geometry
│   ├── World             MeshFilter + MeshRenderer + MeshCollider
│   └── BrushEntities     func_wall / func_door / func_illusionary / ...
├── Lights                light, light_spot, light_environment → Unity Light
├── SpawnPoints           CT_Spawn_00, T_Spawn_00 ... ("SpawnPoint" tag'li)
├── Triggers              trigger_teleport (BSPTeleport), trigger_multiple (BSPCheckpoint), ...
└── Entities              geri kalan point entity'ler (BSPEntityInfo ile tüm key/value'lar)
```

## Teknik notlar

**Koordinat dönüşümü.** GoldSrc `(X, Y, Z)` (inç, sağ el, Z yukarı) →
Unity `(X, Z, Y) * 0.0254` (metre, sol el, Y yukarı). Eksen takası aynayı çevirdiği
için üçgen sarım yönü tahmin edilmez: her yüzey için fan'ın ürettiği normal plane
normali ile karşılaştırılıp gerekiyorsa ters çevrilir (`BSPMeshBuilder.FanMatchesNormal`).

**Lightmap.** LIGHTING lump'ı ham RGB luxel dizisidir; her yüzeyin extent'i
`floor(min/16) .. ceil(max/16)` ile hesaplanır, patch'ler 1 luxel kenar payı ile
shelf-packing kullanılarak tek (gerekirse birden fazla) atlasa yerleştirilir. UV2
klasik GLQuake formülüyle üretilir: `(s - texturemin + 8) / (lmWidth * 16)`.
Shader `albedo * lightmap * _LightmapScale` yapar (`_LightmapScale` varsayılan 2.0 —
GoldSrc'nin overbright render'ı). Atlas birden fazlaysa material'lar
(texture, atlas) çiftine göre ayrılır.

**Texture'lar.** Önce BSP'ye gömülü miptex'ler, sonra worldspawn'ın `wad` anahtarında
listelenen WAD3 dosyaları, sonra arama klasörlerindeki diğer WAD'lar denenir.
Bulunamayan texture magenta damalı placeholder'a düşer ama **UV'ler orijinal miptex
boyutuna göre hesaplanır**, yani WAD'ı sonradan eklerseniz kaplama doğru oturur.
`{` ile başlayan texture'larda palet index 255 saydam yapılır (alpha clip).
Texture importer'da `npotScale = None` — GoldSrc texture'ları power-of-two olmadığı
için yeniden boyutlandırma UV'leri bozardı.

**Yüzey sınıflandırması** (texture adına göre):

| Tür | Render | Collider |
|---|---|---|
| normal | ✔ | ✔ |
| `{...}` maskeli | ✔ (alpha clip) | ✔ |
| `!...` / `water...` | ✔ (transparan) | ✘ (içinden geçilir) |
| `sky*` / TEX_SPECIAL | ✘ | ✔ (GoldSrc'de gökyüzü brush'ı katıdır) |
| `clip`, `bevel` | ✘ | ✔ |
| `null`, `nodraw`, `skip`, `hint` | ✘ | ✔ |
| `aaatrigger` | ✘ | ✘ |
| `origin` | ✘ | ✘ |

**Collider.** Dünya ve katı brush entity'ler için görünmez yüzeyleri de içeren ayrı bir
collision mesh üretilir ve statik (convex olmayan) `MeshCollider` olarak eklenir.
Trigger brush'ları `BoxCollider` + `isTrigger` alır (GoldSrc trigger brush'ları pratikte
eksen hizalı kutulardır ve kutu asla cook hatası vermez).

> Not: Collision, motorun kullandığı CLIPNODES hull'ları değil, görünür yüzeylerden
> türetilir. bhop haritalarında bu pratikte aynı sonucu verir; CS 1.6'daki oyuncu
> hull'una birebir eşitlik isteniyorsa CLIPNODES lump'ı ayrıca işlenmelidir.

**Brush entity origin.** ZHLT sadece origin-brush kullanan entity'lerin (`func_rotating`,
`func_train`, `func_door_rotating`, ...) geometrisini origin'e göreli derler. Importer
hem classname listesine hem de "model bbox merkezi sıfıra yakın mı" testine bakarak
offset'i sadece gerektiğinde uygular; diğer brush entity'ler dünya uzayında bırakılır.

**Işıklar.** Geometri zaten baked lightmap ile aydınlatıldığı için Unity Light'ları
sadece dinamik nesneleri etkiler. Harita binlerce ışık tanımlayabildiğinden en parlak
N tanesi oluşturulur (varsayılan 400, pencereden değiştirilebilir).

**Skybox.** worldspawn `skyname` değeri ile `gfx/env/<skyname>{ft,bk,lf,rt,up,dn}` dosyaları
aranır ve `Skybox/6 Sided` material'ı kurulur. Eksen eşlemesi GoldSrc→Unity'ye göre
yapılır; bazı sky setlerinde up/dn yüzünün elle döndürülmesi gerekebilir.

## Runtime bileşenleri

- `BSPMapRoot` — harita adı, üçgen/face/entity sayıları, eksik texture listesi
- `BSPEntityInfo` — o entity'nin tüm key/value çiftleri (hiçbir veri kaybolmaz)
- `BSPSpawnPoint` — `Team` (CT/T), `Apply(Transform)` ile oyuncuyu oraya taşır
- `BSPTeleport` — `trigger_teleport`; hedefe ışınlar, hızı korur (bhop için önemli)
- `BSPTriggerVolume` — genel trigger, `Entered` / `Exited` C# event'leri
- `BSPCheckpoint` — son dokunulan checkpoint'i `BSPCheckpoint.GetLast(transform)` ile verir

Bunların hiçbiri `UnityEditor`'a bağımlı değildir; `BSPParser` / `BSPMeshBuilder` /
`BSPSceneAssembler` runtime'da da çalışır.

## Sorun giderme

**"Sahne oluşturulamadı ... untitled scene unsaved"** — Unity, kaydedilmemiş bir *Untitled*
sahne açıkken additive sahne açmayı reddediyor. Açık sahneyi kaydet (veya kayıtlı bir
sahne aç) ve tekrar import et. Prefab bu durumda da üretilir, sadece sahne atlanır.

**Import edilen sahne editörde açıkken tekrar import** — importer o sahneyi otomatik
kapatıp yeniden yazar. Tek açık sahne oysa kapatamaz ve uyarı verip sahneyi güncellemez;
başka bir sahne açıp tekrar dene.

**Magenta damalı yüzeyler** — texture bir WAD içinde ve WAD bulunamadı. Log hangi WAD'ın
istendiğini yazar (ör. `halflife.wad`). O `.wad` dosyasını `Assets/Maps/` altına kopyalayıp
tekrar import et; UV'ler zaten doğru hesaplandığı için kaplama düzgün oturur.

**Harita çok karanlık/parlak** — material'lardaki `_LightmapScale` (varsayılan 2.0) ya da
importer penceresindeki *Lightmap parlaklığı* değerini değiştir.

**Yeni script'ler görünmüyor** — Unity yalnızca pencere odağa geldiğinde asset refresh
yapar. Unity penceresine bir kez tıkla veya `Ctrl+R` bas.

## Bilinen sınırlamalar

- Sadece **BSP v30** (GoldSrc). Source (v19/20/21) ve Quake (v29) desteklenmez.
- VIS/PVS verisi okunmaz — occlusion Unity tarafına bırakılır.
- Animasyonlu texture (`+0name`) ve su dalgası shader'ı taklit edilmez.
- `func_door` / `func_train` gibi hareketli entity'ler statik olarak yerleştirilir;
  hareket mantığı `BSPEntityInfo` içindeki key'lerden kurulabilir.
