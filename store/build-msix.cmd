@echo off
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-msix.ps1"
pause
