# MPPM — tek PC'de iki oyuncuyla test

Amac: **arkadasina build gondermeden**, kendi bilgisayarinda host + client
acip client tarafini denemek. Steam gerekmez (ayni Steam hesabiyla iki client
zaten acilamaz); baglanti dogrudan Mirror/KCP uzerinden 127.0.0.1'e kurulur.

Paket: `com.unity.multiplayer.playmode` 2.0.2 (kurulu).

---

## Yol 1 — MPPM sanal oyuncusu (en pratik)

1. Unity'de **`Window → Multiplayer → Multiplayer Play Mode`** panelini ac.
2. **Player 2**'nin yanindaki kutucugu isaretle → **Activate**.
   Unity ikinci bir editor sureci baslatir. Ilk acilis birkac dakika surer
   (projeyi kendi klasorune baglar), sonrakiler hizli.
3. Ana editorde **Play**'e bas ve menuden
   **`LAN / IP (Steam'siz)` → `OYUN KUR (LAN)`** de.
4. Sanal oyuncu **kendiliginden** 127.0.0.1'e baglanir. Bulamazsa 10 dakika
   boyunca 1,5 saniyede bir yeniden dener — yani onu once acip host'u sonra
   kurman serbest.

Sirali degil: hangisini once baslattigin fark etmez.

### Rolleri elle belirlemek

Panelde her oyuncunun **Tags** alani var:

| etiket | sonuc |
|---|---|
| `Host` | o oyuncu acilista host olur |
| `Client` | o oyuncu acilista client olur |
| (bos) | sanal oyuncu = client, ana editor = elle |

Kod tarafi: `MppmRole` etiketleri okur, `AutoNetStart` baglantiyi kurar.

---

## Yol 2 — Editor host + build alinmis .exe client

Sanal oyuncu ile ayni degil: bu **gercek oyunun** kendisini test eder
(build ayarlari, IL2CPP/Mono farki, gercek pencere, gercek FPS).

1. Unity'de **Play** → menuden **`LAN / IP` → `OYUN KUR (LAN)`**.
2. Build'i al: **`Tools → Bhop → Build Al (C:\bhopgamedata)`**.
3. Client'i komut satirindan baslat:

```bash
"C:/bhopgamedata/bhop.exe" -bhopRole client -bhopAddress 127.0.0.1 -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -popupwindow
```

`-bhopRole host` da calisir (iki .exe ile test etmek istersen).
Komut satiri MPPM etiketini **ezer**.

---

## Yol 3 — Gercek LAN (iki bilgisayar)

1. Host'ta: menu → **`LAN / IP` → `OYUN KUR (LAN)`**.
2. Host'un yerel IP'sini ogren:

```bash
ipconfig
```

3. Diger bilgisayarda: menu → **`LAN / IP`** → adres kutusuna o IP'yi yaz →
   **`KATIL`**.

Varsayilan KCP portu **7777**; Windows Guvenlik Duvari ilk seferde sorar, izin ver.

---

## Steam ile ne farki var

**Hicbiri.** Faz 12'den beri her iki yol da `NetSession` uzerinden gecer:

```
NetSession.Prepare  → EnsureReady + transport secimi (Transport.active dahil)
NetSession.BeginHost / BeginClient
```

Tek fark:

| | transport | adres |
|---|---|---|
| LAN / MPPM | KCP | IP (127.0.0.1 ya da yerel IP) |
| Steam | FizzySteamworks | host'un SteamID'si |

Yani LAN'da calisan bir sey Steam'de de calisir. Bunun tersi eskiden dogru
degildi — sebebi ve duzeltmesi `CLAUDE.md` → "Faz 12 — yedinci tur".

---

## Sik karsilasilan

- **Sanal oyuncu baglanmiyor.** Konsolunda `[Net] transport = ...` satirina bak.
  `KcpTransport (IP/LAN)` yazmali. `FizzySteamworks` yaziyorsa rol tespiti
  gec kalmis demektir (`AutoNetStart.Detect` `BeforeSceneLoad`'da calisir).
- **Ana editor de client olmus.** Ana editorde etiket bos olmali; `Client`
  etiketi ana editore de yapisabiliyor.
- **Port dolu.** Onceki bir Play oturumu kapanmamis olabilir; her iki editoru de
  durdurup tekrar dene.
