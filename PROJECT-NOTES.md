# ShRePlay — заметки проекта (для нового чата с Claude)

Прочитай это перед работой над ShRePlay. Здесь то, что было решено и выяснено в первом длинном чате (декабрь 2026).

## Кто и как
- Автор: vokstaY. Общение на русском. Просит спорить и говорить прямо, без вежливого согласия.
- Языки интерфейса приложения: русский, English, Español (выбор при первом запуске + кнопка слева внизу).
- Код пишет Claude; автор тестирует на своих компьютерах и присылает логи (`%LOCALAPPDATA%\ShRePlay\app.log`, `ffmpeg.log`).
- Тестовое железо: настольный ПК с NVIDIA и монитором 2560×1440; учебный ноутбук с RTX PRO 500 Blackwell + Intel (две видеокарты), экран 1920×1200 при масштабе 150%, на нём включён «Контролируемый доступ к папкам».

## Что это
Замена NVIDIA ShadowPlay Instant Replay для Windows 11: приложение в трее, держит последние минуты экрана в буфере и сохраняет клип по горячей клавише. Плюс обычная запись.

Требования (все сделаны):
- Буфер 30 с – 10 мин (ползунок, шаг 30 с), по умолчанию 2 мин. Следующий клип начинается там, где кончился предыдущий.
- Горячие клавиши (все переназначаются, Backspace — убрать): Alt+F10 клип, Alt+F9 запись старт/стоп, Alt+P пауза, Alt+Z открыть окно.
- Кнопки: Быстрая запись / Запись → Пауза (жёлтая) → Продолжить (зелёная) / Остановить (красная).
- Выбор монитора (нумерация с 1), 1080p/1440p/2160p, H.264/HEVC, 60 FPS, одна звуковая дорожка: звук системы + микрофон (выбор устройства, «по умолчанию в Windows», «без микрофона»).
- Сохранение в `Видео\ShRePlay\<Игра>` или `Desktop`, имена `dd.MM.yyyy - HH.mm.ss.mp4`.
- Автозапуск, иконка в трее, тихие цветные плашки (не попадают в запись), необязательный звук.
- Плашка про видеокарту при запуске («Не показывать снова» / «Принять»).

## Текущее состояние
- Версия 1.6.5. Отправлена в Microsoft Store на сертификацию 15.12.2026, ждём результат.
- Работает на ПК и на ноутбуке (в том числе версия-пакет MSIX).

## Сборка и тесты (в облачном Linux у Claude)
- `build.sh`: Roslyn csc (dotnet SDK) против `/usr/lib/mono/4.8-api`, `-langversion:7.3`, x64, .NET Framework 4.8, WinForms → `out/ShRePlay.exe`.
- Тесты: `tests/*.cs` компилируются вместе с `src/*.cs` (кроме Program.cs) и запускаются через mono. UiShot рисует окна под Xvfb (`Xvfb :99`), снимок через ImageMagick `import`.
- В mono нет `Form.OnDpiChanged(DpiChangedEventArgs)` — смену DPI ловим через `WndProc` (WM_DPICHANGED 0x02E0).
- Запустить exe под wine не получилось — на реальном Windows проверяет только автор.

## FFmpeg
- Сборка BtbN win64 LGPL master N-129980 (NVENC SDK 13.1 → драйвер NVIDIA 610+, только Turing и новее: GTX 16 / RTX 20+). FFmpeg 8.1 не подходит (нет dup_frames у gfxcapture).
- `ShRePlayCapture.exe` = тот же ffmpeg.exe с добавленным описанием файла (tools/make_capture_exe.py, pefile), чтобы в диспетчере задач было «ShRePlay Capture». Если не запускается — запасной путь ffmpeg.exe.
- **Кода FFmpeg в репозитории нет.** ShRePlayCapture.exe — это чужая готовая программа (ffmpeg.exe из сборки BtbN), к которой `tools/make_capture_exe.py` только дописывает описание файла. Скрипт без исходного ffmpeg.exe ничего не сделает.
- Бинарники в репозиторий не кладём (больше 100 МБ). Проверенная копия — в архиве ShRePlay.zip, который автор прикладывает к релизу v1.6.5 на GitHub (Releases). Брать ffmpeg оттуда, а не скачивать новый: другая сборка может вести себя иначе (у FFmpeg 8.1 нет dup_frames, другая версия NVENC SDK меняет требование к драйверу).
- Если всё же нужна новая сборка ffmpeg: проверить, что у gfxcapture есть `dup_frames`, `hmonitor`, `width`/`height`, что NVENC SDK 13.x, и прогнать запись/паузу/клип у автора до выпуска.
- Возможная идея: своя сборка ffmpeg с SDK 13.0 для GTX 900/10.

## Сборка и проверка на ПК автора (Windows)
- С 15.12.2026 у Claude есть доступ к `C:\dev` на настольном ПК автора (Remote Control). Репозиторий — git-клон в `C:\dev\ShRePlay`. Там можно собрать exe, запустить его и нажимать кнопки; окна на экране открывать только с согласия автора.
- `build.cmd` (= `build.ps1`): те же флаги, что в `build.sh` → `out\ShRePlay.exe`. Встроенный в Windows `csc.exe` (Framework64\v4.0.30319) знает только C# 5, поэтому нужен Roslyn: `build.cmd -GetCompiler` один раз скачивает NuGet-пакет Microsoft.Net.Compilers.Toolset 4.8.0 (22 МБ, SHA512 сверяется) в `.tools\` (в git не попадает), ничего не устанавливает. Если стоит .NET SDK — берётся его `csc.dll`. Ссылки — reference assemblies 4.8, если есть, иначе сам .NET Framework из `C:\Windows\Microsoft.NET\Framework64\v4.0.30319`.
- `ShRePlayCapture.exe` лежит в корне клона (игнорируется git), `build.ps1` копирует его в `out\`: ShRePlay.exe ищет его в своей папке. Нет файла — взять из ShRePlay.zip релиза v1.6.5. Копия у автора: FFmpeg N-129980-g60a52807d7-20261214, описание «ShRePlay Capture», SHA256 `36400F4072CCA59B0B16C8E7B2F6685653D7D01BB7CF8666B05A3EA5E4762BE2`.
- Тесты: `build.cmd -Test ReportTest` (или другой файл из `tests\`) собирает его с `src\*.cs` без Program.cs и запускает. Логи и отчёты тестов пишутся в настоящий `%LOCALAPPDATA%\ShRePlay` автора — перед тестом сохранить `logs`, после вернуть.
- Тестовый запуск `out\ShRePlay.exe` использует настоящие настройки автора (`%APPDATA%\ShRePlay\settings.ini`); у автора `autostart=0`, так что запись в автозапуск не меняется. Без `--tray` окно настроек может открыться свёрнутым, если exe запущен из фоновой консоли.

## Как устроено (src/)
- `Recorder.cs` — запуск ffmpeg, буфер из 2-секундных кусков MPEG-TS, сохранение клипов и записей, пауза, восстановление после падения, контроль «жив ли захват».
- Захват: gfxcapture (Windows Graphics Capture), запасной ddagrab. NVENC: `-preset p4 -tune hq -rc vbr -multipass disabled -spatial-aq 1 -bf 2 -g 120 -no-scenecut 1` (нагрузка на уровне ShadowPlay).
- Метки времени: wallclock + `-itsoffset -origin`; mpegts добавляет 1,4 с (126000 тиков 90 кГц): `TsCut.TicksAt = (wall−origin)*9/100 + 126000`.
- Пауза: точный срез по TS-пакетам (`TsCut.CopyUntil`), продолжение с ключевого кадра за 1–3 с до нажатия; срезы пишутся в `info.txt` записи; склейка с `-dts_delta_threshold 1`.
- Здоровье: новый кусок не реже 6,5 с; при сбое перезапуск → полный Start() → ошибка; ffmpeg убили — восстанавливается сам.
- Записи без видео (только звук) удаляются с одним сообщением; после 3 неудачных сохранений запись уходит в `%LOCALAPPDATA%\ShRePlay\failed`.
- `AudioMixer.cs` / `AudioPipeWriter.cs` — WASAPI loopback + микрофон, смешивание по часам (задержка 80 мс, поправка по возрасту пакетов через QPC), в ffmpeg через именованный канал.
- `Monitors.cs` — мониторы (выбор по DevicePath), видеокарты и версия драйвера, `GpuPreference` (ноутбуки с двумя GPU).
- `CaptureAccess.cs` — для версии из Store: запрос «захват без жёлтой рамки» (GraphicsCaptureAccess.RequestAccessAsync(Borderless) через чистый WinRT ABI).
- `SettingsForm.cs` — окно настроек: масштабируется под DPI (`ScalingTable`), прокручивается, если не влезает; жёлтая подсказка с кнопкой для проблем Windows (заблокированная папка, рамка).
- `Lang.cs` — все строки ru/en/es. `Toast.cs` — плашки. `TrayApp.cs` — трей, клавиши, запуск.

## Подводные камни, которые уже решены
- **Две видеокарты (ноутбук):** картинка на Intel, а NVENC только на NVIDIA → «OpenEncodeSessionEx failed: no encode device». Решение: приложение пишет `HKCU\Software\Microsoft\DirectX\UserGpuPreferences` = `GpuPreference=2;` для ShRePlayCapture.exe (и для ID пакета в версии из Store), старые записи от прошлых версий пакета удаляет.
- **Версия из Store (MSIX):** запись в HKCU виртуализируется → в манифесте `desktop6:RegistryWriteVirtualization=disabled` + `rescap:unvirtualizedResources`. AppData-файлы, созданные пакетом, лежат в `%LOCALAPPDATA%\Packages\vokstaY.ShRePlay_2cg3ad0686gc2\LocalCache\...`; уже существующий `%APPDATA%\ShRePlay\settings.ini` пакет видит и использует общий с обычной версией.
- **Жёлтая рамка в версии из Store:** упакованному приложению нужно согласие пользователя на захват без рамки; обычному — нет. Решено через `CaptureAccess`.
- **«Контролируемый доступ к папкам» (Защитник):** ffmpeg собирает MP4 в `%LOCALAPPDATA%\ShRePlay\saving`, в «Видео» переносит только ShRePlay.exe. Если Windows не пускает — видео сохраняется в `%USERPROFILE%\ShRePlay`, плашка + кнопка «Разрешить…» (`windowsdefender://allowappthroughfolder/`).
- **Smart App Control** блокирует неподписанный exe; версия из Store подписана Microsoft.
- **Масштаб 150%:** окно настроек раньше не влезало — исправлено (масштабирование колонок + прокрутка).
- **CS 1.6 в эксклюзивном полноэкранном режиме** WGC не захватывает (известное ограничение Windows) — советовать оконный режим без рамки.
- Конфликты клавиш: Alt+Z занят оверлеем NVIDIA, Alt+P — областью просмотра в Проводнике.

## Microsoft Store
- Аккаунт разработчика: individual, имя издателя `vokstaY`.
- Identity: Name `vokstaY.ShRePlay`, Publisher `CN=9A594A94-0AB7-48A5-93BC-B054E5B691DE`, PFN `vokstaY.ShRePlay_2cg3ad0686gc2`, Store ID `9MX3RL2NH4ZT`.
- Сборка пакета: `store/build-msix.cmd` (Windows SDK makeappx), тест: `store/test-install.cmd` (режим разработчика). Подробно — `store/HOW-TO-PUBLISH-RU.txt`.
- Каждое обновление: новый номер в `store/identity.txt` (следующий 1.6.6.0, последняя цифра всегда 0) и `src/Program.cs`.
- Ограниченные возможности с объяснениями в `store/STORE-LISTING.txt`: runFullTrust, unvirtualizedResources. Возможности: graphicsCaptureProgrammatic, graphicsCaptureWithoutBorder, microphone.
- Политика конфиденциальности: https://gist.github.com/vokstaY/767cc23cd8d999c9d22a6d4073555a45 (текст в `store/PRIVACY-POLICY.txt`). Приложение не выходит в интернет — так и должно остаться.
- Картинки для страницы: `promo/make.py` (скриншоты 1920×1080 на 3 языках), `promo/logos.py` (poster/box art).

## Идеи на следующие версии
- **Кнопка «Сообщить об ошибке» (жук):** без сети в самом приложении. Собрать отчёт (версия, Windows, видеокарта/драйвер, настройки, текст ошибки, последние ~200 строк логов), вычистить личное (пути с именем пользователя → `%USERPROFILE%`, имя компьютера, название микрофона), показать человеку целиком → сохранить файл и открыть почту (mailto) с готовым письмом; отправляет сам человек. После падения — предложить отчёт при следующем запуске. В политику добавить фразу про добровольно присланные отчёты. Нужен отдельный адрес почты для отчётов.
- У автора есть ещё идеи — спросить.
