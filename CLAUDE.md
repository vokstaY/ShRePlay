# ShRePlay — instructions for Claude

- Read `PROJECT-NOTES.md` before changing anything: it holds the design decisions, solved problems and Store data.
- Talk to the author in Russian. He wants honest pushback, not polite agreement.
- Every user-facing string goes into every language: ru, en, es in the table in `src/Lang.cs`, the others (de, fr, it, pt, uk, nb, hi) in `src/Lang.<code>.cs`. `build.cmd -Test LangTest` checks that none is missing and the `{0}` placeholders match.
- Build: `./build.sh` (Roslyn csc against `/usr/lib/mono/4.8-api`, C# 7.3, x64). Tests: compile `src/*.cs` except `Program.cs` together with a file from `tests/` and run it with mono; UI screenshots with `tests/UiShot.cs` under `Xvfb :99`.
- On Windows (the author's PC, `C:\dev\ShRePlay`): `build.cmd` (first time `build.cmd -GetCompiler`), tests `build.cmd -Test ReportTest`. See "Сборка и проверка на ПК автора" in `PROJECT-NOTES.md`.
- The app has no network access; keep it that way (privacy policy and Store listing say so).
- For a release: bump the version in `src/Program.cs` and `store/identity.txt` (last number always 0) and in `dist/README.txt` (the readme shipped next to ShRePlay.exe).
