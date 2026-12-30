# Pictures of the ShRePlay window for the Store slides (promo/store_slides.py), in all 10 languages, on Windows:
#   powershell -NoProfile -ExecutionPolicy Bypass -File promo\shots\shots.ps1 [-Out <folder>] [-Langs "ru,en;de,fr"]
# Nothing opens on the screen: the app's own window is drawn at 400 % / 250 % on a desktop nobody sees (Shots.cs).
# ";" separates processes that run side by side, "," the languages inside one. Needs the compiler (build.cmd -GetCompiler).
param([string]$Out = '', [string]$Langs = 'ru,en,es;de,fr,it;pt,uk;nb,hi')
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot\..\..").Path
$kit = "$repo\out\shots-build"
if (-not $Out) { $Out = "$repo\out\shots" }
New-Item -ItemType Directory -Force "$kit\code", $Out | Out-Null
$Out = (Resolve-Path $Out).Path
Copy-Item "$repo\src\*.cs" "$kit\code" -Force
Remove-Item "$kit\code\Program.cs"
function Edit-Copy($file, $old, $new) {
    $p = "$kit\code\$file"; $t = [IO.File]::ReadAllText($p)
    if (-not $t.Contains($old)) { throw "$file : text to change not found: $old" }
    [IO.File]::WriteAllText($p, $t.Replace($old, $new))
}
# Changes in the copy only, and only around the picture, nothing in how the window looks:
# the constructor must not tidy the running app's folder, "recording" is on without a real ffmpeg, no limit to this screen,
# the Store version's settings page.
Edit-Copy 'Recorder.cs' 'if (Directory.Exists(StagingDir))' 'if (false)'
Edit-Copy 'Recorder.cs' 'lock (sync) return Healthy();' 'return true;'
Edit-Copy 'SettingsForm.cs' 'Screen.FromControl(this).WorkingArea' 'new Rectangle(0, 0, 12000, 12000)'
Edit-Copy 'SettingsForm.cs' 'const int WM_APPCOMMAND = 0x0319, APPCOMMAND_BROWSER_BACK = 1;' 'const int WM_APPCOMMAND = 0x0319, APPCOMMAND_BROWSER_BACK = 1; if (m.Msg == 0x0024) { DefWndProc(ref m); System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam, 32, 12000); System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam, 36, 12000); return; }'
Edit-Copy 'SettingsForm.cs' 'if (place == null) Size = s;' 'if (place == null) Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, s.Width, s.Height, 0x0002 | 0x0004 | 0x0010);'
Edit-Copy 'Native.cs' 'if (IsPackaged)' 'if (false)'
Edit-Copy 'Native.cs' 'return PackageFamilyName != null;' 'return true;'
Edit-Copy 'Widgets.cs' 'Color.FromArgb(90, 90, 100), 1f)' 'Color.FromArgb(90, 90, 100), 0.8f * s)'
$csc = "$repo\.tools\roslyn-4.8.0\tasks\net472\csc.exe"
if (-not (Test-Path $csc)) { throw "no compiler yet: run build.cmd -GetCompiler" }
$ref = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'mscorlib', 'System', 'System.Core', 'System.Drawing', 'System.Windows.Forms' | ForEach-Object { "-r:$ref\$_.dll" }
$src = Get-ChildItem "$kit\code\*.cs" | ForEach-Object { $_.FullName }
& $csc -nologo -noconfig -nostdlib+ -platform:x64 -optimize+ -langversion:7.3 -nowarn:1591,0162,0649,0169,0414 $refs -target:exe "-out:$kit\Shots.exe" "-win32manifest:$repo\res\app.manifest" "-resource:$repo\res\app.ico,ShRePlay.app.ico" "-resource:$repo\res\saved.wav,ShRePlay.saved.wav" "$PSScriptRoot\Shots.cs" $src
if ($LASTEXITCODE -ne 0) { throw "compiler exit code $LASTEXITCODE" }
Copy-Item "$repo\res\ShRePlay.exe.config" "$kit\Shots.exe.config" -Force
& "$kit\Shots.exe" $Out $Langs
"exit code $LASTEXITCODE"
exit $LASTEXITCODE
