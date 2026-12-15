import sys, numpy as np, cairocffi as cairo
from PIL import Image, ImageDraw, ImageFont, ImageFilter

W, H = 1920, 1080
FONTS = '/usr/share/fonts/opentype/inter/'
GREEN = (118, 185, 0)
ICON = '/home/claude/reclip/store/Assets/Square44x44Logo.targetsize-256.png'

TEXT = {
    'ru': dict(head="Сохраняй последние минуты игры одной клавишей",
               rows=[("Alt+F10", "Клип последних 30 сек – 10 мин"),
                     ("Alt+F9", "Обычная запись, Alt+P — пауза"),
                     ("60 FPS", "До 4K, H.264 или HEVC, звук и микрофон"),
                     ("NVENC", "Кодирует видеокарта — FPS в игре не падает")],
               foot="Windows 11 · NVIDIA GeForce GTX 16 / RTX 20 и новее",
               toast=("Клип сохранён", "2 мин · Desktop")),
    'en': dict(head="Save the last minutes of your game with one key",
               rows=[("Alt+F10", "Clip the last 30 sec – 10 min"),
                     ("Alt+F9", "Regular recording, Alt+P to pause"),
                     ("60 FPS", "Up to 4K, H.264 or HEVC, sound and mic"),
                     ("NVENC", "Your GPU encodes — games keep their FPS")],
               foot="Windows 11 · NVIDIA GeForce GTX 16 / RTX 20 series and newer",
               toast=("Clip saved", "2 min · Desktop")),
    'es': dict(head="Guarda los últimos minutos de tu partida con una tecla",
               rows=[("Alt+F10", "Clip de los últimos 30 s – 10 min"),
                     ("Alt+F9", "Grabación normal, Alt+P para pausar"),
                     ("60 FPS", "Hasta 4K, H.264 o HEVC, sonido y micro"),
                     ("NVENC", "Codifica la GPU: los juegos no pierden FPS")],
               foot="Windows 11 · NVIDIA GeForce GTX serie 16 / RTX serie 20 o posterior",
               toast=("Clip guardado", "2 min · Desktop")),
}

def font(weight, size):
    return ImageFont.truetype(FONTS + 'Inter-%s.otf' % weight, size)

def cairo_layer():
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, W, H)
    return s, cairo.Context(s)

def to_pil(surf):
    surf.flush()
    a = np.frombuffer(surf.get_data(), np.uint8).reshape(H, surf.get_stride() // 4, 4)[:, :W].astype(np.float32)
    alpha = a[..., 3:4]
    rgb = np.where(alpha > 0, a[..., 2::-1] * 255.0 / np.maximum(alpha, 1), 0)
    return Image.fromarray(np.concatenate([np.clip(rgb, 0, 255), alpha], axis=2).astype(np.uint8), 'RGBA')

def rrect(c, x, y, w, h, r):
    c.new_sub_path()
    c.arc(x + w - r, y + r, r, -np.pi / 2, 0)
    c.arc(x + w - r, y + h - r, r, 0, np.pi / 2)
    c.arc(x + r, y + h - r, r, np.pi / 2, np.pi)
    c.arc(x + r, y + r, r, np.pi, 1.5 * np.pi)
    c.close_path()

def background(win_box):
    # quarter-size field, smooth enough to upscale
    w, h = W // 4, H // 4
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    t = (xx / w * 0.6 + yy / h * 0.4)
    base = np.stack([18 - 8 * t, 19 - 8 * t, 24 - 10 * t], axis=2)
    def glow(cx, cy, r, color, a):
        d2 = ((xx - cx / 4) ** 2 + (yy - cy / 4) ** 2) / (r / 4) ** 2
        return np.exp(-d2)[..., None] * np.array(color, np.float32)[None, None, :] * a
    x0, y0, x1, y1 = win_box
    img = base + glow((x0 + x1) / 2, (y0 + y1) / 2, 560, GREEN, 0.20) \
               + glow(260, 120, 760, (70, 110, 200), 0.10) \
               + glow(520, 1000, 600, GREEN, 0.05)
    bg = Image.fromarray(np.clip(img, 0, 255).astype(np.uint8), 'RGB').resize((W, H), Image.BICUBIC).convert('RGBA')
    # faint dot grid for texture
    s, c = cairo_layer()
    c.set_source_rgba(1, 1, 1, 0.035)
    for gy in range(18, H, 36):
        for gx in range(18, W, 36):
            c.arc(gx, gy, 1.3, 0, 2 * np.pi)
            c.fill()
    return Image.alpha_composite(bg, to_pil(s))

def shadow(box, radius, offset, blur, alpha):
    w, h = W // 4, H // 4
    m = Image.new('L', (w, h), 0)
    x0, y0, x1, y1 = [v / 4 for v in box]
    ImageDraw.Draw(m).rounded_rectangle((x0, y0 + offset / 4, x1, y1 + offset / 4), radius / 4, fill=int(255 * alpha))
    m = m.filter(ImageFilter.GaussianBlur(blur / 4)).resize((W, H), Image.BICUBIC)
    sh = Image.new('RGBA', (W, H), (0, 0, 0, 255))
    sh.putalpha(m)
    return sh

def rounded_window(path):
    win = Image.open(path).convert('RGBA')
    win = win.crop((1, 1, win.width - 1, win.height - 1))   # the outer pixel ring holds bits of the desktop behind
    w, h = win.size
    s = cairo.ImageSurface(cairo.FORMAT_ARGB32, w, h)
    c = cairo.Context(s)
    rrect(c, 0, 0, w, h, 8)
    c.set_source_rgba(1, 1, 1, 1)
    c.fill()
    s.flush()
    a = np.frombuffer(s.get_data(), np.uint8).reshape(h, s.get_stride() // 4, 4)[:, :w, 3]
    arr = np.array(win)
    arr[..., 3] = (arr[..., 3].astype(np.uint16) * a // 255).astype(np.uint8)
    out = Image.fromarray(arr, 'RGBA')
    # thin light edge, like a Windows 11 window border
    s2 = cairo.ImageSurface(cairo.FORMAT_ARGB32, w, h)
    c2 = cairo.Context(s2)
    rrect(c2, 0.5, 0.5, w - 1, h - 1, 8)
    c2.set_source_rgba(1, 1, 1, 0.13); c2.set_line_width(1); c2.stroke()
    s2.flush()
    b = np.frombuffer(s2.get_data(), np.uint8).reshape(h, s2.get_stride() // 4, 4)[:, :w].astype(np.float32)
    ba = b[..., 3:4]
    brgb = np.where(ba > 0, b[..., 2::-1] * 255.0 / np.maximum(ba, 1), 0)
    edge = Image.fromarray(np.concatenate([np.clip(brgb, 0, 255), ba], axis=2).astype(np.uint8), 'RGBA')
    return Image.alpha_composite(out, edge)

def wrap(draw, text, f, maxw):
    lines, cur = [], ''
    for word in text.split(' '):
        t = (cur + ' ' + word).strip()
        if draw.textlength(t, font=f) <= maxw: cur = t
        else: lines.append(cur); cur = word
    lines.append(cur)
    return lines

def make(lang, shot, out):
    T = TEXT[lang]
    win = rounded_window(shot)
    ww, wh = win.size
    wx, wy = W - 150 - ww, max((H - wh) // 2, 146)
    img = background((wx, wy, wx + ww, wy + wh))
    img = Image.alpha_composite(img, shadow((wx, wy, wx + ww, wy + wh), 10, 26, 46, 0.75))
    img.alpha_composite(win, (wx, wy))

    # notification like the app's own, in the screen corner where it really appears
    tw, th, tx, ty = 426, 80, W - 30 - 426, 28
    img = Image.alpha_composite(img, shadow((tx, ty, tx + tw, ty + th), 8, 10, 24, 0.6))
    s, c = cairo_layer()
    rrect(c, tx, ty, tw, th, 8)
    c.save(); c.clip_preserve()
    c.set_source_rgba(28 / 255, 28 / 255, 32 / 255, 0.97); c.fill()
    c.set_source_rgb(*[v / 255 for v in GREEN]); c.rectangle(tx, ty, 6, th); c.fill()
    c.arc(tx + 28.5, ty + th / 2, 6.3, 0, 2 * np.pi); c.fill()
    c.restore()

    # feature chips
    x = 150
    row_y0 = 0  # set below after headline
    img = Image.alpha_composite(img, to_pil(s))
    d = ImageDraw.Draw(img)
    d.text((tx + 50, ty + 14), T['toast'][0], font=font('SemiBold', 19), fill=(245, 245, 245))
    d.text((tx + 50, ty + 44), T['toast'][1], font=font('Regular', 16), fill=(170, 170, 178))

    # title with the app icon
    icon = Image.open(ICON).convert('RGBA').resize((104, 104), Image.LANCZOS)
    top = 170
    img.alpha_composite(icon, (x, top))
    d = ImageDraw.Draw(img)
    ft = font('Bold', 74)
    bb = d.textbbox((0, 0), 'ShRePlay', font=ft)
    d.text((x + 104 + 30, top + 52 - (bb[1] + bb[3]) / 2), 'ShRePlay', font=ft, fill=(245, 246, 248))

    fh = font('SemiBold', 50)
    maxw = wx - x - 90
    y = top + 104 + 52
    for line in wrap(d, T['head'], fh, maxw):
        d.text((x, y), line, font=fh, fill=(245, 246, 248))
        y += 64
    y += 46

    s, c = cairo_layer()
    chip_w, chip_h, gap = 176, 52, 80
    for i in range(len(T['rows'])):
        rrect(c, x, y + i * gap, chip_w, chip_h, 12)
        c.set_source_rgba(48 / 255, 50 / 255, 58 / 255, 0.92); c.fill_preserve()
        c.set_source_rgba(118 / 255, 185 / 255, 0, 0.35); c.set_line_width(1.5); c.stroke()
    img = Image.alpha_composite(img, to_pil(s))
    d = ImageDraw.Draw(img)
    fc, fr = font('SemiBold', 25), font('Regular', 30)
    for i, (chip, text) in enumerate(T['rows']):
        cy = y + i * gap + chip_h / 2
        bb = d.textbbox((0, 0), chip, font=fc)
        d.text((x + (chip_w - (bb[2] - bb[0])) / 2 - bb[0], cy - (bb[1] + bb[3]) / 2), chip, font=fc, fill=(150, 215, 40))
        bb = d.textbbox((0, 0), text, font=fr)
        d.text((x + chip_w + 28, cy - (bb[1] + bb[3]) / 2), text, font=fr, fill=(222, 224, 230))
    y += len(T['rows']) * gap + 34
    d.text((x, y), T['foot'], font=font('Medium', 23), fill=(140, 143, 154))
    img.convert('RGB').save(out)
    print(out, 'text block ends at y', y + 30)

if __name__ == '__main__':
    make(sys.argv[1], sys.argv[2], sys.argv[3])
