# Faz 3 dogrulamasi: standalone test player'ini host + client olarak IKI AYRI SUREC
# halinde calistirir, iki tarafin gordugunu dosyaya yazdirir.
#
# Once Unity'de: Tools > Bhop > Build Network Test Scene, sonra Build Network Test Player.
# Sonra bu betik. Ciktilar %TEMP%\bhop-nettest\out altinda.

param(
    [int]$HostDuration   = 22,
    [int]$ClientDuration = 16,
    [int]$StartDelay     = 5
)

$exe = Join-Path $env:TEMP "bhop-nettest\BhopNetTest.exe"
if (-not (Test-Path $exe)) { throw "Build yok: $exe  (Tools > Bhop > Build Network Test Player)" }

$out = Join-Path $env:TEMP "bhop-nettest\out"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory -Path $out | Out-Null

$hostLog   = Join-Path $out "host.log"
$clientLog = Join-Path $out "client.log"

$hp = Start-Process -FilePath $exe -PassThru -ArgumentList @(
    "-batchmode", "-nographics", "-logFile", (Join-Path $out "host-unity.log"),
    "-bhopTransport", "direct",
    "-bhopRole", "host", "-bhopLog", $hostLog, "-bhopDuration", "$HostDuration")
"host pid = $($hp.Id)"

Start-Sleep -Seconds $StartDelay

$cp = Start-Process -FilePath $exe -PassThru -ArgumentList @(
    "-batchmode", "-nographics", "-logFile", (Join-Path $out "client-unity.log"),
    "-bhopTransport", "direct",
    "-bhopRole", "client", "-bhopAddress", "localhost",
    "-bhopLog", $clientLog, "-bhopDuration", "$ClientDuration")
"client pid = $($cp.Id)"

$hp.WaitForExit(120000) | Out-Null
$cp.WaitForExit(120000) | Out-Null
foreach ($p in @($hp, $cp)) { if (-not $p.HasExited) { $p.Kill() } }

"--- cikis kodlari: host=$($hp.ExitCode) client=$($cp.ExitCode) ---"
"loglar: $out"
