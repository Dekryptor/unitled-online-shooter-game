# unitled online shooter game

CS:GO/CS 1.6 hareket hissine sahip, cevrimici (Mirror + Steam) bhop / surf /
deathmatch oyunu. Haritalar orijinal GoldSrc `.bsp` dosyalarindan projedeki
kendi importer'imizla (`Assets/CS16Importer`) Unity sahnelerine cevriliyor.

## Gereksinimler

- **Unity 6000.4.11f1** (URP 17.4, Input System 1.19) — Unity Hub'dan tam bu surumu kur.
- Windows 10/11.
- (istege bagli) Steam — lobi ve davet icin. Steam olmadan da LAN/IP ile oynanir.

## Projeyi acma

1. Depoyu klonla:
   ```
   git clone https://github.com/WhiteFoxYT/unitled-online-shooter-game.git
   ```
2. Unity Hub → **Add** → repo icindeki **`My project`** klasorunu sec
   (Unity projesinin koku orasi, deponun koku degil).
3. Ilk acilis 10–20 dakika surer: `Library/` klasoru depoda yok, Unity tum
   asset'leri yeniden import eder. Bu normaldir.
4. Acilan sahne **`Assets/Scenes/MainMenu.unity`** olmali (Build Settings'te 0. sahne).

## Oynama

- **OYNA** — tek basina, harita rotasyonu.
- **OYUN KUR** — Steam lobisi acar, overlay'den arkadas davet edilir.
- **LAN / IP** — Steam'siz. Bir taraf "OYUN KUR (LAN)", digeri IP yazip "KATIL".

Kontroller: `WASD` + `space` (bhop), `shift` yurume, `ctrl` comelme,
sol/sag tik iki revolver, `R` doldur, `E` kapi/dugme, `T` sikismadan kurtul,
`TAB` skor tablosu, `F9` lobi paneli, `ESC` menu.

## Klasorler

| yol | ne |
|---|---|
| `My project/Assets/BhopGame/` | oyun kodu (hareket, ag, silah, UI) |
| `My project/Assets/CS16Importer/` | GoldSrc BSP v30 → Unity importer |
| `My project/Assets/Scenes/` | menu + haritalar |
| `My project/Assets/Maps/` | kaynak `.bsp` / arsivler |
| `CLAUDE.md` | ayrintili teknik notlar, olculmus degerler, tuzaklar |
| `MPPM-KULLANIM.md` | iki editorle ag testi nasil yapilir |

## Depoya girmeyenler

Yer kazanmak icin bunlar `.gitignore` disinda birakildi ve **projeyi acmak
icin gerekli degil**:

- `My project/Library/`, `Logs/`, `UserSettings/` — Unity yeniden uretir.
- `graphify-out/` — uretilen bilgi grafigi (1,2 GB).
- `Assets/Maps/cssource maps/` — CS:Source (BSP v20) haritalari; importer
  bunlari zaten okuyamiyor.
- `Assets/Maps/_extracted/` — arsivlerden acilmis ara dosyalar. Importer
  (`Tools → Bhop → Haritalar → Tum Haritalari Otomatik Kur`) yeniden uretir.
  Materyallerin referans verdigi skybox `.tga`'lari depoda tutuluyor.

## Build alma

`Tools → Bhop → Build Al (C:\bhopgamedata)` — cikan klasoru arkadasina
verebilirsin. Steam → **Steam disi bir oyun ekle** → `bhop.exe` seklinde
eklenip Steam kutuphanesinden baslatilmali, yoksa overlay ve davet calismaz.
