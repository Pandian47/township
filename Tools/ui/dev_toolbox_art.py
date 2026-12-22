"""Draws the DEV toolbox art (v0.45.53): board, ribbon, tile, disc, close button and five icons.
Original art, drawn with shapes. Run: python Tools/ui/dev_toolbox_art.py  (writes Assets/_Game/Art/UI/Dev/*.png)."""
import math, os
from PIL import Image, ImageDraw, ImageFilter

OUT = os.path.join(os.path.dirname(__file__), '..', '..', 'Assets', '_Game', 'Art', 'UI', 'Dev')
SS = 4  # supersampling


def canvas(w, h):
    im = Image.new('RGBA', (w * SS, h * SS), (0, 0, 0, 0))
    return im, ImageDraw.Draw(im)


def save(im, name, w, h):
    im.resize((w, h), Image.LANCZOS).save(os.path.join(OUT, name))


def S(*v):
    return [x * SS for x in v]


def shine(im, draw):
    """A see-through highlight blended over the picture (ImageDraw alone would replace the pixels)."""
    layer = Image.new('RGBA', im.size, (0, 0, 0, 0))
    draw(ImageDraw.Draw(layer))
    im.alpha_composite(layer)


def board():
    w, h = 1040, 640
    im, d = canvas(w, h)
    d.rounded_rectangle(S(4, 10, w - 4, h - 2), 40 * SS, fill=(70, 40, 18, 120))  # shadow
    d.rounded_rectangle(S(0, 0, w - 8, h - 12), 40 * SS, fill=(170, 110, 58), outline=(104, 62, 28), width=7 * SS)
    for i in range(1, 10):
        y = 12 + i * (h - 24) / 10
        d.line(S(18, y, w - 26, y), fill=(152, 96, 48), width=2 * SS)
    for x, y in ((26, 26), (w - 34, 26), (26, h - 38), (w - 34, h - 38)):  # nails
        d.ellipse(S(x - 7, y - 7, x + 7, y + 7), fill=(120, 74, 36))
        d.ellipse(S(x - 4, y - 5, x + 3, y + 2), fill=(214, 170, 110))
    d.rounded_rectangle(S(30, 86, w - 38, h - 42), 28 * SS, fill=(247, 237, 211), outline=(104, 62, 28), width=5 * SS)
    save(im, 'PH_Dev_Board.png', w, h)


def ribbon():
    w, h = 520, 120
    im, d = canvas(w, h)
    dark, mid, light = (40, 112, 70), (52, 142, 90), (72, 176, 112)
    d.polygon(S(0, 34, 80, 34, 80, 104, 0, 104, 30, 69), fill=mid)  # tails
    d.polygon(S(w, 34, w - 80, 34, w - 80, 104, w, 104, w - 30, 69), fill=mid)
    d.polygon(S(60, 96, 80, 104, 80, 88), fill=dark)
    d.polygon(S(w - 60, 96, w - 80, 104, w - 80, 88), fill=dark)
    d.rounded_rectangle(S(56, 6, w - 56, 98), 22 * SS, fill=light, outline=dark, width=5 * SS)
    shine(im, lambda o: o.rounded_rectangle(S(70, 16, w - 70, 40), 12 * SS, fill=(255, 255, 255, 60)))
    save(im, 'PH_Dev_Ribbon.png', w, h)


def tile():  # white body so the Image colour tints it; the lip is grey so it tints darker
    w, h = 176, 190
    im, d = canvas(w, h)
    d.rounded_rectangle(S(0, 8, w, h), 26 * SS, fill=(150, 150, 150))
    d.rounded_rectangle(S(0, 0, w, h - 8), 26 * SS, fill=(255, 255, 255))
    hl = Image.new('RGBA', im.size, (0, 0, 0, 0))
    ImageDraw.Draw(hl).rounded_rectangle(S(10, 9, w - 10, 44), 16 * SS, fill=(255, 255, 255, 70))
    # the band is drawn lighter than the tint: keep it as a separate overlay sprite
    save(im, 'PH_Dev_Tile.png', w, h)
    save(hl, 'PH_Dev_TileShine.png', w, h)


def disc():
    w = 100
    im, d = canvas(w, w)
    d.ellipse(S(4, 8, w - 4, w - 0), fill=(0, 0, 0, 45))
    d.ellipse(S(4, 3, w - 4, w - 5), fill=(255, 255, 255, 240))
    save(im, 'PH_Dev_Disc.png', w, w)


def close():
    w = 96
    im, d = canvas(w, w)
    d.ellipse(S(4, 8, w - 4, w - 0), fill=(120, 30, 20, 110))
    d.ellipse(S(4, 4, w - 4, w - 4), fill=(255, 255, 255))
    d.ellipse(S(11, 11, w - 11, w - 11), fill=(228, 74, 56))
    shine(im, lambda o: o.ellipse(S(18, 15, w - 18, 46), fill=(255, 255, 255, 55)))
    d = ImageDraw.Draw(im)
    for a, b in (((32, 32), (64, 64)), ((64, 32), (32, 64))):
        d.line(S(*a, *b), fill=(255, 255, 255), width=10 * SS)
    for p in ((32, 32), (64, 64), (64, 32), (32, 64)):
        d.ellipse(S(p[0] - 5, p[1] - 5, p[0] + 5, p[1] + 5), fill=(255, 255, 255))
    save(im, 'PH_Dev_Close.png', w, w)


def outlined(draw_shapes, name, w=96):
    """Sticker look: the shapes in a thick cream outline, then in colour."""
    im, d = canvas(w, w)
    mask = Image.new('L', im.size, 0)
    draw_shapes(ImageDraw.Draw(mask), lambda c: 255)
    edge = mask.filter(ImageFilter.MaxFilter(25))  # about 3 px of cream edge
    sticker = Image.new('RGBA', im.size, (255, 250, 236, 255))
    im.paste(sticker, (0, 0), edge)
    draw_shapes(d, lambda c: c)
    save(im, name, w, w)


def icon_land(d, col):
    d.rectangle(S(14, 62, 82, 80), fill=col((96, 170, 70)))
    d.polygon(S(10, 70, 36, 30, 62, 70), fill=col((70, 140, 60)))
    d.polygon(S(40, 70, 64, 40, 88, 70), fill=col((110, 180, 80)))
    d.polygon(S(29, 41, 36, 30, 43, 41), fill=col((250, 250, 250)))
    d.ellipse(S(62, 12, 82, 32), fill=col((255, 200, 40)))
    d.rectangle(S(14, 76, 82, 84), fill=col((150, 100, 50)))


def icon_timers(d, col):
    d.ellipse(S(12, 14, 84, 86), fill=col((60, 150, 230)))
    d.polygon(S(28, 32, 50, 50, 28, 68), fill=col((255, 255, 255)))
    d.polygon(S(50, 32, 72, 50, 50, 68), fill=col((255, 255, 255)))


def icon_event(d, col):
    d.rectangle(S(24, 14, 30, 86), fill=col((120, 80, 40)))
    d.polygon(S(30, 16, 80, 26, 62, 38, 80, 50, 30, 52), fill=col((240, 90, 70)))
    for x, y, c in ((70, 66, (255, 200, 40)), (52, 76, (80, 180, 240)), (82, 78, (140, 210, 90)), (44, 62, (200, 110, 220))):
        d.ellipse(S(x - 6, y - 6, x + 6, y + 6), fill=col(c))


def icon_search(d, col):
    d.line(S(56, 58, 80, 82), fill=col((110, 70, 40)), width=13 * SS)
    d.ellipse(S(12, 12, 66, 66), fill=col((60, 120, 170)))
    d.ellipse(S(20, 20, 58, 58), fill=col((190, 230, 250)))
    d.ellipse(S(26, 25, 40, 36), fill=col((255, 255, 255)))


def icon_season(d, col):
    c = (60, 160, 220)
    for k in range(3):
        a = math.pi * k / 3
        dx, dy = 34 * math.cos(a), 34 * math.sin(a)
        d.line(S(48 - dx, 50 - dy, 48 + dx, 50 + dy), fill=col(c), width=9 * SS)
        for s in (-1, 1):
            bx, by = 48 + s * dx * 0.62, 50 + s * dy * 0.62
            for t in (-1, 1):
                b = a + t * math.pi / 4
                d.line(S(bx, by, bx + s * 13 * math.cos(b), by + s * 13 * math.sin(b)), fill=col(c), width=7 * SS)
    d.ellipse(S(40, 42, 56, 58), fill=col((255, 255, 255)))


if __name__ == '__main__':
    os.makedirs(OUT, exist_ok=True)
    board(); ribbon(); tile(); disc(); close()
    for fn, name in ((icon_land, 'Land'), (icon_timers, 'Timers'), (icon_event, 'Event'), (icon_search, 'Search'), (icon_season, 'Season')):
        outlined(fn, f'PH_DevIcon_{name}.png')
    print('ok')
