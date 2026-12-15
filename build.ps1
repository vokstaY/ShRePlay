# Builds out\ShRePlay.exe on Windows (the same flags as build.sh, which is for Linux).
#
#   build.cmd                     build out\ShRePlay.exe
#   build.cmd -GetCompiler        first time only: download the C# compiler (see below), then build
#   build.cmd -Test ReportTest    build tests\ReportTest.cs with src\*.cs (without Program.cs) and run it
#
# The C# compiler built into Windows (Framework64\v4.0.30319\csc.exe) only knows C# 5; the code is C# 7.3.
# So the script needs Roslyn, from one of:
#   1. .tools\roslyn-<version>\  - the NuGet package Microsoft.Net.Compilers.Toolset (nothing is installed;
#                                  -GetCompiler downloads it from nuget.org and checks its SHA512);
#   2. an installed .NET SDK (C:\Program Files\dotnet\sdk\*\Roslyn\bincore\csc.dll), like build.sh uses.
# References: .NET Framework 4.8 reference assemblies if installed, otherwise the framework itself
# (C:\Windows\Microsoft.NET\Framework64\v4.0.30319), which every Windows 10/11 has.
param(
    [switch]$GetCompiler,
    [string]$Test
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
Set-Location $root

function Fail($msg) { Write-Host ""; Write-Host "ERROR: $msg" -ForegroundColor Red; exit 1 }

$roslynVersion = '4.8.0'
$roslynSha512  = 'eIFAj8rybLqYjomTkx7VLlMGXt2sz+zQ7EZ/VNRVWfEg9l5SQhvAlo07lcQMYN/bINs/B3tV7b0oKxDXSOk3pg=='
$roslynDir     = Join-Path $root ".tools\roslyn-$roslynVersion"
$localCsc      = Join-Path $roslynDir 'tasks\net472\csc.exe'

if ($GetCompiler -and -not (Test-Path $localCsc)) {
    $url = "https://api.nuget.org/v3-flatcontainer/microsoft.net.compilers.toolset/$roslynVersion/microsoft.net.compilers.toolset.$roslynVersion.nupkg"
    $tmp = Join-Path $root ".tools\roslyn-$roslynVersion.zip"
    New-Item -ItemType Directory -Force (Join-Path $root '.tools') | Out-Null
    Write-Host "Downloading $url"
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    $ProgressPreference = 'SilentlyContinue'
    Invoke-WebRequest $url -OutFile $tmp -UseBasicParsing
    $sha = New-Object System.Security.Cryptography.SHA512Managed
    $fs = [System.IO.File]::OpenRead($tmp)
    try { $hash = [Convert]::ToBase64String($sha.ComputeHash($fs)) } finally { $fs.Dispose() }
    if ($hash -ne $roslynSha512) { Remove-Item $tmp; Fail "SHA512 of the downloaded package does not match nuget.org's. Deleted it." }
    if (Test-Path $roslynDir) { Remove-Item $roslynDir -Recurse -Force }
    Expand-Archive $tmp -DestinationPath $roslynDir
    Remove-Item $tmp
}

# the compiler: a command (exe or dotnet + dll) as an array
$csc = $null
if (Test-Path $localCsc) { $csc = @($localCsc) }
else {
    $dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe'
    $sdkCsc = Get-ChildItem (Join-Path $env:ProgramFiles 'dotnet\sdk') -Directory -ErrorAction SilentlyContinue |
              Sort-Object { try { [version]($_.Name -replace '-.*$', '') } catch { [version]'0.0' } } -Descending |
              ForEach-Object { Join-Path $_.FullName 'Roslyn\bincore\csc.dll' } | Where-Object { Test-Path $_ } | Select-Object -First 1
    if ($sdkCsc -and (Test-Path $dotnet)) { $csc = @($dotnet, $sdkCsc) }
}
if (-not $csc) {
    Fail ("No C# 7.3 compiler found (the one built into Windows only knows C# 5).`n" +
          "Run 'build.cmd -GetCompiler' once: it downloads Microsoft.Net.Compilers.Toolset $roslynVersion (about 22 MB) from nuget.org into .tools\ - nothing is installed.`n" +
          "Or install the .NET SDK (winget install Microsoft.DotNet.SDK.8).")
}

# references
$ref = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
if (-not (Test-Path (Join-Path $ref 'mscorlib.dll'))) { $ref = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319' }
$refs = 'mscorlib', 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms' | ForEach-Object { "-r:" + (Join-Path $ref "$_.dll") }

$common = @('-nologo', '-noconfig', '-nostdlib+', '-platform:x64', '-optimize+', '-langversion:7.3', '-warn:4', '-nowarn:1591') + $refs
$out = Join-Path $root 'out'
New-Item -ItemType Directory -Force $out | Out-Null

function Invoke-Csc($argList) {
    $exe = $csc[0]
    $pre = @()
    if ($csc.Count -gt 1) { $pre = $csc[1..($csc.Count - 1)] }
    & $exe @pre @argList
    if ($LASTEXITCODE -ne 0) { Fail "compiler exit code $LASTEXITCODE" }
}

if ($Test) {
    $testFile = Join-Path $root "tests\$Test.cs"
    if (-not (Test-Path $testFile)) { Fail "$testFile not found" }
    $src = Get-ChildItem (Join-Path $root 'src') -Filter *.cs | Where-Object { $_.Name -ne 'Program.cs' } | ForEach-Object { $_.FullName }
    $testOut = Join-Path $out 'tests'
    New-Item -ItemType Directory -Force $testOut | Out-Null
    $exePath = Join-Path $testOut "$Test.exe"
    Write-Host "Compiler: $($csc -join ' ')"
    Invoke-Csc ($common + @('-target:exe', "-out:$exePath",
        '-resource:res\app.ico,ShRePlay.app.ico', '-resource:res\saved.wav,ShRePlay.saved.wav', $testFile) + $src)
    Copy-Item (Join-Path $root 'res\ShRePlay.exe.config') "$exePath.config" -Force
    Write-Host "Running $exePath"
    & $exePath @args
    exit $LASTEXITCODE
}

Write-Host "Compiler: $($csc -join ' ')"
Write-Host "References: $ref"
Invoke-Csc ($common + @('-target:winexe', "-out:$out\ShRePlay.exe",
    '-win32icon:res\app.ico', '-win32manifest:res\app.manifest',
    '-resource:res\app.ico,ShRePlay.app.ico', '-resource:res\saved.wav,ShRePlay.saved.wav',
    'src\*.cs'))
Copy-Item (Join-Path $root 'res\ShRePlay.exe.config') $out -Force

# ShRePlay.exe looks for ShRePlayCapture.exe in its own folder. The FFmpeg build is not in git:
# take it from ShRePlay.zip of the GitHub release (v1.6.5) and put it in the repository folder or in out\.
$cap = Join-Path $out 'ShRePlayCapture.exe'
$capRepo = Join-Path $root 'ShRePlayCapture.exe'
if (-not (Test-Path $cap) -and (Test-Path $capRepo)) { Copy-Item $capRepo $cap; Write-Host "Copied ShRePlayCapture.exe to out\" }
if (-not (Test-Path $cap)) {
    Write-Host ""
    Write-Host "WARNING: out\ShRePlayCapture.exe is missing - ShRePlay.exe will not start without it." -ForegroundColor Yellow
    Write-Host "Take it from ShRePlay.zip of the GitHub release v1.6.5 (not a new FFmpeg download) and put it in $root or $out." -ForegroundColor Yellow
}
Get-ChildItem $out -File | Format-Table Name, Length, LastWriteTime -AutoSize
