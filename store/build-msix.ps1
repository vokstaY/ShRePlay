# Builds ShRePlay_<version>_x64.msix for the Microsoft Store.
# Put this "Store" folder inside the ShRePlay folder (next to ShRePlay.exe and ShRePlayCapture.exe) and run build-msix.cmd.
$ErrorActionPreference = 'Stop'
$store = Split-Path -Parent $MyInvocation.MyCommand.Path
$app   = Split-Path -Parent $store

function Fail($msg) { Write-Host ""; Write-Host "ERROR: $msg" -ForegroundColor Red; exit 1 }

# 1. identity from Partner Center
$id = @{}
foreach ($line in Get-Content (Join-Path $store 'identity.txt') -Encoding UTF8) {
    if ($line -match '^\s*([A-Za-z]+)\s*=\s*(.*?)\s*$') { $id[$Matches[1]] = $Matches[2] }
}
foreach ($k in 'Name', 'Publisher', 'PublisherDisplayName', 'Version') {
    if (-not $id[$k]) { Fail "identity.txt: '$k' is empty. Copy it from Partner Center -> Product identity." }
}
if ($id.Version -notmatch '^\d+\.\d+\.\d+\.0$') { Fail "identity.txt: Version must look like 1.5.0.0 (last number 0)." }

# 2. files
foreach ($f in 'ShRePlay.exe', 'ShRePlay.exe.config', 'ShRePlayCapture.exe') {
    if (-not (Test-Path (Join-Path $app $f))) { Fail "$f not found in $app" }
}
$stage = Join-Path $store 'package'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory $stage | Out-Null
foreach ($f in 'ShRePlay.exe', 'ShRePlay.exe.config', 'ShRePlayCapture.exe', 'ffmpeg-LICENSE.txt') {
    $p = Join-Path $app $f
    if (Test-Path $p) { Copy-Item $p $stage }
}
Copy-Item (Join-Path $store 'Assets') (Join-Path $stage 'Assets') -Recurse

$xml = Get-Content (Join-Path $store 'AppxManifest.template.xml') -Raw -Encoding UTF8
$esc = { param($s) [System.Security.SecurityElement]::Escape($s) }
$xml = $xml.Replace('{{NAME}}', (& $esc $id.Name)).Replace('{{PUBLISHER}}', (& $esc $id.Publisher))
$xml = $xml.Replace('{{PUBLISHER_DISPLAY_NAME}}', (& $esc $id.PublisherDisplayName)).Replace('{{VERSION}}', $id.Version)
[System.IO.File]::WriteAllText((Join-Path $stage 'AppxManifest.xml'), $xml, (New-Object System.Text.UTF8Encoding $false))

# 3. tools from the Windows SDK
$kits = Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin'
$makeappx = Get-ChildItem $kits -Filter makeappx.exe -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.DirectoryName -like '*\x64' } | Sort-Object FullName -Descending | Select-Object -First 1
if (-not $makeappx) {
    Fail "makeappx.exe not found. Install the Windows SDK once:`n  winget install --source winget --exact --id Microsoft.WindowsSDK.10.0.26100"
}
$makepri = Join-Path $makeappx.DirectoryName 'makepri.exe'

# 4. icon resources (sharper taskbar/start icons); optional
if (Test-Path $makepri) {
    try {
        $cfg = Join-Path $store 'priconfig.xml'
        & $makepri createconfig /cf $cfg /dq en-US /pv 10.0.0 /o | Out-Null
        & $makepri new /pr $stage /cf $cfg /of (Join-Path $stage 'resources.pri') /mn (Join-Path $stage 'AppxManifest.xml') /o | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "makepri exit code $LASTEXITCODE" }
        Remove-Item $cfg -ErrorAction SilentlyContinue
    } catch {
        Write-Host "Note: icon resources skipped ($_)" -ForegroundColor Yellow
        Remove-Item (Join-Path $stage 'resources.pri') -ErrorAction SilentlyContinue
    }
}

# 5. package
$out = Join-Path $store ("ShRePlay_{0}_x64.msix" -f $id.Version)
& $makeappx.FullName pack /d $stage /p $out /o
if ($LASTEXITCODE -ne 0) { Fail "makeappx failed (exit code $LASTEXITCODE)" }
Write-Host ""
Write-Host "Done: $out" -ForegroundColor Green
Write-Host "Upload this file in Partner Center -> your submission -> Packages."
