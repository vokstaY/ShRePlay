import make
from PIL import Image, ImageDraw, ImageFilter

def logo(w, h, icon_size, title_size, out):
    make.W, make.H = w, h
    cx, cy = w / 2, h * 0.44
    img = make.background((cx - 200, cy - 200, cx + 200, cy + 200))
    icon = Image.open(make.ICON).convert('RGBA').resize((icon_size, icon_size), Image.LANCZOS)
    icon = icon.filter(ImageFilter.UnsharpMask(radius=1.2, percent=60, threshold=2))
    ix, iy = int(cx - icon_size / 2), int(cy - icon_size / 2)
    img = Image.alpha_composite(img, make.shadow((ix, iy, ix + icon_size, iy + icon_size), icon_size * 0.2, 18, 40, 0.7))
    img.alpha_composite(icon, (ix, iy))
    d = ImageDraw.Draw(img)
    f = make.font('Bold', title_size)
    bb = d.textbbox((0, 0), 'ShRePlay', font=f)
    d.text((cx - (bb[0] + bb[2]) / 2, iy + icon_size + title_size * 0.55), 'ShRePlay', font=f, fill=(245, 246, 248))
    img.convert('RGB').save(out)
    print(out, img.size)

logo(1080, 1080, 340, 112, 'ShRePlay Box art 1080x1080.png')
logo(720, 1080, 290, 92, 'ShRePlay Poster art 720x1080.png')
