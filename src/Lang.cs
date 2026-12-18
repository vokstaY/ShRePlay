using System;
using System.Collections.Generic;
using System.Globalization;

namespace ShRePlay
{
    /// <summary>
    /// UI strings. Russian, English and Spanish are in the table below (one line per string, all three together);
    /// every other language is a dictionary in its own file, Lang.&lt;code&gt;.cs, so a native speaker can check it
    /// on its own. A string missing there falls back to English; tests/LangTest.cs fails on that.
    /// </summary>
    internal static partial class L
    {
        public static readonly string[] Codes = { "ru", "en", "es", "de", "fr", "it", "pt", "uk", "nb", "hi" };
        public static readonly string[] Names = { "Русский", "English", "Español", "Deutsch", "Français", "Italiano", "Português", "Українська", "Norsk", "हिन्दी" };

        /// <summary>Languages after the first three (ru, en, es), in the order of <see cref="Codes"/>.</summary>
        static readonly Dictionary<string, string>[] Extra = { De(), Fr(), It(), Pt(), Uk(), Nb(), Hi() };

        static volatile int current = 1;

        public static string Code { get { return Codes[current]; } }
        public static int Index { get { return current; } }

        public static void Set(string code)
        {
            int i = Array.IndexOf(Codes, code);
            current = i < 0 ? 1 : i;
        }

        public static bool IsKnown(string code) { return Array.IndexOf(Codes, code) >= 0; }

        /// <summary>Language to preselect on first start, from the Windows display language.</summary>
        public static string SystemDefault()
        {
            return ForCulture(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        }

        internal static string ForCulture(string twoLetter)
        {
            string two = (twoLetter ?? "").ToLowerInvariant();
            if (two == "ru" || two == "be" || two == "kk") return "ru";
            if (two == "no" || two == "nn") return "nb";   // Norwegian: the app has Bokmål
            return IsKnown(two) ? two : "en";
        }

        public static string T(string key)
        {
            int i = current;
            if (i >= 3)
            {
                string s;
                if (Extra[i - 3].TryGetValue(key, out s)) return s;
                i = 1;   // not translated: English
            }
            string[] v;
            return S.TryGetValue(key, out v) ? v[i] : key;
        }

        /// <summary>For tests: every key of the main table.</summary>
        internal static IEnumerable<string> Keys { get { return S.Keys; } }

        /// <summary>For tests: the string in one language without the English fallback, or null.</summary>
        internal static string Raw(string code, string key)
        {
            int i = Array.IndexOf(Codes, code);
            if (i < 0) return null;
            string s;
            string[] v;
            if (i >= 3) return Extra[i - 3].TryGetValue(key, out s) ? s : null;
            return S.TryGetValue(key, out v) ? v[i] : null;
        }

        /// <summary>For tests: keys of an extra language that the main table does not have (typos).</summary>
        internal static IEnumerable<string> ExtraKeys(string code)
        {
            int i = Array.IndexOf(Codes, code);
            return i >= 3 ? (IEnumerable<string>)Extra[i - 3].Keys : new string[0];
        }

        public static string F(string key, params object[] args)
        {
            return string.Format(CultureInfo.InvariantCulture, T(key), args);
        }

        /// <summary>Bytes as gigabytes for hints: 0.5 / 2.4 / 14, with a decimal comma where the language uses one.</summary>
        public static string Gigabytes(long bytes)
        {
            double gb = bytes / 1e9;
            CultureInfo c;
            try { c = CultureInfo.GetCultureInfo(Code); } catch { c = CultureInfo.InvariantCulture; }
            return gb.ToString(gb < 9.95 ? "0.0" : "0", c);
        }

        /// <summary>Memory (RAM) in gigabytes as Windows counts it (1024³ bytes): 16 GB of RAM shows as 16, not 17.</summary>
        public static string MemoryGigabytes(long bytes)
        {
            return Gigabytes((long)(bytes / 1.073741824));
        }

        /// <summary>30 сек / 1 мин 30 сек, 30 sec / 1 min 30 sec, 30 s / 1 min 30 s.</summary>
        public static string Duration(int seconds)
        {
            int m = seconds / 60, s = seconds % 60;
            string min = T("unit.min"), sec = T("unit.sec");
            if (m == 0) return s + " " + sec;
            if (s == 0) return m + " " + min;
            return m + " " + min + " " + s + " " + sec;
        }

        static readonly Dictionary<string, string[]> S = new Dictionary<string, string[]>
        {
            // units
            { "unit.min", new[] { "мин", "min", "min" } },
            { "unit.sec", new[] { "сек", "sec", "s" } },

            // first start
            { "pick.title", new[] { "Выберите язык", "Choose your language", "Elige tu idioma" } },

            // settings window
            { "settings.title", new[] { "ShRePlay — настройки", "ShRePlay — Settings", "ShRePlay — Ajustes" } },
            { "settings.subtitle", new[] { "Клипы последних минут и обычная запись экрана",
                                           "Clips of the last minutes and regular screen recording",
                                           "Clips de los últimos minutos y grabación de pantalla" } },
            { "settings.page", new[] { "Настройки", "Settings", "Ajustes" } },
            { "back", new[] { "Назад", "Back", "Atrás" } },
            { "clip.last", new[] { "последние {0}", "last {0}", "últimos {0}" } },
            { "length", new[] { "Длина клипа", "Clip length", "Duración del clip" } },
            { "length.hint", new[] { "Сколько последнего времени попадёт в клип. Следующий клип начнётся там, где закончился прошлый — без повторов.",
                                     "How much of the recent past goes into a clip. The next clip starts where the previous one ended — no repeats.",
                                     "Cuánto tiempo reciente entra en el clip. El siguiente empieza donde terminó el anterior, sin repeticiones." } },
            { "hotkey", new[] { "Сохранить клип", "Save clip", "Guardar clip" } },
            { "hotkey.record", new[] { "Запись (старт/стоп)", "Record (start/stop)", "Grabar (inicio/fin)" } },
            { "hotkey.pause", new[] { "Пауза / продолжить", "Pause / resume", "Pausa / reanudar" } },
            { "hotkey.show", new[] { "Открыть окно", "Show this window", "Mostrar ventana" } },
            { "hotkey.none", new[] { "Нет", "None", "Ninguna" } },
            { "hotkey.same", new[] { "Сочетание {0} стоит на двух действиях — нужны разные.",
                                     "{0} is set for two actions — each needs its own.",
                                     "{0} está en dos acciones: cada una necesita la suya." } },
            { "hotkey.hint", new[] { "Нажми на поле, затем сочетание клавиш. Backspace — убрать сочетание.",
                                     "Click a box, then press the key combination. Backspace removes it.",
                                     "Haz clic en un campo y pulsa la combinación. Retroceso la quita." } },
            { "btn.pause", new[] { "Пауза", "Pause", "Pausa" } },
            { "btn.resume", new[] { "Продолжить", "Resume", "Reanudar" } },
            { "btn.stop", new[] { "Остановить", "Stop", "Detener" } },
            { "monitor", new[] { "Монитор", "Monitor", "Monitor" } },
            { "monitor.n", new[] { "Монитор {0}", "Monitor {0}", "Monitor {0}" } },
            { "monitor.main", new[] { "(основной)", "(main)", "(principal)" } },
            { "resolution", new[] { "Разрешение", "Resolution", "Resolución" } },
            { "res.lower", new[] { "Монитор {0}×{1} — запись будет в {1}p: выше родного разрешения картинка чётче не станет.",
                                   "Your monitor is {0}×{1}, so this records at {1}p: going above native resolution won't make it sharper.",
                                   "El monitor es {0}×{1}: se grabará en {1}p, por encima de la resolución nativa no se ve más nítido." } },
            { "res.scale", new[] { "Монитор {0}×{1} — картинка будет уменьшена до {2}p на видеокарте.",
                                   "Your monitor is {0}×{1}; the picture is scaled down to {2}p on the GPU.",
                                   "El monitor es {0}×{1}: la imagen se reduce a {2}p en la GPU." } },
            { "res.native", new[] { "Родное разрешение монитора, без масштабирования.",
                                    "Native monitor resolution, no scaling.",
                                    "Resolución nativa del monitor, sin escalado." } },
            { "codec", new[] { "Кодек", "Codec", "Códec" } },
            { "codec.h264", new[] { "H.264 — открывается везде", "H.264 — plays everywhere", "H.264 — funciona en todas partes" } },
            { "codec.hevc", new[] { "HEVC (H.265) — файлы меньше", "HEVC (H.265) — smaller files", "HEVC (H.265) — archivos más pequeños" } },
            { "size.hint", new[] { "≈ {0} МБ на минуту записи · 60 FPS · звук системы",
                                   "≈ {0} MB per minute · 60 FPS · system audio",
                                   "≈ {0} MB por minuto · 60 FPS · audio del sistema" } },
            { "size.hint.mic", new[] { "≈ {0} МБ/мин · 60 FPS · звук системы + микрофон",
                                       "≈ {0} MB/min · 60 FPS · system audio + microphone",
                                       "≈ {0} MB/min · 60 FPS · audio del sistema + micrófono" } },
            { "mic", new[] { "Микрофон", "Microphone", "Micrófono" } },
            { "mic.default", new[] { "По умолчанию в Windows — {0}", "Windows default — {0}", "Predeterminado de Windows: {0}" } },
            { "mic.default.none", new[] { "По умолчанию в Windows (сейчас микрофона нет)", "Windows default (no microphone right now)", "Predeterminado de Windows (ahora no hay micrófono)" } },
            { "mic.hint", new[] { "Пишется вместе со звуком системы, в одну дорожку", "Recorded together with system audio, in one track", "Se graba junto con el audio del sistema, en una pista" } },
            { "mic.none", new[] { "Без микрофона", "No microphone", "Sin micrófono" } },
            { "mic.missing", new[] { "Выбранный микрофон не подключён", "The chosen microphone isn't connected", "El micrófono elegido no está conectado" } },
            { "mic.denied", new[] { "Нет доступа к микрофону", "No access to the microphone", "Sin acceso al micrófono" } },
            { "mic.denied.d", new[] { "Разреши в Параметрах Windows → Конфиденциальность → Микрофон", "Allow it in Windows Settings → Privacy → Microphone", "Permítelo en Configuración de Windows → Privacidad → Micrófono" } },
            { "folder", new[] { "Папка для клипов", "Clips folder", "Carpeta de clips" } },
            { "folder.change", new[] { "Изменить…", "Change…", "Cambiar…" } },
            { "folder.open", new[] { "Открыть", "Open", "Abrir" } },
            { "folder.default", new[] { "По умолчанию", "Default", "Predeterminada" } },
            { "folder.hint", new[] { "Внутри будут папки по играм, всё остальное — в папке Desktop",
                                     "Clips are sorted into a folder per game, everything else goes to Desktop",
                                     "Los clips se ordenan en una carpeta por juego; lo demás va a Desktop" } },
            { "folder.dialog", new[] { "Куда сохранять клипы", "Where to save clips", "Dónde guardar los clips" } },
            { "temp", new[] { "Временные файлы", "Temporary files", "Archivos temporales" } },
            { "temp.hint", new[] { "Буфер займёт до ≈ {0} ГБ, на диск пишется ≈ {1} ГБ в час. Здесь же собирается видео перед сохранением.",
                                   "The buffer takes up to ≈ {0} GB, and ≈ {1} GB per hour is written to the disk. Videos are also put together here before saving.",
                                   "El búfer ocupa hasta ≈ {0} GB y se escriben ≈ {1} GB por hora en el disco. Aquí también se monta el vídeo antes de guardarlo." } },
            { "temp.dialog", new[] { "Где держать буфер. ShRePlay создаст внутри папку «ShRePlay temp».",
                                     "Where to keep the buffer. ShRePlay makes a “ShRePlay temp” folder inside.",
                                     "Dónde guardar el búfer. ShRePlay crea dentro una carpeta «ShRePlay temp»." } },
            { "temp.err.local", new[] { "Нужна папка на диске этого компьютера: сетевые диски и CD не подходят.",
                                        "Choose a folder on a drive of this computer: network drives and CDs won't do.",
                                        "Elige una carpeta en un disco de este equipo: las unidades de red y los CD no sirven." } },
            { "temp.err.drive", new[] { "Диск {0} недоступен.", "Drive {0} isn't available.", "La unidad {0} no está disponible." } },
            { "temp.err.fat", new[] { "Диск {0} в FAT32: файл больше 4 ГБ на нём не поместится, а длинная запись бывает больше. Подойдёт NTFS или exFAT.",
                                      "Drive {0} is FAT32: it can't hold files over 4 GB, and a long recording can be bigger. NTFS or exFAT will do.",
                                      "La unidad {0} es FAT32: no admite archivos de más de 4 GB y una grabación larga puede superarlos. Sirven NTFS o exFAT." } },
            { "temp.err.space", new[] { "На диске {0} свободно {1} ГБ, а нужно около {2} ГБ.",
                                        "Drive {0} has {1} GB free, but about {2} GB is needed.",
                                        "La unidad {0} tiene {1} GB libres, pero hacen falta unos {2} GB." } },
            { "temp.err.denied", new[] { "Windows не даёт ShRePlay писать в {0}.", "Windows doesn't let ShRePlay write to {0}.", "Windows no deja a ShRePlay escribir en {0}." } },
            { "temp.err.write", new[] { "Не получается писать в {0}: {1}", "Can't write to {0}: {1}", "No se puede escribir en {0}: {1}" } },
            { "temp.err.capture", new[] { "ShRePlay Capture не может писать в {0} (защита Windows или нет места).",
                                          "ShRePlay Capture can't write to {0} (Windows protection or no free space).",
                                          "ShRePlay Capture no puede escribir en {0} (protección de Windows o falta de espacio)." } },
            { "temp.fallback", new[] { "Буфер — в стандартной папке", "Buffer is in the default folder", "El búfer está en la carpeta predeterminada" } },
            { "temp.notice", new[] { "Папка для временных файлов {0} не работает: {1} Пока буфер в стандартной папке. ShRePlay попробует её снова при следующем запуске или после «Сохранить».",
                                     "The temporary files folder {0} isn't working: {1} For now the buffer is in the default folder. ShRePlay tries it again on the next start or after “Save”.",
                                     "La carpeta de archivos temporales {0} no funciona: {1} Por ahora el búfer está en la carpeta predeterminada. ShRePlay lo volverá a intentar en el próximo inicio o al pulsar «Guardar»." } },
            // buffer in memory, pause when idle
            { "ram", new[] { "Держать буфер в оперативной памяти (ОЗУ)", "Keep the buffer in memory (RAM)", "Guardar el búfer en la memoria (RAM)" } },
            { "ram.hint", new[] { "Займёт ≈ {0} ГБ из {1} ГБ памяти, на диск пишутся только клипы и записи. Если памяти не хватает играм и программам, сними галочку.",
                                  "Takes ≈ {0} GB of {1} GB of memory; only clips and recordings go to the disk. If games and programs are short of memory, untick this.",
                                  "Ocupa ≈ {0} GB de {1} GB de memoria; al disco solo van clips y grabaciones. Si a los juegos y programas les falta memoria, desmárcalo." } },
            { "ram.much", new[] { "Это больше четверти памяти: лучше укоротить клип или держать буфер на диске.",
                                  "That is over a quarter of the memory: better shorten the clip or keep the buffer on the disk.",
                                  "Es más de un cuarto de la memoria: mejor acorta el clip o deja el búfer en el disco." } },
            { "ram.short", new[] { "буфер в ОЗУ", "buffer in RAM", "búfer en RAM" } },
            { "ram.fallback", new[] { "Буфер перенесён на диск", "Buffer moved to the disk", "Búfer movido al disco" } },
            { "ram.err.need", new[] { "Не хватает оперативной памяти: нужно ≈ {0} ГБ, свободно {1} ГБ.",
                                      "Not enough free memory: ≈ {0} GB needed, {1} GB free.",
                                      "No hay suficiente memoria libre: se necesitan ≈ {0} GB y hay {1} GB libres." } },
            { "ram.err.low", new[] { "Свободной оперативной памяти осталось {0} ГБ.",
                                     "Only {0} GB of memory is left free.",
                                     "Solo quedan {0} GB de memoria libre." } },
            { "ram.err.alloc", new[] { "Windows не дала памяти для буфера.", "Windows gave no memory for the buffer.", "Windows no dio memoria para el búfer." } },
            { "ram.notice", new[] { "Буфер пока на диске, а не в ОЗУ. {0} ShRePlay попробует снова при следующем запуске или после «Сохранить».",
                                    "For now the buffer is on the disk, not in RAM. {0} ShRePlay tries again on the next start or after “Save”.",
                                    "Por ahora el búfer está en el disco, no en la RAM. {0} ShRePlay lo volverá a intentar en el próximo inicio o al pulsar «Guardar»." } },
            { "idle", new[] { "Пауза при простое", "Pause when idle", "Pausa por inactividad" } },
            { "idle.off", new[] { "Никогда", "Never", "Nunca" } },
            { "idle.after", new[] { "Через {0} мин", "After {0} min", "Tras {0} min" } },
            { "idle.hint", new[] { "Пока нет ни мыши, ни клавиатуры, ни геймпада, ни звука, буфер на паузе и сразу пишет дальше при любом из них. «Начать запись» не прерывается.",
                                   "While there is no mouse, keyboard, gamepad or sound, the buffer is paused; it goes on at once when any is back. “Start recording” is never paused.",
                                   "Sin ratón, teclado, mando ni sonido, el búfer se pausa y sigue en cuanto vuelve cualquiera. «Iniciar grabación» nunca se pausa." } },
            { "status.idle", new[] { "●  Буфер на паузе: за компьютером никого нет",
                                     "●  Buffer paused: nobody at the computer",
                                     "●  Búfer en pausa: no hay nadie en el equipo" } },
            { "tray.idle", new[] { "буфер на паузе (простой)", "buffer paused (idle)", "búfer en pausa (inactivo)" } },
            { "toast.idle", new[] { "Буфер был на паузе", "The buffer was paused", "El búfer estaba en pausa" } },
            { "toast.idle.d", new[] { "Компьютер простаивал, запись только что продолжилась",
                                      "The computer was idle, recording has just started again",
                                      "El equipo estaba inactivo, la grabación acaba de reanudarse" } },
            { "sound", new[] { "Звук для клипов и записи", "Sound for clips and recording", "Sonido para clips y grabación" } },
            { "sound.hint", new[] { "Слышно и в полноэкранной игре, где плашку не видно",
                                    "Handy in exclusive fullscreen, where the notice can't be shown",
                                    "Útil en pantalla completa exclusiva, donde no se ve el aviso" } },
            { "autostart", new[] { "Запускать вместе с Windows (тихо, в трее)",
                                   "Start with Windows (quietly, in the tray)",
                                   "Iniciar con Windows (en segundo plano, en la bandeja)" } },
            { "status.on", new[] { "●  Запись идёт — {0}", "●  Recording — {0}", "●  Grabando — {0}" } },
            { "status.starting", new[] { "●  Запуск записи…", "●  Starting…", "●  Iniciando…" } },
            { "status.rec", new[] { "●  Идёт запись {0} — {1}", "●  Recording video {0} — {1}", "●  Grabando vídeo {0} — {1}" } },
            { "status.paused", new[] { "●  Запись на паузе ({0}) — {1}", "●  Recording paused ({0}) — {1}", "●  Grabación en pausa ({0}) — {1}" } },
            { "autostart.store", new[] { "Автозапуск — в параметрах Windows…", "Startup settings in Windows…", "Inicio automático en Windows…" } },
            { "status.off", new[] { "●  Запись не идёт", "●  Not recording", "●  No se está grabando" } },
            { "describe", new[] { "монитор {0} · {1}p {2} · 60 FPS", "monitor {0} · {1}p {2} · 60 FPS", "monitor {0} · {1}p {2} · 60 FPS" } },
            { "btn.save", new[] { "Сохранить", "Save", "Guardar" } },
            { "btn.close", new[] { "Закрыть", "Close", "Cerrar" } },
            { "btn.saved", new[] { "Сохранено ✓", "Saved ✓", "Guardado ✓" } },
            { "unsaved.text", new[] { "Сохранить изменения в настройках?", "Save your changes to the settings?", "¿Guardar los cambios en los ajustes?" } },
            { "btn.dontsave", new[] { "Не сохранять", "Don't save", "No guardar" } },
            { "btn.cancel", new[] { "Отмена", "Cancel", "Cancelar" } },
            { "btn.logs", new[] { "Логи", "Logs", "Registros" } },
            { "report.button", new[] { "Сообщить об ошибке", "Report a problem", "Informar de un problema" } },

            // problem report (the app sends nothing itself: the user sends the e-mail)
            { "report.title", new[] { "ShRePlay — сообщить об ошибке", "ShRePlay — Report a problem", "ShRePlay — Informar de un problema" } },
            { "report.intro", new[] {
                "ShRePlay сам ничего не отправляет. Ниже — весь отчёт: он попадёт к разработчику, только если ты сам отправишь письмо на {0}. Имя пользователя, имя компьютера и названия микрофонов уже заменены. Всё остальное, что не хочешь показывать, можно стереть прямо в тексте.",
                "ShRePlay sends nothing by itself. Below is the whole report: the developer gets it only if you send the e-mail to {0} yourself. Your user name, computer name and microphone names are already replaced. Anything else you don't want to share can be deleted right in the text.",
                "ShRePlay no envía nada por sí solo. Abajo está el informe completo: el desarrollador solo lo recibe si tú mismo envías el correo a {0}. Tu nombre de usuario, el nombre del equipo y los nombres de los micrófonos ya están sustituidos. Puedes borrar en el texto cualquier otra cosa que no quieras compartir." } },
            { "report.crash", new[] { "В прошлый раз ShRePlay закрылся из-за ошибки. Напиши, что ты делал перед этим, — это очень поможет её найти.",
                                      "Last time ShRePlay closed because of an error. Write what you were doing just before: it helps a lot to find it.",
                                      "La última vez ShRePlay se cerró por un error. Escribe qué estabas haciendo justo antes: ayuda mucho a encontrarlo." } },
            { "report.what", new[] { "Что случилось?", "What happened?", "¿Qué ha pasado?" } },
            { "report.what.hint", new[] { "Например: «нажал Alt+F10 в игре — клип не сохранился, плашка была красная».",
                                          "For example: “pressed Alt+F10 in a game, no clip was saved, the notice was red”.",
                                          "Por ejemplo: «pulsé Alt+F10 en un juego, no se guardó el clip y el aviso salió en rojo»." } },
            { "report.body", new[] { "Отчёт (уйдёт вместе с письмом)", "Report (goes with the e-mail)", "Informe (va con el correo)" } },
            { "report.send", new[] { "Открыть письмо", "Open e-mail", "Abrir correo" } },
            { "report.show", new[] { "Показать файл", "Show file", "Mostrar archivo" } },
            { "report.copy", new[] { "Копировать", "Copy", "Copiar" } },
            { "report.copied", new[] { "Отчёт скопирован — вставь его в письмо (Ctrl+V).", "Report copied: paste it into an e-mail (Ctrl+V).", "Informe copiado: pégalo en un correo (Ctrl+V)." } },
            { "report.copyfail", new[] { "Скопировать отчёт не получилось — приложи файл (кнопка «Показать файл»).",
                                         "Couldn't copy the report: attach the file instead (“Show file”).",
                                         "No se pudo copiar el informe: adjunta el archivo («Mostrar archivo»)." } },
            { "report.sent", new[] {
                "Отчёт сохранён и скопирован. В открывшемся письме замени первую строку на отчёт (Ctrl+V) или приложи файл (кнопка «Показать файл»). Письмо не открылось? Напиши на {0} с любой почты, например на сайте Gmail.",
                "Report saved and copied. In the e-mail that opened, replace the first line with the report (Ctrl+V) or attach the file (“Show file”). No e-mail opened? Write to {0} from any mailbox, for example on the Gmail website.",
                "Informe guardado y copiado. En el correo que se abrió, sustituye la primera línea por el informe (Ctrl+V) o adjunta el archivo («Mostrar archivo»). ¿No se abrió ningún correo? Escribe a {0} desde cualquier correo, por ejemplo en la web de Gmail." } },
            { "report.nomail", new[] {
                "Почтовая программа не открылась. Отчёт сохранён и скопирован: напиши на {0} с любой почты (например, на сайте Gmail) и вставь его (Ctrl+V) или приложи файл (кнопка «Показать файл»).",
                "No mail program opened. The report is saved and copied: write to {0} from any mailbox (for example on the Gmail website) and paste it (Ctrl+V) or attach the file (“Show file”).",
                "No se abrió ningún programa de correo. El informe está guardado y copiado: escribe a {0} desde cualquier correo (por ejemplo, en la web de Gmail) y pégalo (Ctrl+V) o adjunta el archivo («Mostrar archivo»)." } },
            { "report.savefail", new[] { "Не удалось сохранить файл отчёта: {0}", "Couldn't save the report file: {0}", "No se pudo guardar el archivo del informe: {0}" } },
            { "report.address", new[] { "Почта для отчётов: {0}", "E-mail for reports: {0}", "Correo para informes: {0}" } },
            { "report.mail.subject", new[] { "ShRePlay {0}: отчёт об ошибке", "ShRePlay {0}: problem report", "ShRePlay {0}: informe de problema" } },
            { "report.mail.paste", new[] { "[Вставь сюда полный отчёт (Ctrl+V) или приложи файл {0}]",
                                           "[Paste the full report here (Ctrl+V) or attach the file {0}]",
                                           "[Pega aquí el informe completo (Ctrl+V) o adjunta el archivo {0}]" } },
            { "crash.title", new[] { "ShRePlay закрылся из-за ошибки", "ShRePlay closed because of an error", "ShRePlay se cerró por un error" } },
            { "crash.text", new[] {
                "Это случилось в прошлый раз. Отправь разработчику отчёт, чтобы ошибку исправили: перед отправкой ты увидишь его целиком, а сам ShRePlay ничего не отправляет.",
                "It happened the last time it ran. Send the developer a report so it gets fixed: you will see all of it before sending, and ShRePlay itself sends nothing.",
                "Ocurrió la última vez que se ejecutó. Envía un informe al desarrollador para que lo arregle: verás todo el informe antes de enviarlo y ShRePlay no envía nada por sí solo." } },
            { "crash.view", new[] { "Посмотреть отчёт", "View report", "Ver informe" } },
            { "crash.later", new[] { "Не сейчас", "Not now", "Ahora no" } },
            { "hotkey.taken", new[] { "Сочетание {0} уже занято другой программой (например, ShadowPlay). Выбери другое.",
                                      "{0} is already used by another program (e.g. ShadowPlay). Pick a different one.",
                                      "{0} ya lo usa otro programa (p. ej., ShadowPlay). Elige otra combinación." } },

            // about window (links open in the browser only when clicked: the app itself never goes online)
            { "about", new[] { "О программе", "About ShRePlay", "Acerca de ShRePlay" } },
            { "about.title", new[] { "О программе ShRePlay", "About ShRePlay", "Acerca de ShRePlay" } },
            { "about.version", new[] { "Версия {0}", "Version {0}", "Versión {0}" } },
            { "about.links", new[] { "Ссылки", "Links", "Enlaces" } },
            { "about.project", new[] { "Страница проекта", "Project page", "Página del proyecto" } },
            { "about.news", new[] { "Что нового", "What's new", "Novedades" } },
            { "about.privacy", new[] { "Политика конфиденциальности", "Privacy policy", "Política de privacidad" } },
            { "about.support", new[] { "Поддержка", "Support", "Soporte" } },
            { "about.components", new[] { "Компоненты", "Components", "Componentes" } },
            { "about.offline", new[] { "ShRePlay сам не выходит в интернет и не проверяет обновления. Ссылки открываются в браузере, только когда ты на них нажимаешь.",
                                       "ShRePlay never goes online by itself and doesn't check for updates. Links open in your browser only when you click them.",
                                       "ShRePlay no se conecta a internet por sí solo ni busca actualizaciones. Los enlaces se abren en el navegador solo cuando haces clic en ellos." } },
            { "about.mailcopied", new[] { "Адрес скопирован. Если почта не открылась, напиши на него с любой почты.",
                                          "Address copied. If no e-mail opened, write to it from any mailbox.",
                                          "Dirección copiada. Si no se abrió ningún correo, escribe a esa dirección desde cualquier cuenta." } },
            { "about.linkcopied", new[] { "Браузер не открылся — ссылка скопирована, вставь её в адресную строку.",
                                          "No browser opened: the link is copied, paste it into the address bar.",
                                          "No se abrió el navegador: el enlace está copiado, pégalo en la barra de direcciones." } },

            // tray
            { "tray.save", new[] { "Сохранить клип", "Save clip", "Guardar clip" } },
            { "tray.rec.start", new[] { "Начать запись", "Start recording", "Iniciar grabación" } },
            { "tray.rec.stop", new[] { "Остановить запись", "Stop recording", "Detener grabación" } },
            { "tray.recording", new[] { "идёт запись {0}", "recording {0}", "grabando {0}" } },
            { "tray.paused", new[] { "запись на паузе {0}", "recording paused {0}", "grabación en pausa {0}" } },
            { "tray.rec.pause", new[] { "Пауза", "Pause", "Pausar" } },
            { "tray.rec.resume", new[] { "Продолжить запись", "Resume recording", "Reanudar grabación" } },
            { "tray.hint", new[] { "ShRePlay работает в трее", "ShRePlay is running in the tray", "ShRePlay se ejecuta en la bandeja" } },
            { "tray.hint.d", new[] { "{0} — клип, {1} — запись", "{0} saves a clip, {1} records", "{0} guarda un clip, {1} graba" } },
            { "tray.open", new[] { "Открыть папку с клипами", "Open clips folder", "Abrir carpeta de clips" } },
            { "tray.settings", new[] { "Настройки…", "Settings…", "Ajustes…" } },
            { "tray.report", new[] { "Сообщить об ошибке…", "Report a problem…", "Informar de un problema…" } },
            { "tray.exit", new[] { "Выход", "Exit", "Salir" } },
            { "tray.on", new[] { "запись идёт · {0}", "recording · {0}", "grabando · {0}" } },
            { "tray.off", new[] { "запись не идёт", "not recording", "sin grabar" } },
            { "nofmpeg", new[] { "Рядом с ShRePlay.exe не найден ShRePlayCapture.exe (он записывает экран).\nРаспакуй архив целиком, в одну папку.",
                                 "ShRePlayCapture.exe (the screen recorder) was not found next to ShRePlay.exe.\nExtract the whole archive into one folder.",
                                 "No se encontró ShRePlayCapture.exe (el grabador de pantalla) junto a ShRePlay.exe.\nExtrae todo el archivo en una misma carpeta." } },
            { "toast.hotkey", new[] { "{0} занято другой программой", "{0} is used by another program", "{0} lo usa otro programa" } },
            { "toast.hotkey.d", new[] { "Освободи его в NVIDIA App (оверлей, мгновенный повтор) или выбери другое в настройках",
                                        "Free it in the NVIDIA App (overlay, Instant Replay) or pick another one in settings",
                                        "Libérala en NVIDIA App (superposición, repetición) o elige otra en los ajustes" } },

            // graphics card notice
            { "gpu.title", new[] { "Нужна видеокарта NVIDIA", "An NVIDIA graphics card is required", "Se necesita una tarjeta gráfica NVIDIA" } },
            { "gpu.text", new[] { "ShRePlay кодирует видео блоком NVENC внутри видеокарты NVIDIA — поэтому запись почти не нагружает игру. Подходят GeForce GTX 16-й серии, RTX 20-й серии и новее с драйвером {0} или новее. С видеокартами AMD и Intel, а также с GTX 10-й серии и старше приложение работать не будет.",
                                  "ShRePlay encodes video with NVENC, the encoder built into NVIDIA graphics cards, so recording barely affects your game. It works with GeForce GTX 16 series, RTX 20 series and newer, with driver {0} or newer. It won't work with AMD or Intel graphics, or with GTX 10 series and older.",
                                  "ShRePlay codifica el vídeo con NVENC, el codificador integrado en las tarjetas NVIDIA, así que grabar apenas afecta al juego. Funciona con GeForce GTX serie 16, RTX serie 20 y posteriores, con el controlador {0} o más reciente. No funciona con gráficas AMD o Intel, ni con la serie GTX 10 o anteriores." } },
            { "gpu.process", new[] { "Экран записывает отдельный процесс «ShRePlay Capture» (ShRePlayCapture.exe — это FFmpeg). В диспетчере задач у него видна нагрузка на видеокарту 10–40 %: это работает блок кодирования видео (Video Encode), а не тот, что рисует игру, поэтому FPS почти не меняется.",
                                     "The screen is recorded by a separate process, \"ShRePlay Capture\" (ShRePlayCapture.exe, which is FFmpeg). Task Manager shows it using 10–40 % of the GPU: that is the video encoder (Video Encode), not the part that draws your game, so FPS barely changes.",
                                     "La pantalla la graba un proceso aparte, «ShRePlay Capture» (ShRePlayCapture.exe, que es FFmpeg). El Administrador de tareas muestra que usa un 10–40 % de la GPU: es el codificador de vídeo (Video Encode), no la parte que dibuja el juego, así que los FPS apenas cambian." } },
            { "gpu.ok", new[] { "✓  Найдена {0}, драйвер {1} — подходит.", "✓  Found {0}, driver {1} — supported.", "✓  Detectada {0}, controlador {1}: compatible." } },
            { "gpu.old", new[] { "!  Найдена {0}, драйвер {1} — нужен {2} или новее. Обнови драйвер в NVIDIA App. Для GTX 10-й серии и старше такой драйвер не выходит.",
                                 "!  Found {0}, driver {1} — {2} or newer is needed. Update it in the NVIDIA App. GTX 10 series and older don't get this driver.",
                                 "!  Detectada {0}, controlador {1}: se necesita {2} o posterior. Actualízalo en NVIDIA App. La serie GTX 10 y anteriores no reciben ese controlador." } },
            { "gpu.found", new[] { "Найдена {0}.", "Found {0}.", "Detectada {0}." } },
            { "gpu.none", new[] { "✗  Видеокарта NVIDIA не найдена (есть: {0}) — запись работать не будет.",
                                  "✗  No NVIDIA graphics card found (this PC has: {0}) — recording won't work.",
                                  "✗  No se encontró una tarjeta NVIDIA (este PC tiene: {0}): la grabación no funcionará." } },
            { "gpu.dontshow", new[] { "Не показывать снова", "Don't show again", "No volver a mostrar" } },
            { "gpu.accept", new[] { "Принять", "Accept", "Aceptar" } },

            // recorder
            { "err.nomonitor", new[] { "Не найден ни один монитор", "No monitor found", "No se encontró ningún monitor" } },
            { "err.ffstart", new[] { "Не удалось запустить захват экрана (ShRePlayCapture.exe): {0}", "Could not start screen capture (ShRePlayCapture.exe): {0}", "No se pudo iniciar la captura (ShRePlayCapture.exe): {0}" } },
            { "err.ffclosed", new[] { "Процесс захвата ShRePlay Capture закрылся — перезапускаю запись…", "The ShRePlay Capture process closed — restarting the recording…", "El proceso ShRePlay Capture se cerró: reiniciando la grabación…" } },
            { "err.ffdead", new[] { "Процесс захвата ShRePlay Capture не пишет видео. Перезапусти ShRePlay (правый клик по значку в трее → Выход).",
                                    "The ShRePlay Capture process isn't writing video. Restart ShRePlay (right-click the tray icon → Exit).",
                                    "El proceso ShRePlay Capture no graba vídeo. Reinicia ShRePlay (clic derecho en el icono de la bandeja → Salir)." } },
            { "toast.ffclosed", new[] { "Захват экрана закрылся", "Screen capture closed", "La captura de pantalla se cerró" } },
            { "toast.ffclosed.d", new[] { "Запускаю запись заново", "Starting the recording again", "Volviendo a iniciar la grabación" } },
            { "toast.ffdead", new[] { "Запись не идёт", "Not recording", "No se está grabando" } },
            { "toast.ffdead.d", new[] { "Захват экрана не пишет видео — перезапусти ShRePlay", "Screen capture isn't writing video — restart ShRePlay", "La captura de pantalla no graba vídeo: reinicia ShRePlay" } },
            { "ff.driver", new[] { "Драйвер NVIDIA слишком старый для записи: нужен 610 или новее. Обнови его в NVIDIA App и перезапусти ShRePlay.",
                                   "The NVIDIA driver is too old for recording: 610 or newer is needed. Update it in the NVIDIA App and restart ShRePlay.",
                                   "El controlador de NVIDIA es demasiado antiguo: se necesita el 610 o posterior. Actualízalo en NVIDIA App y reinicia ShRePlay." } },
            { "ff.otherGpu", new[] { "NVENC не запустился: картинка идёт через другую видеокарту (ноутбук с двумя видеокартами). Параметры Windows → Система → Дисплей → Графика: для ShRePlayCapture.exe выбери «Высокая производительность» (NVIDIA) и перезапусти ShRePlay.",
                                     "NVENC didn't start: the picture comes through another graphics card (laptop with two GPUs). Windows Settings → System → Display → Graphics: set ShRePlayCapture.exe to \"High performance\" (NVIDIA) and restart ShRePlay.",
                                     "NVENC no arrancó: la imagen pasa por otra tarjeta gráfica (portátil con dos GPU). Configuración de Windows → Sistema → Pantalla → Gráficos: pon ShRePlayCapture.exe en «Alto rendimiento» (NVIDIA) y reinicia ShRePlay." } },
            { "ff.noNvidia", new[] { "NVENC недоступен: нет видеокарты NVIDIA или не установлен её драйвер.",
                                     "NVENC is not available: no NVIDIA graphics card, or its driver is not installed.",
                                     "NVENC no está disponible: no hay tarjeta NVIDIA o su controlador no está instalado." } },
            { "err.failing", new[] { "Запись не запускается: {0}", "Recording fails to start: {0}", "La grabación no arranca: {0}" } },
            { "toast.stopped", new[] { "Запись остановилась", "Recording stopped", "La grabación se detuvo" } },
            { "toast.stopped.d", new[] { "Подробности в настройках и в логе", "Details in settings and the log", "Detalles en los ajustes y en el registro" } },
            { "toast.scale", new[] { "Уменьшение до {0}p не сработало", "Scaling to {0}p didn't work", "El escalado a {0}p no funcionó" } },
            { "toast.scale.d", new[] { "Пишу в родном разрешении {0}p", "Recording at native {0}p instead", "Grabando en {0}p nativo" } },
            { "toast.notrec", new[] { "Запись не идёт", "Not recording", "No se está grabando" } },
            { "toast.notrec.d", new[] { "Открой настройки ShRePlay", "Open ShRePlay settings", "Abre los ajustes de ShRePlay" } },
            { "toast.saving", new[] { "Сохраняю клип…", "Saving clip…", "Guardando clip…" } },
            { "toast.early", new[] { "Пока нечего сохранять", "Nothing to save yet", "Aún no hay nada que guardar" } },
            { "toast.early.d", new[] { "Запись только началась", "Recording has just started", "La grabación acaba de empezar" } },
            { "toast.nothing", new[] { "Нечего сохранять", "Nothing to save", "Nada que guardar" } },
            { "toast.nothing.d", new[] { "С прошлого клипа ничего не записалось", "Nothing new since the last clip", "Nada nuevo desde el último clip" } },
            { "save.blocked", new[] { "Сохранено в запасную папку", "Saved to the backup folder", "Guardado en la carpeta de reserva" } },
            { "save.blocked.d", new[] { "Windows не пускает в папку для клипов — см. окно ShRePlay",
                                        "Windows blocks the clips folder — see the ShRePlay window",
                                        "Windows bloquea la carpeta de clips: mira la ventana de ShRePlay" } },
            { "notice.cfa", new[] {
                "Защита Windows («Контролируемый доступ к папкам») не даёт ShRePlay сохранять в {0}. Пока видео сохраняются в {1}. Нажми «Разрешить…» → «Добавление разрешённого приложения» → «Недавно заблокированные приложения» → ShRePlay.",
                "Windows Security (Controlled folder access) does not let ShRePlay save to {0}. For now videos are saved to {1}. Click “Allow…” → “Add an allowed app” → “Recently blocked apps” → ShRePlay.",
                "Seguridad de Windows (Acceso controlado a carpetas) no deja a ShRePlay guardar en {0}. Por ahora los vídeos se guardan en {1}. Pulsa «Permitir…» → «Agregar una aplicación permitida» → «Aplicaciones bloqueadas recientemente» → ShRePlay." } },
            { "notice.cfa.btn", new[] { "Разрешить…", "Allow…", "Permitir…" } },
            { "border.denied", new[] { "Жёлтая рамка останется", "The yellow border stays", "El borde amarillo se queda" } },
            { "border.denied.d", new[] { "Windows не разрешил её убрать — см. окно ShRePlay",
                                         "Windows did not allow removing it — see the ShRePlay window",
                                         "Windows no permitió quitarlo: mira la ventana de ShRePlay" } },
            { "notice.border", new[] {
                "Пока идёт захват, Windows рисует жёлтую рамку вокруг экрана: ShRePlay не получил разрешения её убрать. Нажми «Открыть…», включи ShRePlay на странице про рамку снимков экрана и перезапусти ShRePlay.",
                "While capturing, Windows draws a yellow border around the screen: ShRePlay was not allowed to remove it. Click “Open…”, turn ShRePlay on under Screenshot borders, then restart ShRePlay.",
                "Durante la captura Windows dibuja un borde amarillo alrededor de la pantalla: ShRePlay no tiene permiso para quitarlo. Pulsa «Abrir…», activa ShRePlay en la página de bordes de captura y reinicia ShRePlay." } },
            { "notice.border.btn", new[] { "Открыть…", "Open…", "Abrir…" } },
            { "notice.cursor", new[] {
                "Если в {0} пропадает курсор мыши, это Windows: пока идёт захват экрана, она не рисует курсор поверх игры в эксклюзивном полноэкранном режиме. Выбери в игре полноэкранный режим в окне (без рамки).",
                "If the mouse pointer disappears in {0}, it's Windows: while the screen is being captured, it doesn't draw the pointer over a game in exclusive fullscreen. Choose borderless (fullscreen windowed) mode in the game.",
                "Si el puntero del ratón desaparece en {0}, es cosa de Windows: mientras se captura la pantalla, no dibuja el puntero sobre un juego en pantalla completa exclusiva. Elige en el juego el modo ventana sin bordes." } },
            { "notice.cursor.fso", new[] {
                "Если в {0} пропадает курсор мыши, это Windows: пока идёт захват экрана, она не рисует курсор поверх игры в эксклюзивном полноэкранном режиме. У {0} на вкладке «Совместимость» стоит «Отключить оптимизацию во весь экран»: сними эту галочку (правый щелчок по файлу → Свойства) или выбери в игре режим в окне без рамки.",
                "If the mouse pointer disappears in {0}, it's Windows: while the screen is being captured, it doesn't draw the pointer over a game in exclusive fullscreen. {0} has “Disable fullscreen optimizations” ticked on its Compatibility tab: untick it (right-click the file → Properties) or choose borderless mode in the game.",
                "Si el puntero del ratón desaparece en {0}, es cosa de Windows: mientras se captura la pantalla, no dibuja el puntero sobre un juego en pantalla completa exclusiva. {0} tiene desactivadas las optimizaciones de pantalla completa en la pestaña «Compatibilidad»: vuelve a activarlas (clic derecho en el archivo → Propiedades) o elige en el juego el modo ventana sin bordes." } },
            { "toast.saved", new[] { "Клип сохранён", "Clip saved", "Clip guardado" } },
            { "toast.failed", new[] { "Не удалось сохранить клип", "Couldn't save the clip", "No se pudo guardar el clip" } },
            { "toast.restarted", new[] { "Запись перезапустилась", "Recording restarted", "La grabación se reinició" } },
            { "toast.restarted.d", new[] { "Попробуй сохранить ещё раз через пару секунд", "Try saving again in a couple of seconds", "Vuelve a intentarlo en un par de segundos" } },
            { "rec.started", new[] { "Запись началась", "Recording started", "Grabación iniciada" } },
            { "rec.started.d", new[] { "{0} — остановить", "{0} to stop", "{0} para detener" } },
            { "rec.paused", new[] { "Запись на паузе", "Recording paused", "Grabación en pausa" } },
            { "rec.paused.d", new[] { "Записано {0}", "{0} recorded", "{0} grabado" } },
            { "rec.paused.key", new[] { "{0} — продолжить", "{0} to resume", "{0} para reanudar" } },
            { "rec.resumed", new[] { "Запись продолжается", "Recording resumed", "Grabación reanudada" } },
            { "rec.resumed.d", new[] { "С ~2 секунд до нажатия · записано {0}", "From ~2 seconds before the press · {0} recorded", "Desde ~2 segundos antes · {0} grabado" } },
            { "rec.none", new[] { "Нет активной записи", "No active recording", "No hay ninguna grabación" } },
            { "rec.none.d", new[] { "Пауза работает во время записи", "Pause works while recording", "La pausa funciona mientras se graba" } },
            { "rec.saving", new[] { "Сохраняю запись…", "Saving recording…", "Guardando grabación…" } },
            { "rec.saved", new[] { "Запись сохранена", "Recording saved", "Grabación guardada" } },
            { "rec.recovered", new[] { "Восстановлена прерванная запись", "Recovered an interrupted recording", "Grabación interrumpida recuperada" } },
            { "rec.failed", new[] { "Не удалось сохранить запись", "Couldn't save the recording", "No se pudo guardar la grabación" } },
            { "rec.aside", new[] { "Части записи отложены в папку ShRePlay\\failed (Логи → на уровень выше)", "Its pieces were moved to the ShRePlay\\failed folder (Logs → one level up)", "Sus partes se movieron a la carpeta ShRePlay\\failed (Registros → un nivel arriba)" } },
            { "rec.aside.at", new[] { "Части записи отложены в папку {0}", "Its pieces were moved to {0}", "Sus partes se movieron a {0}" } },
            { "rec.novideo", new[] { "В ней нет видео: захват экрана не работал", "It has no video: screen capture wasn't working", "No tiene vídeo: la captura de pantalla no funcionaba" } },
            { "rec.suffix", new[] { " (восстановлено)", " (recovered)", " (recuperado)" } },
            { "err.fftimeout", new[] { "ffmpeg не ответил вовремя", "ffmpeg did not respond in time", "ffmpeg no respondió a tiempo" } },
            { "err.ffexit", new[] { "ffmpeg завершился с ошибкой", "ffmpeg exited with an error", "ffmpeg terminó con un error" } },
        };
    }
}
