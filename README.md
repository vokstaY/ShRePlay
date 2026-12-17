# ShRePlay

Instant replay and screen recording for Windows 11 with NVIDIA NVENC — a lightweight alternative to ShadowPlay's Instant Replay.
Мгновенный повтор и запись экрана для Windows 11 на NVENC.

- Alt+F10 — save the last 30 s – 10 min as a clip · Alt+F9 — record · Alt+P — pause · Alt+Z — open / close the window
- 1080p / 1440p / 2160p, 60 FPS, H.264 / HEVC, system audio + microphone in one track
- Clips sorted into `Videos\ShRePlay\<Game>`
- Languages: Русский, English, Español, Deutsch, Français, Italiano, Português (Brasil), Українська, Norsk (bokmål), हिन्दी
- Requires an NVIDIA GeForce GTX 16 / RTX 20 series or newer GPU, driver 610+

## Repository
| Folder | What |
|---|---|
| `src/` | the app (C#, .NET Framework 4.8, WinForms) |
| `res/` | icon, sound, app manifest |
| `store/` | Microsoft Store package: manifest template, build/test scripts, listing texts, privacy policy, how-to (RU) |
| `tools/` | `make_capture_exe.py` — turns `ffmpeg.exe` into `ShRePlayCapture.exe` (adds file description) |
| `tests/` | tests (built together with `src/`, run with mono) |
| `dist/` | files shipped next to `ShRePlay.exe`: user readme, FFmpeg license |
| `promo/` | Store screenshots and logos + the scripts that make them |
| `PROJECT-NOTES.md` | design decisions, solved problems, Store data, ideas — read this first |

FFmpeg (BtbN win64 LGPL build N-129980, NVENC SDK 13.1) is not in the repository: it is too big for GitHub and ships with the program archive.

## License
© 2026 vokstaY. All rights reserved. The source is public so you can see how ShRePlay works and what changes; no license is granted to copy, modify or redistribute it. FFmpeg, shipped as `ShRePlayCapture.exe`, is under its own license (LGPL), see `dist/ffmpeg-LICENSE.txt`.
