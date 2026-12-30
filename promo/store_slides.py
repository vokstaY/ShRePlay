# Microsoft Store screenshots for ShRePlay (3840x2160 PNG, the most the Store takes): a headline over a big ShRePlay window, in every language.
# The window pictures come from promo/shots/shots.ps1 (Windows): <lang>-main.png and <lang>-recording.png of the page at 400 %, <lang>-settings.png at 250 %.
# They go on the slides 1:1 and are never enlarged: a 100 % window blown up has ragged text.
#   python3 promo/store_slides.py <pictures folder> <out folder> [ru en ...]
# Writes <out>/<lang>/1-main.png, 2-recording.png, 3-settings.png and <out>/preview.png (all of them, Store size).
# Needs Pillow with raqm (Hindi shaping), Inter (fonts-inter) and Noto Sans Devanagari (fonts-noto-core).
import os
import re
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

S = 2                      # everything below is laid out for 1920x1080 and drawn S times as large
W, H = 1920 * S, 1080 * S
GREEN = (118, 185, 0)
KEY_GREEN = (150, 215, 40)
WHITE = (245, 246, 248)
GREY = (168, 172, 182)
ROW = (222, 224, 230)
FOOT = (130, 134, 146)
INTER = '/usr/share/fonts/opentype/inter/Inter-%s.otf'
DEVA = '/usr/share/fonts/truetype/noto/NotoSansDevanagari-%s.ttf'
PAGE_WIDTH = 650           # the ShRePlay page at 100 %, tells the scale of a picture
MAIN_MAX = (1420 * S, 830 * S)     # room for the main page window under the headline
SETTINGS_MAX = (1000 * S, 1040 * S)
FOOT_TEXT = 'Windows 11 · NVIDIA GeForce GTX 16 / RTX 20'

# [Alt+F10] = a hotkey, drawn green. Units as the app writes them (L.Duration).
TEXT = {
    'en': dict(main=("Save the last minutes of your game with one key",
                     "[Alt+F10] saves a clip of the last 30 sec – 10 min. ShRePlay waits quietly in the tray."),
               recording=("Record as long as you need, pause any time",
                          "[Alt+F9] starts and stops, [Alt+P] pauses. 60 FPS, game sound and your mic in one track."),
               settings=("Everything on one page",
                         ["Clip length from 30 sec to 10 min", "Your own hotkeys", "1080p, 1440p or 4K · H.264 or HEVC",
                          "A folder per game for your clips", "Buffer in RAM or on any drive"],
                         FOOT_TEXT + " and newer")),
    'ru': dict(main=("Сохраняй последние минуты игры одной клавишей",
                     "[Alt+F10] сохраняет клип последних 30 сек – 10 мин. ShRePlay тихо ждёт в трее."),
               recording=("Записывай сколько нужно, ставь на паузу когда угодно",
                          "[Alt+F9] — старт и стоп, [Alt+P] — пауза. 60 FPS, звук игры и микрофон в одной дорожке."),
               settings=("Всё на одной странице",
                         ["Длина клипа от 30 сек до 10 мин", "Свои сочетания клавиш", "1080p, 1440p или 4K · H.264 или HEVC",
                          "Клипы раскладываются по папкам игр", "Буфер в ОЗУ или на любом диске"],
                         FOOT_TEXT + " и новее")),
    'es': dict(main=("Guarda los últimos minutos de tu partida con una tecla",
                     "[Alt+F10] guarda un clip de los últimos 30 s – 10 min. ShRePlay espera en silencio en la bandeja."),
               recording=("Graba todo lo que necesites y pausa cuando quieras",
                          "[Alt+F9] inicia y detiene, [Alt+P] pausa. 60 FPS, sonido del juego y tu micro en una sola pista."),
               settings=("Todo en una sola página",
                         ["Duración del clip de 30 s a 10 min", "Tus propias teclas rápidas", "1080p, 1440p o 4K · H.264 o HEVC",
                          "Una carpeta por juego para tus clips", "El búfer en la RAM o en cualquier disco"],
                         FOOT_TEXT + " o posterior")),
    'de': dict(main=("Speichere die letzten Spielminuten mit einer Taste",
                     "[Alt+F10] speichert einen Clip der letzten 30 Sek. – 10 Min. ShRePlay wartet leise im Infobereich."),
               recording=("Nimm so lange auf, wie du willst – Pause jederzeit",
                          "[Alt+F9] startet und stoppt, [Alt+P] pausiert. 60 FPS, Spielsound und Mikrofon in einer Spur."),
               settings=("Alles auf einer Seite",
                         ["Cliplänge von 30 Sek. bis 10 Min.", "Eigene Tastenkombinationen", "1080p, 1440p oder 4K · H.264 oder HEVC",
                          "Ein Ordner pro Spiel für deine Clips", "Puffer im RAM oder auf jedem Laufwerk"],
                         FOOT_TEXT + " und neuer")),
    'fr': dict(main=("Sauvegardez les dernières minutes de jeu d'une seule touche",
                     "[Alt+F10] sauvegarde un clip des 30 s – 10 min passées. ShRePlay attend discrètement dans la zone de notification."),
               recording=("Enregistrez aussi longtemps que vous voulez, en pause à tout moment",
                          "[Alt+F9] démarre et arrête, [Alt+P] met en pause. 60 FPS, son du jeu et micro sur une seule piste."),
               settings=("Tout sur une seule page",
                         ["Durée du clip de 30 s à 10 min", "Vos propres raccourcis", "1080p, 1440p ou 4K · H.264 ou HEVC",
                          "Un dossier par jeu pour vos clips", "Le tampon en RAM ou sur le disque de votre choix"],
                         FOOT_TEXT + " ou plus récent")),
    'it': dict(main=("Salva gli ultimi minuti di gioco con un tasto",
                     "[Alt+F10] salva una clip degli ultimi 30 s – 10 min. ShRePlay aspetta in silenzio nell'area di notifica."),
               recording=("Registra quanto vuoi, metti in pausa quando vuoi",
                          "[Alt+F9] avvia e ferma, [Alt+P] mette in pausa. 60 FPS, audio del gioco e microfono in una sola traccia."),
               settings=("Tutto in una sola pagina",
                         ["Durata della clip da 30 s a 10 min", "Tasti di scelta rapida personalizzati", "1080p, 1440p o 4K · H.264 o HEVC",
                          "Una cartella per gioco per le tue clip", "Il buffer nella RAM o sul disco che preferisci"],
                         FOOT_TEXT + " o successive")),
    'pt': dict(main=("Salve os últimos minutos do seu jogo com uma tecla",
                     "[Alt+F10] salva um clipe dos últimos 30 s – 10 min. O ShRePlay espera em silêncio na área de notificação."),
               recording=("Grave pelo tempo que quiser, pause quando quiser",
                          "[Alt+F9] inicia e para, [Alt+P] pausa. 60 FPS, som do jogo e seu microfone em uma só faixa."),
               settings=("Tudo em uma só página",
                         ["Duração do clipe de 30 s a 10 min", "Suas próprias teclas de atalho", "1080p, 1440p ou 4K · H.264 ou HEVC",
                          "Uma pasta por jogo para seus clipes", "O buffer na RAM ou no disco que você preferir"],
                         FOOT_TEXT + " ou mais recente")),
    'uk': dict(main=("Зберігай останні хвилини гри однією клавішею",
                     "[Alt+F10] зберігає кліп останніх 30 с – 10 хв. ShRePlay тихо чекає у треї."),
               recording=("Записуй скільки треба, став на паузу будь-коли",
                          "[Alt+F9] — старт і стоп, [Alt+P] — пауза. 60 FPS, звук гри й мікрофон в одній доріжці."),
               settings=("Усе на одній сторінці",
                         ["Довжина кліпу від 30 с до 10 хв", "Власні сполучення клавіш", "1080p, 1440p або 4K · H.264 або HEVC",
                          "Кліпи розкладаються по папках ігор", "Буфер в ОЗП або на будь-якому диску"],
                         FOOT_TEXT + " і новіші")),
    'nb': dict(main=("Lagre de siste minuttene av spillet med én tast",
                     "[Alt+F10] lagrer et klipp av de siste 30 s – 10 min. ShRePlay venter stille i varslingsområdet."),
               recording=("Ta opp så lenge du vil, sett på pause når som helst",
                          "[Alt+F9] starter og stopper, [Alt+P] setter på pause. 60 FPS, spillyd og mikrofon i ett spor."),
               settings=("Alt på én side",
                         ["Klipplengde fra 30 s til 10 min", "Dine egne hurtigtaster", "1080p, 1440p eller 4K · H.264 eller HEVC",
                          "Én mappe per spill for klippene dine", "Bufferen i RAM eller på den disken du vil"],
                         FOOT_TEXT + " og nyere")),
    'hi': dict(main=("एक कुंजी से अपने गेम के आखिरी मिनट सहेजें",
                     "[Alt+F10] पिछले 30 सेकंड – 10 मिनट की क्लिप सहेजता है। ShRePlay चुपचाप सिस्टम ट्रे में इंतज़ार करता है।"),
               recording=("जितनी देर चाहें रिकॉर्ड करें, जब चाहें रोकें",
                          "[Alt+F9] शुरू और बंद करता है, [Alt+P] रोकता है। 60 FPS, गेम की आवाज़ और आपका माइक एक ही ट्रैक में।"),
               settings=("सब कुछ एक ही पेज पर",
                         ["क्लिप की लंबाई 30 सेकंड से 10 मिनट तक", "अपनी पसंद की हॉटकी", "1080p, 1440p या 4K · H.264 या HEVC",
                          "हर गेम की क्लिप अलग फ़ोल्डर में", "बफ़र RAM में या अपनी पसंद की ड्राइव पर"],
                         FOOT_TEXT + " या नए")),
}

# ---------------------------------------------------------------- text (Inter, Devanagari runs in Noto)

_fonts = {}


def font(weight, size, deva=False):
    key = (weight, size, deva)
    if key not in _fonts:
        if deva:
            _fonts[key] = ImageFont.truetype(DEVA % ('Bold' if weight in ('SemiBold', 'Bold') else 'Regular'), size,
                                             layout_engine=ImageFont.Layout.RAQM)
        else:
            _fonts[key] = ImageFont.truetype(INTER % weight, size)
    return _fonts[key]


def runs(text):
    """Split into Devanagari and other runs; spaces and punctuation stay with the run before them."""
    out = []
    for ch in text:
        deva = 'ऀ' <= ch <= 'ॿ'
        if out and (out[-1][1] == deva or not ch.isalnum()):
            out[-1][0] += ch
        else:
            out.append([ch, deva])
    return out


def parts(text, color):
    """'[Alt+F10] saves ...' -> [(text, color)], hotkeys green."""
    res = []
    for i, piece in enumerate(re.split(r'\[([^\]]+)\]', text)):
        if piece:
            res.append((piece, KEY_GREEN if i % 2 else color))
    return res


def width(d, segs, weight, size):
    return sum(d.textlength(t, font=font(weight, size, deva)) for s, _ in segs for t, deva in runs(s))


def draw(d, x, baseline, segs, weight, size):
    for s, color in segs:
        for t, deva in runs(s):
            f = font(weight, size, deva)
            d.text((x, baseline), t, font=f, fill=color, anchor='ls')
            x += d.textlength(t, font=f)


def wrap(d, text, weight, size, maxw):
    lines, cur = [], ''
    for word in text.split(' '):
        t = (cur + ' ' + word).strip()
        if width(d, [(t, None)], weight, size) <= maxw:
            cur = t
        else:
            lines.append(cur)
            cur = word
    lines.append(cur)
    return lines


def fit(d, segs, weight, size, maxw, smallest):
    while size > smallest and width(d, segs, weight, size) > maxw:
        size -= S
    return size

# ---------------------------------------------------------------- pictures


def background(glows):
    """Dark field with soft glows, drawn at quarter size, and a faint dot grid."""
    w, h = W // (4 * S), H // (4 * S)
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    t = xx / w * 0.6 + yy / h * 0.4
    img = np.stack([20 - 8 * t, 21 - 8 * t, 27 - 10 * t], axis=2)
    for cx, cy, r, color, a in glows:
        d2 = ((xx - cx / S / 4) ** 2 + (yy - cy / S / 4) ** 2) / (r / 4) ** 2
        img = img + np.exp(-d2)[..., None] * np.array(color, np.float32) * a
    bg = Image.fromarray(np.clip(img, 0, 255).astype(np.uint8), 'RGB').resize((W, H), Image.BICUBIC).convert('RGBA')
    dots = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    dd = ImageDraw.Draw(dots)
    for gy in range(18 * S, H, 36 * S):
        for gx in range(18 * S, W, 36 * S):
            dd.ellipse((gx - 1.3 * S, gy - 1.3 * S, gx + 1.3 * S, gy + 1.3 * S), fill=(255, 255, 255, 9))
    return Image.alpha_composite(bg, dots)


def rounded_mask(w, h, r, ss=2):
    m = Image.new('L', (w * ss, h * ss), 0)
    ImageDraw.Draw(m).rounded_rectangle((0, 0, w * ss - 1, h * ss - 1), r * ss, fill=255)
    return m.resize((w, h), Image.LANCZOS)


def window(src, room):
    """The window picture pixel for pixel (made smaller only if it does not fit), with Windows 11 corners and edge."""
    scale = src.width / PAGE_WIDTH
    src = src.convert('RGB')
    k = min(1, room[0] / src.width, room[1] / src.height)
    w, h = round(src.width * k), round(src.height * k)
    win = (src if k == 1 else src.resize((w, h), Image.LANCZOS)).convert('RGBA')
    r = 8 * scale * k
    win.putalpha(rounded_mask(w, h, r))
    ss = 2
    edge = Image.new('RGBA', (w * ss, h * ss), (0, 0, 0, 0))
    ImageDraw.Draw(edge).rounded_rectangle((0, 0, w * ss - 1, h * ss - 1), r * ss, outline=(255, 255, 255, 40),
                                           width=S * ss)
    return Image.alpha_composite(win, edge.resize((w, h), Image.LANCZOS))


def shadow(img, box, r, offset=24, blur=44, alpha=0.7):
    q = 4 * S       # drawn small, it is soft anyway
    m = Image.new('L', (W // q, H // q), 0)
    x0, y0, x1, y1 = [v / q for v in box]
    ImageDraw.Draw(m).rounded_rectangle((x0, y0 + offset / 4, x1, y1 + offset / 4), r / 4, fill=int(255 * alpha))
    m = m.filter(ImageFilter.GaussianBlur(blur / 4)).resize((W, H), Image.BICUBIC)
    sh = Image.new('RGBA', (W, H), (0, 0, 0, 255))
    sh.putalpha(m)
    return Image.alpha_composite(img, sh)


def place(img, win, x, y):
    img = shadow(img, (x, y, x + win.width, y + win.height), 16)
    img.alpha_composite(win, (int(x), int(y)))
    return img


def slide_top(win, head, sub):
    """Headline and a sub-line over the main page window."""
    img = background([(W / 2, H / 2 + 120 * S, 720, GREEN, 0.16), (260 * S, 60 * S, 760, (70, 110, 200), 0.08)])
    d = ImageDraw.Draw(img)
    hs = [(head, WHITE)]
    size = fit(d, hs, 'SemiBold', 58 * S, W - 140 * S, 40 * S)
    draw(d, (W - width(d, hs, 'SemiBold', size)) / 2, 114 * S, hs, 'SemiBold', size)
    ss = parts(sub, GREY)
    size = fit(d, ss, 'Regular', 30 * S, W - 120 * S, 22 * S)
    draw(d, (W - width(d, ss, 'Regular', size)) / 2, 172 * S, ss, 'Regular', size)
    top = 200 * S                                                   # the window in the middle of what is left
    return place(img, win, (W - win.width) // 2, top + (H - 24 * S - top - win.height) // 2)


def slide_side(win, head, rows, foot):
    """Headline and a short list on the left, the tall settings window on the right."""
    wx, wy = W - 130 * S - win.width, (H - win.height) // 2
    img = background([(wx + win.width / 2, H / 2, 680, GREEN, 0.16), (300 * S, 160 * S, 760, (70, 110, 200), 0.08)])
    d = ImageDraw.Draw(img)
    x, maxw = 120 * S, wx - 160 * S
    head_size = fit(d, [(head, WHITE)], 'SemiBold', 58 * S, maxw, 48 * S)    # one line if it can, else wrapped at full size
    if width(d, [(head, WHITE)], 'SemiBold', head_size) > maxw:
        head_size = 58 * S
    head_lines = wrap(d, head, 'SemiBold', head_size, maxw)
    row_lines = [wrap(d, r, 'Regular', 32 * S, maxw - 34 * S) for r in rows]
    foot_lines = wrap(d, foot, 'Medium', 23 * S, maxw)
    block = (len(head_lines) * 72 + 48 + sum(len(r) * 42 + 20 for r in row_lines) + 40 + len(foot_lines) * 32) * S
    y = (H - block) / 2
    for line in head_lines:
        draw(d, x, y + 58 * S, [(line, WHITE)], 'SemiBold', head_size)
        y += 72 * S
    y += 48 * S
    for lines in row_lines:
        d.ellipse((x, y + 16 * S, x + 12 * S, y + 28 * S), fill=GREEN)
        for line in lines:
            draw(d, x + 34 * S, y + 33 * S, [(line, ROW)], 'Regular', 32 * S)
            y += 42 * S
        y += 20 * S
    y += 40 * S
    for line in foot_lines:
        draw(d, x, y + 23 * S, [(line, FOOT)], 'Medium', 23 * S)
        y += 32 * S
    return place(img, win, wx, wy)


def make(src, out, lang):
    T = TEXT[lang]
    shots = {n: Image.open(os.path.join(src, '%s-%s.png' % (lang, n))) for n in ('main', 'recording', 'settings')}
    for name, need in (('main', 200 * S), ('recording', 200 * S), ('settings', 125 * S)):
        have = round(shots[name].width / PAGE_WIDTH * 100)
        if abs(have - need) > 4:
            print('  note: %s-%s.png was taken at about %d %%, %d %% is meant' % (lang, name, have, need))
    os.makedirs(os.path.join(out, lang), exist_ok=True)
    files = []
    for i, name in enumerate(('main', 'recording')):
        img = slide_top(window(shots[name], MAIN_MAX), *T[name])
        files.append(os.path.join(out, lang, '%d-%s.png' % (i + 1, name)))
        img.convert('RGB').save(files[-1], optimize=True)
    img = slide_side(window(shots['settings'], SETTINGS_MAX), *T['settings'])
    files.append(os.path.join(out, lang, '3-settings.png'))
    img.convert('RGB').save(files[-1], optimize=True)
    return files


def preview(out, langs, path):
    """All slides at roughly the size of the Store's screenshot strip (~450 px wide)."""
    tw, th, gap = 450, 253, 14
    f = font('SemiBold', 22)
    sheet = Image.new('RGB', (40 + 3 * tw + 2 * gap, 20 + len(langs) * (44 + th + 20)), (32, 32, 32))
    d = ImageDraw.Draw(sheet)
    y = 20
    for lang in langs:
        d.text((20, y), lang, font=f, fill=(235, 235, 235))
        y += 44
        for i, name in enumerate(('1-main', '2-recording', '3-settings')):
            im = Image.open(os.path.join(out, lang, name + '.png')).resize((tw, th), Image.LANCZOS)
            sheet.paste(im, (20 + i * (tw + gap), y))
        y += th + 20
    sheet.save(path)


if __name__ == '__main__':
    src, out = sys.argv[1], sys.argv[2]
    langs = sys.argv[3:] or list(TEXT)
    for lang in langs:
        for f in make(src, out, lang):
            print(f)
    preview(out, langs, os.path.join(out, 'preview.png'))
