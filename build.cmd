@echo off
rem Builds out\ShRePlay.exe on Windows. Arguments go to build.ps1 (-GetCompiler, -Test <name>).
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" %*
