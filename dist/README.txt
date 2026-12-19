ShRePlay 1.6.6 — instant replay for Windows 11 (NVIDIA)
===================================================

ENGLISH
- Extract the whole ShRePlay folder somewhere permanent and run ShRePlay.exe
  (ShRePlayCapture.exe must stay next to it: that is FFmpeg, it records the screen). If Windows shows "Windows protected your PC",
  click "More info" -> "Run anyway" (the app is not code-signed).
- Turn off Instant Replay in the NVIDIA App, otherwise both apps grab Alt+F10. Alt+Z (show the
  ShRePlay window; pressed again while it is in front, it closes it) is also the NVIDIA overlay key: turn the
  overlay off or pick another key.
- Alt+F9 starts/stops a regular recording (recovered automatically if the PC crashes).
  Alt+P pauses/resumes it; resuming also keeps about 2 seconds before the press.
- The same actions are buttons in the ShRePlay window; the gear at the top right opens the settings.
  Backspace in a hotkey box removes that hotkey.
- Sound: system audio plus your microphone (Windows default, another one, or none) in one track.
- Alt+F10 saves the last N minutes. The next clip starts where the previous one ended,
  so pressing twice never saves the same footage twice.
- Clips go to Videos\ShRePlay\<Game>\dd.mm.yyyy - hh.mm.ss.mp4, everything else to Videos\ShRePlay\Desktop.
- Temporary files (the buffer: about 2.4 GB at 10 minutes of 1440p H.264) are in %LOCALAPPDATA%\ShRePlay.
  Settings -> Temporary files moves them to another drive, or "Keep the buffer in memory (RAM)" keeps the buffer
  off the drive (only saved clips and recordings are written there). Untick it if games are short of memory.
- Settings -> Pause when idle (off by default): after 5-30 minutes with no mouse, keyboard, gamepad or sound the buffer
  stops; it goes on at once when any of them is back. A regular recording (Alt+F9) is never paused.
- Needs an NVIDIA GeForce GTX 16 / RTX 20 series or newer with driver 610+ (NVENC).
  GTX 10 series and older, AMD and Intel are not supported. In exclusive fullscreen no window can appear over the game, so the
  "Clip saved" notice is hidden there: use borderless mode or turn on the save sound in settings.
- Mouse pointer gone in a game in exclusive fullscreen (e.g. CS2 in "Fullscreen")? That is a Windows bug: while the
  screen is captured (ShRePlay, OBS, Discord), Windows does not draw the pointer over such a game. Choose borderless
  ("fullscreen windowed") in the game, or untick "Disable fullscreen optimizations" in the game's .exe Properties.
- A fullscreen game that switches the monitor to another resolution (e.g. 4:3 1280x1024 in CS2) is recorded at the
  usual size, stretched to fill the frame. The buffer and a recording go on through the switch.
- Problems? Click the bug button in the ShRePlay window (or tray menu -> Report a problem). ShRePlay shows the whole
  report (user name, computer name and microphone names removed) and opens an e-mail to shreplay.support@gmail.com:
  you check it and send it yourself. The app itself never goes online.

РУССКИЙ
- Распакуй папку ShRePlay целиком туда, где она будет жить постоянно, и запусти ShRePlay.exe
  (ShRePlayCapture.exe должен лежать рядом: это FFmpeg, он записывает экран). Если Windows пишет «Система Windows защитила ваш
  компьютер» — «Подробнее» -> «Выполнить в любом случае» (программа не подписана).
- Выключи «Мгновенный повтор» в NVIDIA App, иначе Alt+F10 ловят обе программы. Alt+Z (открыть
  окно ShRePlay; если оно уже открыто и активно — закрыть) — это ещё и клавиша оверлея NVIDIA: выключи оверлей
  или выбери другую.
- Alt+F9 — начать/остановить обычную запись (если ПК упадёт, она восстановится при запуске).
  Alt+P — пауза/продолжить; при продолжении сохраняются и ~2 секунды до нажатия.
- Всё это есть и кнопками в окне ShRePlay; шестерёнка справа вверху открывает настройки.
  Backspace в поле сочетания — убрать сочетание.
- Звук: звук системы и микрофон (по умолчанию в Windows, другой или без него) в одной дорожке.
- Alt+F10 сохраняет последние N минут. Следующий клип начинается там, где закончился
  предыдущий, — два нажатия подряд не сохраняют одно и то же дважды.
- Клипы: Видео\ShRePlay\<Игра>\дд.мм.гггг - чч.мм.сс.mp4, всё остальное — Видео\ShRePlay\Desktop.
- Временные файлы (буфер: около 2,4 ГБ при 10 минутах 1440p H.264) лежат в %LOCALAPPDATA%\ShRePlay.
  Настройки -> «Временные файлы» переносят их на другой диск, а галочка «Держать буфер в оперативной памяти (ОЗУ)»
  убирает буфер с диска совсем (туда пишутся только сохранённые клипы и записи). Не хватает памяти играм — сними её.
- Настройки -> «Пауза при простое» (по умолчанию выключена): через 5-30 минут без мыши, клавиатуры, геймпада и звука
  буфер останавливается и сразу продолжает при любом из них. Обычная запись (Alt+F9) не прерывается.
- Нужна NVIDIA GeForce GTX 16-й / RTX 20-й серии или новее, драйвер 610+ (NVENC).
  GTX 10-й серии и старше, AMD и Intel не поддерживаются. Поверх игры в эксклюзивном полноэкранном режиме не может
  появиться ни одно окно, поэтому плашку там не видно: играй в «окне без рамки» или включи звук сохранения в настройках.
- Пропал курсор мыши в игре в эксклюзивном полноэкранном режиме (например, CS2 в режиме «Полноэкранный»)? Это баг
  Windows: пока идёт захват экрана (ShRePlay, OBS, Discord), она не рисует курсор поверх такой игры. Выбери в игре
  режим в окне без рамки («Полноэкранный в окне») или сними «Отключить оптимизацию во весь экран» в свойствах .exe игры.
- Игра в полноэкранном режиме, которая меняет разрешение монитора (например, 4:3 1280x1024 в CS2), записывается
  в обычном размере, растянутой на весь кадр. Буфер и запись при этом не прерываются.
- Проблемы? Кнопка с жуком в окне ShRePlay (или меню в трее -> «Сообщить об ошибке»). ShRePlay покажет весь отчёт
  (имя пользователя, имя компьютера и названия микрофонов убраны) и откроет письмо на shreplay.support@gmail.com:
  проверяешь и отправляешь сам. Само приложение в интернет не выходит.

ESPAÑOL
- Extrae la carpeta ShRePlay completa en un lugar fijo y ejecuta ShRePlay.exe
  (ShRePlayCapture.exe debe quedarse al lado: es FFmpeg, graba la pantalla). Si Windows muestra "Windows protegió su PC",
  pulsa "Más información" -> "Ejecutar de todas formas" (la app no está firmada).
- Desactiva la repetición instantánea en NVIDIA App; si no, ambas usan Alt+F10. Alt+Z (mostrar la
  ventana de ShRePlay; si ya está abierta y activa, la cierra) es también la tecla de la superposición de NVIDIA:
  desactívala o elige otra.
- Alt+F9 inicia/detiene una grabación normal (se recupera si el PC se bloquea).
  Alt+P la pausa/reanuda; al reanudar también se guardan unos 2 segundos anteriores.
- Las mismas acciones están como botones en la ventana de ShRePlay; el engranaje arriba a la derecha abre los ajustes.
  Retroceso en un campo quita esa combinación.
- Sonido: audio del sistema y tu micrófono (el predeterminado, otro o ninguno) en una pista.
- Alt+F10 guarda los últimos N minutos. El siguiente clip empieza donde terminó el
  anterior, así que dos pulsaciones nunca guardan lo mismo dos veces.
- Los clips van a Vídeos\ShRePlay\<Juego>\dd.mm.aaaa - hh.mm.ss.mp4; lo demás, a Vídeos\ShRePlay\Desktop.
- Los archivos temporales (el búfer: unos 2,4 GB con 10 minutos a 1440p H.264) están en %LOCALAPPDATA%\ShRePlay.
  Ajustes -> Archivos temporales los mueve a otro disco, y "Guardar el búfer en la memoria (RAM)" saca el búfer del
  disco (allí solo se escriben los clips y grabaciones guardados). Desmárcalo si a los juegos les falta memoria.
- Ajustes -> Pausa por inactividad (desactivada por defecto): tras 5-30 minutos sin ratón, teclado, mando ni sonido el
  búfer se detiene y sigue en cuanto vuelve cualquiera. Una grabación normal (Alt+F9) nunca se pausa.
- Necesita una NVIDIA GeForce GTX serie 16 / RTX serie 20 o posterior con controlador 610+ (NVENC).
  La serie GTX 10 y anteriores, AMD e Intel no son compatibles. En pantalla completa exclusiva ninguna ventana puede verse sobre el
  juego: usa ventana sin bordes o activa el sonido de guardado en los ajustes.
- ¿Desaparece el puntero del ratón en un juego en pantalla completa exclusiva (p. ej. CS2 en "Pantalla completa")? Es un
  fallo de Windows: mientras se captura la pantalla (ShRePlay, OBS, Discord), no dibuja el puntero sobre ese juego. Elige
  en el juego ventana sin bordes o vuelve a activar las optimizaciones de pantalla completa en las Propiedades del .exe.
- Un juego en pantalla completa que cambia la resolución del monitor (p. ej. 4:3 1280x1024 en CS2) se graba al tamaño
  habitual, estirado para llenar el fotograma. El búfer y la grabación siguen durante el cambio.
- ¿Problemas? Pulsa el botón del insecto en la ventana de ShRePlay (o menú de la bandeja -> Informar de un problema). ShRePlay
  muestra todo el informe (sin tu nombre de usuario, el nombre del equipo ni los micrófonos) y abre un correo a
  shreplay.support@gmail.com: lo revisas y lo envías tú. La app nunca se conecta a internet.

ShRePlayCapture.exe is FFmpeg (BtbN build, LGPL; only the file name and its version label were changed), see
ffmpeg-LICENSE.txt. FFmpeg source: https://ffmpeg.org, build scripts: https://github.com/BtbN/FFmpeg-Builds
