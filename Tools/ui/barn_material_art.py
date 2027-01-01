"""Draws the three barn materials (v0.45.58): Bolt, Hinge, Varnish. Original art, drawn with shapes.
Run: python Tools/ui/barn_material_art.py  (writes Assets/_Game/Art/Materials/PH_Material_<id>.png, 128 x 128)."""
import os
from PIL import Image, ImageDraw, ImageFilter

OUT = os.path.join(os.path.dirname(__file__), '..', '..', 'Assets', '_Game', 'Art', 'Materials')
SS, W = 4, 128


def S(*v):
    return [x * SS for x in v]


def finish(im, name):
    """Soft drop shadow under the shapes, then down-sample."""
    alpha = im.split()[3]
    shadow = Image.new('RGBA', im.size, (40, 30, 20, 0))
    shadow.putalpha(alpha.point(lambda a: a * 0.35).filter(ImageFilter.GaussianBlur(6 * SS)))
    base = Image.new('RGBA', im.size, (0, 0, 0, 0))
    base.alpha_composite(shadow, (2 * SS, 5 * SS))
    base.alpha_composite(im)
    base.resize((W, W), Image.LANCZOS).save(os.path.join(OUT, f'PH_Material_{name}.png'))


def bolt():
    im = Image.new('RGBA', (W * SS, W * SS), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    dark, mid, light = (92, 104, 120), (150, 162, 178), (214, 222, 232)
    # threaded shaft, lying diagonally
    d.line(S(52, 70, 104, 110), fill=dark, width=22 * SS)
    d.line(S(52, 70, 104, 110), fill=mid, width=16 * SS)
    for t in range(6):
        x, y = 62 + t * 7.5, 78 + t * 5.8
        d.line(S(x - 6, y + 7, x + 6, y - 7), fill=dark, width=2 * SS)
    # hexagonal head
    import math
    cx, cy, r = 44, 56, 30
    pts = [(cx + r * math.cos(math.radians(a)), cy + r * 0.86 * math.sin(math.radians(a))) for a in range(30, 390, 60)]
    d.polygon([p * SS for xy in pts for p in xy], fill=mid, outline=dark, width=3 * SS)
    d.polygon(S(cx - 18, cy - 16, cx + 10, cy - 22, cx - 4, cy - 4), fill=light)
    d.ellipse(S(cx - 9, cy - 8, cx + 9, cy + 8), fill=dark)
    finish(im, 'bolt')


def hinge():
    im = Image.new('RGBA', (W * SS, W * SS), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    brass, dark, light = (214, 164, 64), (150, 104, 30), (246, 214, 130)
    for x0 in (18, 66):  # two leaves
        d.rounded_rectangle(S(x0, 30, x0 + 44, 98), 8 * SS, fill=brass, outline=dark, width=3 * SS)
        d.rounded_rectangle(S(x0 + 6, 36, x0 + 38, 48), 5 * SS, fill=light)
        for y in (56, 82):
            d.ellipse(S(x0 + 15, y - 7, x0 + 29, y + 7), fill=dark)
            d.ellipse(S(x0 + 18, y - 4, x0 + 26, y + 4), fill=(110, 76, 20))
    d.rounded_rectangle(S(56, 24, 72, 104), 8 * SS, fill=brass, outline=dark, width=3 * SS)  # knuckle
    for y in (44, 64, 84):
        d.line(S(57, y, 71, y), fill=dark, width=2 * SS)
    d.line(S(61, 30, 61, 98), fill=light, width=3 * SS)
    finish(im, 'hinge')


def varnish():
    im = Image.new('RGBA', (W * SS, W * SS), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    tin, tinD, amber, amberL = (186, 196, 206), (110, 122, 136), (190, 104, 34), (236, 160, 70)
    d.arc(S(30, 14, 90, 62), 180, 360, fill=tinD, width=5 * SS)  # handle
    d.rectangle(S(26, 40, 94, 108), fill=tin, outline=tinD, width=3 * SS)
    d.ellipse(S(26, 100, 94, 116), fill=tin, outline=tinD, width=3 * SS)
    d.rectangle(S(29, 104, 91, 108), fill=tin)
    d.ellipse(S(26, 32, 94, 48), fill=amber, outline=tinD, width=3 * SS)  # open top, varnish inside
    d.ellipse(S(36, 36, 70, 42), fill=amberL)
    d.rectangle(S(26, 58, 94, 88), fill=amber)  # label
    d.rectangle(S(26, 58, 94, 62), fill=amberL)
    d.polygon(S(48, 66, 60, 62, 72, 66, 66, 82, 54, 82), fill=(250, 236, 200))  # drop on the label
    d.line(S(30, 44, 30, 104), fill=(230, 236, 242), width=4 * SS)
    # brush resting across the top
    d.line(S(70, 30, 112, 6), fill=(150, 96, 52), width=7 * SS)
    d.rounded_rectangle(S(58, 28, 80, 44), 4 * SS, fill=(120, 128, 140))
    d.polygon(S(54, 40, 82, 40, 78, 52, 58, 52), fill=amber)
    finish(im, 'varnish')


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    bolt(); hinge(); varnish()
    print('ok')
