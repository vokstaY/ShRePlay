#!/bin/bash
set -e
cd /home/claude/reclip
REF=/usr/lib/mono/4.8-api
mkdir -p out
dotnet /usr/lib/dotnet/sdk/8.0.134/Roslyn/bincore/csc.dll -nologo -noconfig -nostdlib+ \
  -target:winexe -platform:x64 -optimize+ -langversion:7.3 -warn:4 -nowarn:1591 \
  -out:out/ShRePlay.exe -win32icon:res/app.ico -win32manifest:res/app.manifest \
  -resource:res/app.ico,ShRePlay.app.ico -resource:res/saved.wav,ShRePlay.saved.wav \
  -r:$REF/mscorlib.dll -r:$REF/System.dll -r:$REF/System.Core.dll -r:$REF/System.Drawing.dll \
  -r:$REF/System.Windows.Forms.dll \
  src/*.cs
cp res/ShRePlay.exe.config out/
ls -la out/
