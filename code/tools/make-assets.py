"""Crop the Arasaka lockup out of the desktop reference and build app assets.

Source: white emblem + ARASAKA wordmark on a near-black background.
Output: src/Assets/arasaka-lockup.png, src/Assets/arasaka-mark.png, src/app.ico
"""
import sys
from pathlib import Path

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
SRC = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "tools" / "arasaka-reference.jpg"
OUT = ROOT / "src" / "Assets"
TINT = (255, 42, 60)


def alpha_from_luma(im):
    luma = im.convert("L")
    table = [0 if v < 26 else min(255, int((v - 26) * 255 / 190)) for v in range(256)]
    return luma.point(table)


def crop_bright(im, box, threshold=70, pad=20):
    region = im.crop(box).convert("L")
    mask = region.point(lambda v: 255 if v > threshold else 0)
    bbox = mask.getbbox()
    if bbox is None:
        raise SystemExit("no bright pixels in " + repr(box))
    x0, y0, x1, y1 = bbox
    return (box[0] + x0 - pad, box[1] + y0 - pad,
            box[0] + x1 + pad, box[1] + y1 + pad)


def tinted(path, box, threshold=70, pad=20):
    base = Image.open(SRC).convert("RGB")
    crop = base.crop(crop_bright(base, box, threshold, pad))
    alpha = alpha_from_luma(crop)
    bbox = alpha.getbbox()
    alpha = alpha.crop(bbox)
    crop = crop.crop(bbox)
    out = Image.new("RGBA", crop.size, TINT + (0,))
    out.putalpha(alpha)
    out.save(path)
    print(path.name, out.size)
    return out


def build_ico(mark):
    canvas = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    draw = ImageDraw.Draw(canvas)
    draw.ellipse((4, 4, 251, 251), fill=(10, 4, 7, 255), outline=(228, 0, 43, 255), width=5)
    inner = 176
    m = mark.copy()
    m.thumbnail((inner, inner), Image.LANCZOS)
    canvas.alpha_composite(m, ((256 - m.width) // 2, (256 - m.height) // 2))
    canvas.save(ROOT / "src" / "app.ico",
                sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
    print("app.ico")


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    lock = tinted(OUT / "arasaka-lockup.png", (300, 250, 1660, 600))
    mark = tinted(OUT / "arasaka-mark.png", (300, 250, 660, 600))
    # keep the lockup at 104px tall for crisp downscaling in the header
    lock.thumbnail((1000, 104), Image.LANCZOS)
    lock.save(OUT / "arasaka-lockup.png")
    # square transparent pad, 256px
    side = max(mark.size)
    square = Image.new("RGBA", (side, side), TINT + (0,))
    square.alpha_composite(mark, ((side - mark.width) // 2, (side - mark.height) // 2))
    square.thumbnail((256, 256), Image.LANCZOS)
    square.save(OUT / "arasaka-mark.png")
    build_ico(square)


if __name__ == "__main__":
    main()
